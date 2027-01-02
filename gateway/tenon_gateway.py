"""Tenon 开源远程 MCP 网关与本地媒体桥（gateway/tenon_gateway.py）。

核心能力：
1. 仅监听 127.0.0.1:18791，通过 Tailscale Funnel / Cloudflare Tunnel 对外暴露 HTTPS
2. 仅放行 /{SECRET}/mcp、公开图标 /favicon.{ico,png}、限时签名直链 /m/{share_id}
3. 在 MCP initialize 中注入 Tenon 品牌图标与标题（SEP-973）
4. 无损追加 3 个白名单媒体工具：
   - view_local_image(path, max_size=1280)   图片缩放转 JPEG 返回 MCP image 块
   - preview_local_video(path, frames=6)     ffmpeg 抽关键帧拼带时间戳故事板图
   - share_local_media(path, ttl_minutes=15) 生成限时随机签名 HTTPS 直链（支持 HTTP 206 Range 拖动播视频）
5. 新增仅限本机 127.0.0.1 调用的 POST /local/share 接口（供 Tenon 桌面端一键拖拽/选择文件生成直链）
"""

import argparse
import asyncio
import base64
import io
import json
import mimetypes
import os
import pathlib
import re
import secrets
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from contextlib import asynccontextmanager
from typing import AsyncIterator

SCRIPT_DIR = pathlib.Path(__file__).resolve().parent
DATA_DIR = pathlib.Path(os.environ.get("TENON_DATA_DIR") or (pathlib.Path.home() / "AppData" / "Roaming" / "LinkDesk"))
DATA_DIR.mkdir(parents=True, exist_ok=True)
LOG_FILE = DATA_DIR / "gateway.log"

if sys.stdout is None:
    sys.stdout = open(LOG_FILE, "a", encoding="utf-8", buffering=1)
if sys.stderr is None:
    sys.stderr = open(LOG_FILE, "a", encoding="utf-8", buffering=1)

import httpx
import uvicorn
from PIL import Image, ImageDraw
from starlette.applications import Starlette
from starlette.requests import Request
from starlette.responses import JSONResponse, Response, StreamingResponse
from starlette.routing import Route

SERVER_JSON = pathlib.Path.home() / "AppData" / "Roaming" / "ok-use" / "server.json"
LISTEN_HOST = "127.0.0.1"
LISTEN_PORT = 18791
FUNNEL_PORT = 10000

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tif", ".tiff"}
VIDEO_EXTS = {".mp4", ".mkv", ".mov", ".avi", ".webm", ".flv", ".m4v", ".wmv"}
AUDIO_EXTS = {".mp3", ".wav", ".m4a", ".flac", ".ogg", ".aac"}
SHARE_EXTS = IMAGE_EXTS | VIDEO_EXTS | AUDIO_EXTS

BLOCKED_PATH_PARTS = (
    "appdata\\roaming\\ok-use",
    "appdata/roaming/ok-use",
    ".ssh",
    ".gnupg",
    ".aws",
    "proxy_secret",
    "pair.json",
    "tokens.json",
)

FORWARD_REQ_HEADERS = {
    "accept",
    "content-type",
    "mcp-session-id",
    "mcp-protocol-version",
    "last-event-id",
    "cache-control",
}

HOP_BY_HOP_HEADERS = {
    "connection",
    "keep-alive",
    "proxy-authenticate",
    "proxy-authorization",
    "te",
    "trailers",
    "transfer-encoding",
    "upgrade",
    "content-length",
}

SHARED_MEDIA: dict[str, dict] = {}
_MEDIA_LOCK = threading.Lock()
_DNS_LOCK = threading.Lock()
_DNS_CACHE_URL = ""
_DNS_CACHE_TS = 0.0
_DNS_CACHE_TTL = 300.0
SECRET_FILE = DATA_DIR / "proxy_secret.txt"
ICON_PNG_BYTES = b""
ICON_ICO_BYTES = b""
ICON_DATA_URI = ""
EXPECTED_PATH = ""

client = httpx.AsyncClient(
    timeout=httpx.Timeout(connect=10.0, read=None, write=60.0, pool=10.0),
    follow_redirects=False,
)


