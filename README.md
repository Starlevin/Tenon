# Tenon（榫）

**AI 电脑连接中心** —— 取意东方木作“榫卯”：将你常用的各类 AI 助手与 Windows 电脑严丝合缝地连接在一起。

## 核心特点

- **极简 4 页布局**：`主页` · `连接` · `动态与控制` · `设置`，告别杂乱的开发者调试面板。
- **一站式连接各类 AI**：自动检测本机环境，支持接入 **Gemini 网页/桌面端、Muse、Google Antigravity、Claude Desktop / Code、OpenAI Codex、Cursor、Windsurf** 以及任意 MCP 客户端；支持一键复制地址或无损合并写入本地配置（写入前自动 `.bak` 备份）。
- **全局总开关与安全预设**：随时一键暂停全部 AI 连接；内置「仅只读 / 均衡审批 / 完全放开」三档权限预设、常用文件夹管理与高危操作审批。
- **开源媒体网关 (`gateway/tenon_gateway.py`)**：内置 `view_local_image`、`preview_local_video`（`ffmpeg` 关键帧故事板）与 `share_local_media`（限时签名 HTTPS 直链 + `HTTP 206 Range` 拖动播放）。
- **⌘K 全局快捷面板 & 拖放即分享**：按 `Ctrl+K` 呼出 Spotlight 风格命令面板直达全部动作；直接把图片/视频拖进 `Tenon` 窗口即可 1 秒生成 15 分钟播放直链并复制。
- **零重新配对继承**：若本机已有 `ok-use Muse` / `pair.json` / `OkUseGeminiProxy` / `Muse` 连接，首次启动自动静默保留全部原有配对与权限，绝不覆盖。
- **独立运行**：新电脑默认存储于 `%APPDATA%\LinkDesk\`，无硬编码路径。
- **自动检查与平滑更新**：内置基于 GitHub Releases 的自动检查更新，下载后校验 `SHA-256` 并通过独立更新脚本自动覆盖重启，保留全部本地配置。
- **双主题高质感 UI**：默认温暖浅色主题，支持一键切换静谧深色主题，系统托盘静默常驻。

## 快速安装

### 方式一：下载独立安装包（推荐）
1. 前往 [Releases](https://github.com/Starlevin/Tenon/releases/latest) 下载 `Tenon-v*-win-x64.zip`。
2. 解压后双击 `Tenon.exe` 即可直接运行（自包含 `.NET 9` 运行时，无需额外安装依赖）。
3. 如需安装到系统目录并创建桌面/开始菜单快捷方式，在解压目录运行：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -AutoStart -Launch
   ```

### 方式二：从源码构建
需要 `.NET 9 SDK`（Windows）：
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -Version 3.0.2
```
产物位于 `dist/`，包含便携文件夹、ZIP 压缩包与 `SHA256SUMS.txt`（可直接上传至 GitHub Release 触发客户端自动更新）。

## 隐私与安全声明

- 本软件为**本地运行工具**，不向任何第三方收集或上传你的个人数据、密钥或操作日志。
- 独立访问令牌仅在本地保存 `SHA-256` 哈希，绝不保存明文。
- `.gitignore` 已默认排除所有 `pair.json`、`tokens.json`、私钥与运行日志。

## 许可证

MIT License © 2026 Starlevin
