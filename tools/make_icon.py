# 把黑底贴纸图转成透明背景，并生成多尺寸 ico（需要 Pillow + numpy）
# 用法: python make_icon.py <源图片> <输出目录>
from PIL import Image, ImageDraw, ImageFilter
import numpy as np
import sys, os

src_path = sys.argv[1]
out_dir = sys.argv[2]
os.makedirs(out_dir, exist_ok=True)

src = Image.open(src_path).convert("RGB")
w, h = src.size
print("source:", w, h)

# 1) 从四个角把“与边缘连通的近黑区域”标记为背景
mark = src.copy()
fill = (255, 0, 255)
for seed in [(0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)]:
    try:
        ImageDraw.floodfill(mark, seed, fill, thresh=30)
    except Exception as e:
        print("floodfill skip", seed, e)

m = np.asarray(mark).astype(np.int16)
bg = (m[:, :, 0] == 255) & (m[:, :, 1] == 0) & (m[:, :, 2] == 255)
print("background pixels:", int(bg.sum()), "of", w * h)

rgb = np.asarray(src).astype(np.float32)
alpha = np.full((h, w), 255.0, np.float32)
alpha[bg] = 0.0

# 2) 背景边缘 3px 内做“反预乘”去黑边
bg_mask = Image.fromarray((bg * 255).astype(np.uint8))
band = np.asarray(bg_mask.filter(ImageFilter.MaxFilter(7))) > 0
band &= ~bg

lum = rgb.max(axis=2) / 255.0
solid = lum >= 0.03
safe = np.where(solid, lum, 1.0)
scaled = np.clip(rgb / safe[:, :, None], 0, 255)
ring = band & solid
rgb[ring] = scaled[ring]
alpha[ring] = lum[ring] * 255.0

# 3) 轻微平滑 alpha
alpha_img = Image.fromarray(np.clip(alpha, 0, 255).astype(np.uint8))
alpha_img = alpha_img.filter(ImageFilter.GaussianBlur(0.6))

out = Image.fromarray(np.dstack([
    np.clip(rgb, 0, 255).astype(np.uint8),
    np.asarray(alpha_img),
]), "RGBA")

# 4) 裁到内容并做成正方形（留 2% 边距）
a_arr = np.asarray(alpha_img)
ys, xs = np.where(a_arr > 8)
left, right = int(xs.min()), int(xs.max())
top, bottom = int(ys.min()), int(ys.max())
pad = int(max(right - left, bottom - top) * 0.02)
left, top = max(0, left - pad), max(0, top - pad)
right, bottom = min(w - 1, right + pad), min(h - 1, bottom + pad)
crop = out.crop((left, top, right + 1, bottom + 1))
cw, ch = crop.size
side = max(cw, ch)
canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
canvas.paste(crop, ((side - cw) // 2, (side - ch) // 2), crop)

canvas.save(os.path.join(out_dir, "icon.png"))
print("icon.png:", canvas.size)

# 5) 多尺寸 ico
canvas.save(os.path.join(out_dir, "app.ico"), format="ICO",
            sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)])
print("app.ico ok")
