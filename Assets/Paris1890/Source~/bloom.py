import sys, numpy as np
from PIL import Image, ImageFilter
src, dst = sys.argv[1], sys.argv[2]
im = Image.open(src).convert('RGB'); a = np.asarray(im).astype(np.float32) / 255
lum = a.max(-1)
bright = Image.fromarray((np.clip((lum - 0.62) / 0.38, 0, 1)[..., None] * a * 255).astype(np.uint8))
small = bright.resize((im.width // 4, im.height // 4))
glow = np.zeros_like(a)
for r, w in ((3, 0.5), (10, 0.45), (28, 0.35)):
    g = small.filter(ImageFilter.GaussianBlur(r)).resize(im.size, Image.BILINEAR)
    glow += np.asarray(g).astype(np.float32) / 255 * w
out = 1 - (1 - a) * (1 - np.clip(glow, 0, 1))  # screen
# vignette légère
yy, xx = np.mgrid[0:im.height, 0:im.width]
v = 1 - 0.35 * (((xx / im.width - 0.5) ** 2 + (yy / im.height - 0.5) ** 2) * 2.2)
Image.fromarray((np.clip(out * v[..., None], 0, 1) * 255).astype(np.uint8)).save(dst, quality=92)
