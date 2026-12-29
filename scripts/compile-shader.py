"""使用 Windows 自带 d3dcompiler_47.dll 编译 HLSL ps_3_0 着色器为 WPF 可用的 .ps 字节码。"""
import ctypes
import pathlib
import sys

class ID3DBlobVtbl(ctypes.Structure):
    _fields_ = [
        ("QueryInterface", ctypes.c_void_p),
        ("AddRef", ctypes.c_void_p),
        ("Release", ctypes.CFUNCTYPE(ctypes.c_ulong, ctypes.c_void_p)),
        ("GetBufferPointer", ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)),
        ("GetBufferSize", ctypes.CFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)),
    ]

class ID3DBlob(ctypes.Structure):
    _fields_ = [("lpVtbl", ctypes.POINTER(ID3DBlobVtbl))]

def compile_hlsl(hlsl_path: pathlib.Path, out_path: pathlib.Path, entry="main", target="ps_3_0"):
    src = hlsl_path.read_bytes()
    d3d = ctypes.WinDLL("d3dcompiler_47.dll")
    D3DCompile = d3d.D3DCompile
    D3DCompile.restype = ctypes.c_long
    D3DCompile.argtypes = [
        ctypes.c_void_p, ctypes.c_size_t, ctypes.c_char_p,
        ctypes.c_void_p, ctypes.c_void_p, ctypes.c_char_p,
        ctypes.c_char_p, ctypes.c_uint, ctypes.c_uint,
        ctypes.POINTER(ctypes.POINTER(ID3DBlob)),
        ctypes.POINTER(ctypes.POINTER(ID3DBlob)),
    ]

    code_blob = ctypes.POINTER(ID3DBlob)()
    err_blob = ctypes.POINTER(ID3DBlob)()
    # D3DCOMPILE_OPTIMIZATION_LEVEL3 = 1 << 15
    hr = D3DCompile(
        src, len(src), str(hlsl_path).encode("utf-8"),
        None, None, entry.encode("ascii"),
        target.encode("ascii"), 1 << 15, 0,
        ctypes.byref(code_blob), ctypes.byref(err_blob),
    )

    if err_blob:
        ptr = err_blob.contents.lpVtbl.contents.GetBufferPointer(err_blob)
        size = err_blob.contents.lpVtbl.contents.GetBufferSize(err_blob)
        msg = ctypes.string_at(ptr, size).decode("utf-8", errors="replace").strip()
        err_blob.contents.lpVtbl.contents.Release(err_blob)
        if msg:
            print(f"[shader] compiler message:\n{msg}", file=sys.stderr)

    if hr != 0 or not code_blob:
        raise RuntimeError(f"D3DCompile failed with HRESULT=0x{hr & 0xFFFFFFFF:08X}")

    ptr = code_blob.contents.lpVtbl.contents.GetBufferPointer(code_blob)
    size = code_blob.contents.lpVtbl.contents.GetBufferSize(code_blob)
    data = ctypes.string_at(ptr, size)
    code_blob.contents.lpVtbl.contents.Release(code_blob)

    out_path.write_bytes(data)
    print(f"[shader] OK: {out_path} ({len(data)} bytes)")

if __name__ == "__main__":
    root = pathlib.Path(__file__).resolve().parent.parent
    compile_hlsl(
        root / "src" / "LinkDesk" / "Shaders" / "LiquidGlass.hlsl",
        root / "src" / "LinkDesk" / "Shaders" / "LiquidGlass.ps",
    )
