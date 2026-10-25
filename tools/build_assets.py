"""生成瘦身后的资源：assets/app.ico（多尺寸，含调色板压缩）与 assets/background.jpg。

用法：python tools\build_assets.py
"""
import io
import os

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "assets")
SOURCE_ICON = os.path.join(ASSETS, "icon.png")
OUT_ICO = os.path.join(ASSETS, "app.ico")
OUT_BG = os.path.join(ASSETS, "background.jpg")

# 只保留常用尺寸：16/32/48 用 RGBA，256 用量化调色板。
# 128 / 64 / 24 交给 Windows 从邻近尺寸缩放，exe 能省 20 多 KB。
FULL_COLOR_SIZES = (16, 32, 48)
PALETTE_SIZES = (256,)


def png_bytes(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG", optimize=True)
    return buffer.getvalue()


def build_icon():
    source = Image.open(SOURCE_ICON).convert("RGBA")
    frames = []

    for size in FULL_COLOR_SIZES:
        frame = source.resize((size, size), Image.LANCZOS)
        frames.append((size, png_bytes(frame)))

    for size in PALETTE_SIZES:
        frame = source.resize((size, size), Image.LANCZOS)
        # 先量化（颜色数降到 256），再转回 RGBA，
        # 这样 PNG 里仍是标准 RGBA（透明边缘平滑），但重复颜色多、压缩率高
        quantized = frame.quantize(colors=256, method=Image.FASTOCTREE).convert("RGBA")
        frames.append((size, png_bytes(quantized)))

    header = bytearray()
    header += (0).to_bytes(2, "little")      # reserved
    header += (1).to_bytes(2, "little")      # type = icon
    header += len(frames).to_bytes(2, "little")

    directory = bytearray()
    payload = bytearray()
    offset = 6 + 16 * len(frames)

    for size, data in frames:
        directory += bytes([0 if size >= 256 else size, 0 if size >= 256 else size, 0, 0])
        directory += (1).to_bytes(2, "little")    # planes
        directory += (32).to_bytes(2, "little")   # bpp
        directory += len(data).to_bytes(4, "little")
        directory += offset.to_bytes(4, "little")
        payload += data
        offset += len(data)

    with open(OUT_ICO, "wb") as handle:
        handle.write(bytes(header + directory + payload))

    total = os.path.getsize(OUT_ICO)
    print(f"app.ico: {total} bytes ({len(frames)} frames)")
    for size, data in frames:
        print(f"  {size}x{size}: {len(data)} bytes")


def build_background():
    source = Image.open(os.path.join(ASSETS, "background_src.jpg")).convert("RGB")
    # 和默认窗口一样大，初始显示不缩放；窗口拉大时由 GDI+ 拉伸
    source.resize((760, 478), Image.LANCZOS).save(
        OUT_BG, "JPEG", quality=70, optimize=True, progressive=True
    )
    print(f"background.jpg: {os.path.getsize(OUT_BG)} bytes")


if __name__ == "__main__":
    build_icon()
    if os.path.exists(os.path.join(ASSETS, "background_src.jpg")):
        build_background()