def load_secret(secret_file: pathlib.Path) -> str:
    if secret_file.exists():
        existing = secret_file.read_text(encoding="utf-8").strip()
        if len(existing) >= 24:
            return existing
    token = secrets.token_urlsafe(24)
    secret_file.write_text(token, encoding="utf-8")
    return token


def load_okuse_target() -> tuple[str, str]:
    data = json.loads(SERVER_JSON.read_text(encoding="utf-8"))
    url = str(data.get("url") or "http://127.0.0.1:8791/mcp").strip()
    token = str(data.get("token") or "").strip()
    if not token:
        raise RuntimeError("ok-use server.json 缺少 token")
    return url, token


def find_ffmpeg() -> str | None:
    in_path = shutil.which("ffmpeg")
    if in_path:
        return in_path
    for candidate in (
        r"E:\Games\oopz\ffmpeg.exe",
        r"E:\greensoft\JiJiDown\OrderEXE\ffmpeg.exe",
        r"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
    ):
        if pathlib.Path(candidate).is_file():
            return candidate
    return None


def extract_fallback_base_url(request: Request | None) -> str:
    if request is not None:
        host = request.headers.get("x-forwarded-host") or request.headers.get("host") or ""
        if host:
            scheme = request.headers.get("x-forwarded-proto") or request.url.scheme or "https"
            return f"{scheme}://{host}"
    return f"http://{LISTEN_HOST}:{LISTEN_PORT}"


def detect_public_base_url(fallback_base: str = "") -> str:
    global _DNS_CACHE_URL, _DNS_CACHE_TS
    now = time.monotonic()
    with _DNS_LOCK:
        if _DNS_CACHE_URL and (now - _DNS_CACHE_TS) < _DNS_CACHE_TTL:
            return _DNS_CACHE_URL
    try:
        ts_exe = r"C:\Program Files\Tailscale\tailscale.exe"
        if not pathlib.Path(ts_exe).exists():
            ts_exe = "tailscale"
        proc = subprocess.run(
            [ts_exe, "status", "--json"],
            capture_output=True,
            text=True,
            timeout=3,
            encoding="utf-8",
            errors="replace",
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
        if proc.returncode == 0 and proc.stdout.strip():
            obj = json.loads(proc.stdout)
            dns = str(obj.get("Self", {}).get("DNSName") or "").strip().rstrip(".")
            if dns:
                url = f"https://{dns}:{FUNNEL_PORT}"
                with _DNS_LOCK:
                    _DNS_CACHE_URL = url
                    _DNS_CACHE_TS = time.monotonic()
                return url
    except Exception:
        pass
    return fallback_base or f"http://{LISTEN_HOST}:{LISTEN_PORT}"


def validate_media_path(raw_path: str, allowed_exts: set[str]) -> pathlib.Path:
    if not raw_path or not isinstance(raw_path, str):
        raise ValueError("path 不能为空")
    p = pathlib.Path(raw_path.strip().strip('"')).expanduser().resolve()
    norm = str(p).lower()
    for part in BLOCKED_PATH_PARTS:
        if part in norm:
            raise PermissionError("拒绝访问受保护的系统或凭据路径")
    if not p.exists() or not p.is_file():
        raise FileNotFoundError(f"找不到文件：{p}")
    if p.suffix.lower() not in allowed_exts:
        raise ValueError(f"不支持的文件类型：{p.suffix or '无扩展名'}")
    return p


def cleanup_expired_shares() -> None:
    now = time.time()
    with _MEDIA_LOCK:
        for k in [k for k, v in SHARED_MEDIA.items() if v["expires"] <= now]:
            SHARED_MEDIA.pop(k, None)


def format_timestamp(sec: float) -> str:
    s = max(0, int(sec))
    h, rem = divmod(s, 3600)
    m, ss = divmod(rem, 60)
    return f"{h:02d}:{m:02d}:{ss:02d}" if h else f"{m:02d}:{ss:02d}"


def build_extra_tools_schema() -> list[dict]:
    return [
        {
            "name": "view_local_image",
            "description": "读取本机白名单图片文件（png/jpg/webp/bmp/gif 等），自动缩放后以 MCP image 块返回，供 AI 直接识别分析画面内容。",
            "inputSchema": {
                "type": "object",
                "properties": {
                    "path": {"type": "string", "description": "本地图片绝对路径"},
                    "max_size": {"type": "integer", "description": "最长边像素上限（默认 1280，范围 320-1920）", "default": 1280},
                },
                "required": ["path"],
            },
        },
        {
            "name": "preview_local_video",
            "description": "使用本机 ffmpeg 读取视频时长/分辨率，并均分抽取关键帧拼成带时间戳的故事板图片返回，让 AI 快速看懂整段本地视频。",
            "inputSchema": {
                "type": "object",
                "properties": {
                    "path": {"type": "string", "description": "本地视频绝对路径"},
                    "frames": {"type": "integer", "description": "抽取关键帧数量（默认 6，范围 2-9）", "default": 6},
                },
                "required": ["path"],
            },
        },
        {
            "name": "share_local_media",
            "description": "为本机图片、视频或音频生成限时随机签名的 HTTPS 直链（默认 15 分钟自动失效，支持 HTTP Range 拖动播放进度条）。",
            "inputSchema": {
                "type": "object",
                "properties": {
                    "path": {"type": "string", "description": "本地媒体文件绝对路径"},
                    "ttl_minutes": {"type": "integer", "description": "有效分钟数（默认 15，范围 1-120）", "default": 15},
                },
                "required": ["path"],
            },
        },
    ]


EXTRA_TOOL_NAMES = {t["name"] for t in build_extra_tools_schema()}


def create_share_record(raw_path: str, ttl_minutes: int, fallback_base: str = "") -> dict:
    cleanup_expired_shares()
    p = validate_media_path(raw_path, SHARE_EXTS)
    ttl_min = max(1, min(120, int(ttl_minutes or 15)))
    mime = mimetypes.guess_type(str(p))[0] or "application/octet-stream"
    share_id = secrets.token_urlsafe(24)
    expires = time.time() + ttl_min * 60
    with _MEDIA_LOCK:
        SHARED_MEDIA[share_id] = {"path": p, "mime": mime, "name": p.name, "expires": expires}
    base = detect_public_base_url(fallback_base).rstrip("/")
    return {
        "url": f"{base}/m/{share_id}",
        "name": p.name,
        "mime": mime,
        "size_mb": round(p.stat().st_size / (1024 * 1024), 2),
        "ttl_minutes": ttl_min,
        "expires_at": int(expires),
    }


def run_view_local_image(args: dict) -> dict:
    p = validate_media_path(str(args.get("path", "")), IMAGE_EXTS)
    max_size = max(320, min(1920, int(args.get("max_size") or 1280)))
    orig_bytes = p.stat().st_size
    with Image.open(p) as im:
        orig_w, orig_h = im.size
        if im.mode in ("RGBA", "LA", "P"):
            rgba = im.convert("RGBA")
            canvas = Image.new("RGB", rgba.size, (242, 244, 247))
            canvas.paste(rgba, mask=rgba.split()[3])
            rgb = canvas
        else:
            rgb = im.convert("RGB")
        rgb.thumbnail((max_size, max_size), Image.Resampling.LANCZOS)
        out_w, out_h = rgb.size
        buf = io.BytesIO()
        rgb.save(buf, format="JPEG", quality=86, optimize=True)
        b64 = base64.b64encode(buf.getvalue()).decode("ascii")
    return {
        "content": [
            {"type": "text", "text": f"已加载本地图片：{p.name}（原图 {orig_w}×{orig_h}，{orig_bytes / 1024:.1f} KB；预览 {out_w}×{out_h}）"},
            {"type": "image", "data": b64, "mimeType": "image/jpeg"},
        ]
    }


def probe_video_info(ffmpeg: str, video_path: pathlib.Path) -> tuple[float, int, int, str]:
    proc = subprocess.run(
        [ffmpeg, "-hide_banner", "-i", str(video_path)],
        capture_output=True, text=True, timeout=15, encoding="utf-8", errors="replace",
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    info = proc.stderr or ""
    duration = 0.0
    md = re.search(r"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", info)
    if md:
        duration = int(md.group(1)) * 3600 + int(md.group(2)) * 60 + float(md.group(3))
    mv = re.search(r"Video:.*?,\s*(\d{2,5})x(\d{2,5})", info)
    w, h = (int(mv.group(1)), int(mv.group(2))) if mv else (0, 0)
    return duration, w, h, (f"{w}×{h}" if w and h else "未知分辨率")


def run_preview_local_video(args: dict) -> dict:
    p = validate_media_path(str(args.get("path", "")), VIDEO_EXTS)
    ffmpeg = find_ffmpeg()
    if not ffmpeg:
        raise RuntimeError("本机未找到 ffmpeg.exe，可改用 share_local_media 生成播放直链")
    frames = max(2, min(9, int(args.get("frames") or 6)))
    duration, _, _, res_text = probe_video_info(ffmpeg, p)
    timestamps = [0.0] if duration <= 0.2 else [duration * (i + 0.5) / frames for i in range(frames)]
    thumbs: list[tuple[float, Image.Image]] = []
    with tempfile.TemporaryDirectory(prefix="tenon-vframe-") as tmp:
        for idx, ts in enumerate(timestamps):
            out_img = pathlib.Path(tmp) / f"f{idx}.jpg"
            subprocess.run(
                [ffmpeg, "-hide_banner", "-loglevel", "error", "-ss", f"{ts:.2f}", "-i", str(p),
                 "-frames:v", "1", "-vf", "scale=480:-2", "-q:v", "4", str(out_img)],
                capture_output=True, timeout=20, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
            )
            if out_img.exists() and out_img.stat().st_size > 0:
                with Image.open(out_img) as im:
                    thumbs.append((ts, im.convert("RGB")))
    if not thumbs:
        raise RuntimeError("未能抽取有效关键帧，请改用 share_local_media 生成直链播放")

    cols = 3 if len(thumbs) >= 5 else 2
    rows = (len(thumbs) + cols - 1) // cols
    cell_w = 480
    cell_h = max(180, min(360, int(thumbs[0][1].height * (cell_w / max(1, thumbs[0][1].width)))))
    pad = 8
    sheet = Image.new("RGB", (cols * cell_w + (cols + 1) * pad, rows * cell_h + (rows + 1) * pad), (22, 24, 28))
    draw = ImageDraw.Draw(sheet)
    for i, (ts, im) in enumerate(thumbs):
        r, c = divmod(i, cols)
        x, y = pad + c * (cell_w + pad), pad + r * (cell_h + pad)
        fit = im.copy()
        fit.thumbnail((cell_w, cell_h), Image.Resampling.LANCZOS)
        sheet.paste(fit, (x + (cell_w - fit.width) // 2, y + (cell_h - fit.height) // 2))
        tag = format_timestamp(ts)
        draw.rectangle([x + 6, y + 6, x + 12 + len(tag) * 7, y + 26], fill=(0, 0, 0))
        draw.text((x + 10, y + 10), tag, fill=(255, 255, 255))
    buf = io.BytesIO()
    sheet.save(buf, format="JPEG", quality=84, optimize=True)
    return {
        "content": [
            {"type": "text", "text": f"视频预览：{p.name} · {res_text} · 时长 {format_timestamp(duration)} · {p.stat().st_size / (1024*1024):.2f} MB（共 {len(thumbs)} 帧）"},
            {"type": "image", "data": base64.b64encode(buf.getvalue()).decode("ascii"), "mimeType": "image/jpeg"},
        ]
    }


def is_direct_loopback(request: Request) -> bool:
    """严格判定是否为直连本机回环请求（防止经过 Tailscale Funnel / 反代从公网误入 /local/*）。"""
    if request.headers.get("x-forwarded-for") or request.headers.get("x-forwarded-host") or request.headers.get("x-real-ip"):
        return False
    host = request.client.host if request.client else ""
    return host in ("127.0.0.1", "::1")


async def local_share(request: Request) -> Response:
    """仅限本机桌面端调用：快速为本地图片/视频/音频生成限时直链。"""
    if not is_direct_loopback(request):
        return Response("Forbidden", status_code=403)
    try:
        payload = await request.json()
        fallback = extract_fallback_base_url(request)
        info = await asyncio.to_thread(
            create_share_record,
            str(payload.get("path", "")),
            int(payload.get("ttl_minutes") or 15),
            fallback,
        )
        return JSONResponse(info)
    except Exception as exc:
        return JSONResponse({"error": str(exc)}, status_code=400)


async def local_status(request: Request) -> Response:
    """仅限本机桌面端调用：返回活跃分享数与能力摘要。"""
    if not is_direct_loopback(request):
        return Response("Forbidden", status_code=403)
    cleanup_expired_shares()
    with _MEDIA_LOCK:
        active = len(SHARED_MEDIA)
    return JSONResponse({
        "ok": True,
        "version": "3.0.1",
        "active_shares": active,
        "ffmpeg": bool(find_ffmpeg()),
        "tools": sorted(EXTRA_TOOL_NAMES),
    })


def handle_local_tool_call(rpc_id, name: str, args: dict, fallback_base: str) -> Response:
    try:
        if name == "view_local_image":
            result = run_view_local_image(args)
        elif name == "preview_local_video":
            result = run_preview_local_video(args)
        elif name == "share_local_media":
            info = create_share_record(str(args.get("path", "")), int(args.get("ttl_minutes") or 15), fallback_base)
            result = {
                "content": [{
                    "type": "text",
                    "text": f"已生成限时直链（{info['ttl_minutes']} 分钟后失效，支持浏览器预览与视频拖动进度条）：\n文件：{info['name']}（{info['size_mb']} MB，{info['mime']}）\n链接：{info['url']}",
                }]
            }
        else:
            raise ValueError(f"未知扩展工具：{name}")
        return JSONResponse({"jsonrpc": "2.0", "id": rpc_id, "result": result})
    except Exception as exc:
        return JSONResponse({
            "jsonrpc": "2.0",
            "id": rpc_id,
            "result": {"isError": True, "content": [{"type": "text", "text": f"{name} 执行失败：{exc}"}]},
        })


PUBLIC_ICON_URL = "https://raw.githubusercontent.com/Starlevin/Tenon/main/src/LinkDesk/logo.png"

def patch_json_response(payload_bytes: bytes, mode: str) -> bytes | None:
    try:
        obj = json.loads(payload_bytes.decode("utf-8"))
    except Exception:
        return None
    if not isinstance(obj, dict) or not isinstance(obj.get("result"), dict):
        return None
    result = obj["result"]
    if mode == "initialize":
        si = result.get("serverInfo")
        if not isinstance(si, dict):
            si = {}
            result["serverInfo"] = si
        si.setdefault("title", "Tenon · 榫")
        si.setdefault("websiteUrl", "https://github.com/Starlevin/Tenon")
        icons = [
            {"src": PUBLIC_ICON_URL, "mimeType": "image/png", "sizes": ["256x256"]},
        ]
        si["icons"] = icons
        return json.dumps(obj, ensure_ascii=False).encode("utf-8")
    if mode == "tools/list":
        tools = result.get("tools")
        if not isinstance(tools, list):
            return None
        names = {t.get("name") for t in tools if isinstance(t, dict)}
        for extra in build_extra_tools_schema():
            if extra["name"] not in names:
                tools.append(extra)
        return json.dumps(obj, ensure_ascii=False).encode("utf-8")
    return None


def patch_response_body(raw_bytes: bytes, ctype: str, mode: str) -> tuple[bytes, str | None]:
    if "application/json" in ctype:
        patched = patch_json_response(raw_bytes, mode)
        if patched is not None:
            return patched, "application/json"
    elif "text/event-stream" in ctype:
        text = raw_bytes.decode("utf-8", errors="replace")
        out = []
        for line in text.splitlines(True):
            if line.startswith("data:"):
                patched = patch_json_response(line[5:].strip().encode("utf-8"), mode)
                if patched is not None:
                    end = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
                    out.append("data: " + patched.decode("utf-8") + end)
                    continue
            out.append(line)
        return "".join(out).encode("utf-8"), None
    return raw_bytes, None


async def serve_shared_media(request: Request) -> Response:
    cleanup_expired_shares()
    sid = request.path_params.get("share_id", "")
    with _MEDIA_LOCK:
        entry = SHARED_MEDIA.get(sid)
    if not entry:
        return Response("Not Found or Expired", status_code=404)
    fp: pathlib.Path = entry["path"]
    if not fp.exists() or not fp.is_file():
        with _MEDIA_LOCK:
            SHARED_MEDIA.pop(sid, None)
        return Response("Not Found", status_code=404)

    size = fp.stat().st_size
    headers = {"Accept-Ranges": "bytes", "Cache-Control": "private, max-age=300", "X-Content-Type-Options": "nosniff"}
    if request.method == "HEAD":
        headers["Content-Length"] = str(size)
        return Response(status_code=200, media_type=entry["mime"], headers=headers)

    start, end, status = 0, max(0, size - 1), 200
    rng = request.headers.get("range", "").strip()
    if rng.startswith("bytes="):
        m = re.match(r"bytes=(\d*)-(\d*)", rng)
        if not m or (m.group(1) == "" and m.group(2) == ""):
            return Response(status_code=416, headers={"Content-Range": f"bytes */{size}"})
        if m.group(1) == "":
            start, end = max(0, size - int(m.group(2))), size - 1
        else:
            start = int(m.group(1))
            end = int(m.group(2)) if m.group(2) else size - 1
        if start >= size or start > end:
            return Response(status_code=416, headers={"Content-Range": f"bytes */{size}"})
        end = min(end, size - 1)
        status = 206
        headers["Content-Range"] = f"bytes {start}-{end}/{size}"

    length = 0 if size == 0 else (end - start + 1)
    headers["Content-Length"] = str(length)

    def stream_file():
        rem = length
        with open(fp, "rb") as f:
            f.seek(start)
            while rem > 0:
                chunk = f.read(min(131072, rem))
                if not chunk:
                    break
                rem -= len(chunk)
                yield chunk

    return StreamingResponse(stream_file(), status_code=status, media_type=entry["mime"], headers=headers)


async def serve_favicon_ico(_: Request) -> Response:
    if not ICON_ICO_BYTES:
        return Response("Not Found", status_code=404)
    return Response(content=ICON_ICO_BYTES, media_type="image/x-icon", headers={"Cache-Control": "public, max-age=86400"})


async def serve_favicon_png(_: Request) -> Response:
    if not ICON_PNG_BYTES:
        return Response("Not Found", status_code=404)
    return Response(content=ICON_PNG_BYTES, media_type="image/png", headers={"Cache-Control": "public, max-age=86400"})


def log_access(msg: str) -> None:
    """写入脱敏访问日志（不含密钥、令牌与调用参数），便于定位断连来源。"""
    ts = time.strftime("%Y-%m-%d %H:%M:%S")
    print(f"[{ts}] {msg}")


async def proxy_mcp(request: Request) -> Response:
    if not secrets.compare_digest(request.url.path, EXPECTED_PATH):
        log_access(f"{request.method} /unknown-path status=404")
        return Response("Not Found", status_code=404)
    if request.method == "OPTIONS":
        return Response(status_code=204, headers={
            "Access-Control-Allow-Origin": "*",
            "Access-Control-Allow-Methods": "GET, POST, DELETE, OPTIONS, HEAD",
            "Access-Control-Allow-Headers": "Content-Type, Accept, Mcp-Session-Id, Mcp-Protocol-Version, Last-Event-ID",
            "Access-Control-Expose-Headers": "Mcp-Session-Id, Mcp-Protocol-Version",
        })

    t0 = time.monotonic()
    body = await request.body()
    mode: str | None = None
    rpc_method = "-"
    rpc_tool = ""
    if request.method == "POST" and body:
        try:
            req_json = json.loads(body.decode("utf-8"))
            if isinstance(req_json, dict):
                mn = req_json.get("method")
                if isinstance(mn, str) and mn:
                    rpc_method = mn
                if mn in ("initialize", "tools/list"):
                    mode = mn
                elif mn == "tools/call":
                    prms = req_json.get("params") or {}
                    tn = prms.get("name")
                    if isinstance(tn, str) and tn:
                        rpc_tool = tn
                    if tn in EXTRA_TOOL_NAMES:
                        fallback = extract_fallback_base_url(request)
                        resp_local = await asyncio.to_thread(
                            handle_local_tool_call,
                            req_json.get("id"),
                            tn,
                            prms.get("arguments") or {},
                            fallback,
                        )
                        ms = int((time.monotonic() - t0) * 1000)
                        log_access(f"POST /mcp method=tools/call tool={rpc_tool} local=1 status={resp_local.status_code} ms={ms}")
                        return resp_local
        except Exception:
            mode = None

    tag = f"{request.method} /mcp method={rpc_method}" + (f" tool={rpc_tool}" if rpc_tool else "")

    try:
        upstream_url, token = load_okuse_target()
    except Exception as exc:
        log_access(f"{tag} status=502 err=target_unavailable:{type(exc).__name__}")
        return JSONResponse({"error": f"ok-use 不可用: {exc}"}, status_code=502)
    if request.url.query:
        upstream_url = f"{upstream_url}?{request.url.query}"
    headers = {k: v for k, v in request.headers.items() if k.lower() in FORWARD_REQ_HEADERS}
    headers["Authorization"] = f"Bearer {token}"
    req = client.build_request(method=request.method, url=upstream_url, headers=headers, content=body if body else None)

    if mode:
        try:
            resp = await client.send(req, stream=False)
        except Exception as exc:
            ms = int((time.monotonic() - t0) * 1000)
            log_access(f"{tag} status=502 ms={ms} err={type(exc).__name__}")
            return JSONResponse({"error": f"连接本机 ok-use 失败: {exc}"}, status_code=502)
        rh = {k: v for k, v in resp.headers.items() if k.lower() not in HOP_BY_HOP_HEADERS}
        rh.setdefault("Access-Control-Expose-Headers", "Mcp-Session-Id, Mcp-Protocol-Version")
        nb, media = patch_response_body(resp.content, resp.headers.get("content-type", "").lower(), mode)
        ms = int((time.monotonic() - t0) * 1000)
        log_access(f"{tag} status={resp.status_code} ms={ms} bytes={len(nb)}")
        return Response(content=nb, status_code=resp.status_code, headers=rh, media_type=media)

    try:
        resp = await client.send(req, stream=True)
    except Exception as exc:
        ms = int((time.monotonic() - t0) * 1000)
        log_access(f"{tag} status=502 ms={ms} err={type(exc).__name__}")
        return JSONResponse({"error": f"连接本机 ok-use 失败: {exc}"}, status_code=502)
    rh = {k: v for k, v in resp.headers.items() if k.lower() not in HOP_BY_HOP_HEADERS}
    rh.setdefault("Access-Control-Expose-Headers", "Mcp-Session-Id, Mcp-Protocol-Version")
    log_access(f"{tag} status={resp.status_code} ms={int((time.monotonic() - t0) * 1000)}")

    async def body_stream() -> AsyncIterator[bytes]:
        try:
            async for chunk in resp.aiter_raw():
                yield chunk
        finally:
            await resp.aclose()

    return StreamingResponse(body_stream(), status_code=resp.status_code, headers=rh)


async def serve_root_meta(_: Request) -> Response:
    """根路径返回标准 HTML Favicon 元数据（与 Remote Desktop Commander 同机制，供 Gemini 抓取图标）。"""
    html = (
        '<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">'
        '<meta name="viewport" content="width=device-width, initial-scale=1.0">'
        '<title>Tenon · 榫</title>'
        '<link rel="icon" type="image/png" sizes="32x32" href="/favicon-32x32.png">'
        '<link rel="icon" type="image/png" sizes="16x16" href="/favicon-16x16.png">'
        '<link rel="apple-touch-icon" sizes="128x128" href="/apple-touch-icon.png">'
        '<link rel="icon" type="image/png" href="/favicon.png">'
        f'<meta property="og:title" content="Tenon · 榫">'
        f'<meta property="og:image" content="{PUBLIC_ICON_URL}">'
        '</head><body style="font-family:sans-serif;padding:24px;color:#555">'
        'Tenon Gateway</body></html>'
    )
    return Response(content=html, media_type="text/html; charset=utf-8")


async def not_found(_: Request) -> Response:
    return Response("Not Found", status_code=404)


@asynccontextmanager
async def lifespan(_: Starlette):
    # 静默忽略 Windows Proactor 对端提前断开产生的无害 WinError 10054，避免刷爆日志
    loop = asyncio.get_running_loop()
    orig_handler = loop.get_exception_handler()

    def quiet_handler(cur_loop, context):
        exc = context.get("exception")
        if isinstance(exc, (ConnectionResetError, ConnectionAbortedError)):
            return
        if orig_handler is not None:
            orig_handler(cur_loop, context)
        else:
            cur_loop.default_exception_handler(context)

    loop.set_exception_handler(quiet_handler)
    yield
    await client.aclose()


def main():
    global SECRET_FILE, ICON_PNG_BYTES, ICON_ICO_BYTES, ICON_DATA_URI, EXPECTED_PATH, LISTEN_PORT, FUNNEL_PORT
    parser = argparse.ArgumentParser(description="Tenon 开源远程 MCP 网关与本地媒体桥")
    parser.add_argument("--port", type=int, default=18791)
    parser.add_argument("--funnel-port", type=int, default=10000)
    parser.add_argument("--secret-file", type=str, default=str(DATA_DIR / "proxy_secret.txt"))
    parser.add_argument("--icon-png", type=str, default=str(SCRIPT_DIR / "tenon_icon_128.png"))
    parser.add_argument("--icon-ico", type=str, default=str(SCRIPT_DIR / "tenon_icon.ico"))
    args = parser.parse_args()

    LISTEN_PORT = args.port
    FUNNEL_PORT = args.funnel_port
    SECRET_FILE = pathlib.Path(args.secret_file)
    secret = load_secret(SECRET_FILE)
    EXPECTED_PATH = f"/{secret}/mcp"

    ipng, iico = pathlib.Path(args.icon_png), pathlib.Path(args.icon_ico)
    ICON_PNG_BYTES = ipng.read_bytes() if ipng.exists() else b""
    ICON_ICO_BYTES = iico.read_bytes() if iico.exists() else b""
    ICON_DATA_URI = ("data:image/png;base64," + base64.b64encode(ICON_PNG_BYTES).decode("ascii")) if ICON_PNG_BYTES else ""

    app = Starlette(
        routes=[
            Route(EXPECTED_PATH, proxy_mcp, methods=["GET", "POST", "DELETE", "OPTIONS", "HEAD"]),
            Route("/m/{share_id}", serve_shared_media, methods=["GET", "HEAD"]),
            Route("/local/share", local_share, methods=["POST"]),
            Route("/local/status", local_status, methods=["GET"]),
            Route("/favicon.ico", serve_favicon_ico, methods=["GET", "HEAD"]),
            Route("/favicon.png", serve_favicon_png, methods=["GET", "HEAD"]),
            Route("/favicon-32x32.png", serve_favicon_png, methods=["GET", "HEAD"]),
            Route("/favicon-16x16.png", serve_favicon_png, methods=["GET", "HEAD"]),
            Route("/apple-touch-icon.png", serve_favicon_png, methods=["GET", "HEAD"]),
            Route("/icon.png", serve_favicon_png, methods=["GET", "HEAD"]),
            Route("/", serve_root_meta, methods=["GET", "HEAD"]),
            Route("/{path:path}", not_found, methods=["GET", "POST", "PUT", "DELETE", "OPTIONS", "HEAD", "PATCH"]),
        ],
        lifespan=lifespan,
    )
    print(f"[tenon-gateway] v3.0.0 listening on http://{LISTEN_HOST}:{LISTEN_PORT}")
    print(f"[tenon-gateway] MCP path: {EXPECTED_PATH}")
    uvicorn.run(app, host=LISTEN_HOST, port=LISTEN_PORT, log_level="warning", log_config=None, access_log=False)


if __name__ == "__main__":
    main()
