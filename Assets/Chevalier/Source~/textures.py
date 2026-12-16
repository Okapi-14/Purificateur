"""Textures PBR tileables du chevalier + sprites d'effets (pétales, flocons).
BaseColor (sRGB), Normal (OpenGL), MaskMap (R = métal, G = occlusion, B = 0, A = lissé).
Usage : python textures.py <dossier>"""
import numpy as np, sys, os
from PIL import Image
from scipy.ndimage import gaussian_filter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)


def fbm(n, seed, lo=2, hi=None, beta=2.0, aniso=(1.0, 1.0)):
    rng = np.random.default_rng(seed)
    w = rng.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None] * n * aniso[1]
    fx = np.fft.fftfreq(n)[None, :] * n * aniso[0]
    k = np.sqrt(fx ** 2 + fy ** 2)
    hi = hi or n / 2
    filt = np.where((k >= lo) & (k <= hi), 1.0 / np.maximum(k, 1e-6) ** (beta / 2), 0)
    r = np.real(np.fft.ifft2(np.fft.fft2(w) * filt))
    r -= r.min(); r /= r.max()
    return r


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    l = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
    return np.stack([nx / l, ny / l, nz / l], -1) * 0.5 + 0.5


def ao_from_height(h, radius):
    blur = gaussian_filter(h, radius, mode='wrap')
    return np.clip(1 - np.clip(blur - h, 0, None) * 4, 0.35, 1)


def save(name, base, height, nstrength, metal, smooth, ao=None, alpha=None):
    if ao is None:
        ao = ao_from_height(height, base.shape[0] / 128)
    base = np.clip(base, 0, 1)
    rgb = (base ** (1 / 2.2) * 255).astype(np.uint8)
    if alpha is not None:
        Image.fromarray(np.dstack([rgb, (np.clip(alpha, 0, 1) * 255).astype(np.uint8)]), 'RGBA').save(f"{OUT}/{name}_BaseColor.png")
    else:
        Image.fromarray(rgb).save(f"{OUT}/{name}_BaseColor.png")
    Image.fromarray((normal_from_height(height, nstrength) * 255).astype(np.uint8)).save(f"{OUT}/{name}_Normal.png")
    m = np.stack([np.broadcast_to(metal, height.shape), ao, np.zeros_like(height), np.broadcast_to(smooth, height.shape)], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8), 'RGBA').save(f"{OUT}/{name}_MaskMap.png")
    print('ok', name)


def col(*c):
    return np.array(c, dtype=np.float32)


def scratches(n, seed, count, length, width=1.0):
    rng = np.random.default_rng(seed)
    img = np.zeros((n, n), np.float32)
    for _ in range(count):
        x0, y0 = rng.uniform(0, n, 2)
        a = rng.uniform(0, np.pi) if rng.random() < 0.4 else rng.normal(0.4, 0.25)
        L = rng.uniform(0.3, 1.0) * length
        t = np.linspace(0, L, int(L * 2))
        xs = (x0 + np.cos(a) * t + np.sin(t * 0.05) * 3).astype(int) % n
        ys = (y0 + np.sin(a) * t).astype(int) % n
        img[ys, xs] = np.maximum(img[ys, xs], rng.uniform(0.4, 1.0))
    return np.clip(gaussian_filter(img, width, mode='wrap') * 3, 0, 1)


def acier(n=1024, seed=5):
    """Acier noirci, martelé, rayé, avec rouille sombre dans les creux."""
    dents = fbm(n, seed, lo=6, hi=60, beta=3.0)
    fine = fbm(n, seed + 1, lo=60, beta=1.2)
    sc = scratches(n, seed + 2, 260, 140, 0.6) * 0.8
    rust = np.clip((fbm(n, seed + 3, lo=3, hi=80, beta=2.4) - 0.55) * 5, 0, 1)
    grime = fbm(n, seed + 4, lo=2, hi=30, beta=2.0)
    h = dents * 0.7 + fine * 0.1 - sc * 0.15 - rust * 0.12
    base = col(0.028, 0.029, 0.033) * (0.75 + 0.5 * grime[..., None])
    base = base * (1 - rust[..., None]) + col(0.045, 0.026, 0.016) * rust[..., None]
    base = base + col(0.06, 0.06, 0.064) * sc[..., None] * (1 - rust[..., None])
    metal = 1.0 - rust * 0.7
    smooth = 0.5 + 0.18 * (grime - 0.5) + 0.25 * sc - rust * 0.35
    save('Acier', base, h, 3.0, metal, smooth)


def cuir(n=1024, seed=15):
    grain = fbm(n, seed, lo=80, beta=1.0)
    crease = fbm(n, seed + 1, lo=4, hi=40, beta=2.5, aniso=(1.0, 0.35))
    wear = fbm(n, seed + 2, lo=2, hi=20)
    h = grain * 0.3 + crease * 0.7
    base = col(0.05, 0.03, 0.019) * (0.6 + 0.6 * wear[..., None]) * (0.85 + 0.3 * grain[..., None])
    save('Cuir', base, h, 4.0, 0.0, 0.25 + 0.25 * wear)


def maille(n=1024, rings=16):
    """Cotte de mailles : anneaux entrelacés (rangées décalées)."""
    y, x = np.mgrid[0:n, 0:n] / n * rings
    h = np.zeros((n, n))
    for oy, ox in ((0, 0), (0.5, 0.5)):
        fx = (x + ox) % 1 - 0.5
        fy = ((y + oy) % 1 - 0.5) * 1.15
        r = np.sqrt(fx ** 2 + fy ** 2)
        ring = np.clip(1 - np.abs(r - 0.36) / 0.1, 0, 1)
        h = np.maximum(h, ring ** 0.6 * (0.9 + 0.1 * np.sign(fx) * (1 if oy else -1)))
    var = fbm(n, 31, lo=2, hi=30)
    base = col(0.04, 0.04, 0.045) * (0.3 + 0.9 * h[..., None]) * (0.8 + 0.4 * var[..., None])
    ao = 0.25 + 0.75 * h
    save('Maille', base, h, 10.0, h * 0.9 + 0.1, 0.35 + 0.25 * h, ao=ao)


def tissu(n=1024, seed=41):
    """Laine sombre usée ; l'alpha contient un bruit qui sert à déchirer les bords de la cape."""
    y, x = np.mgrid[0:n, 0:n]
    weave = (np.sin(x / n * np.pi * 2 * 160) * np.sin(y / n * np.pi * 2 * 160)) * 0.5 + 0.5
    fib = fbm(n, seed, lo=100, beta=0.8)
    stain = fbm(n, seed + 1, lo=2, hi=24, beta=2.2)
    h = weave * 0.6 + fib * 0.4
    base = col(0.022, 0.024, 0.03) * (0.7 + 0.6 * stain[..., None]) * (0.8 + 0.35 * h[..., None])
    tear = fbm(n, seed + 2, lo=3, hi=90, beta=2.0)
    save('Tissu', base, h, 2.0, 0.0, 0.12 + 0.1 * stain, alpha=tear)


def fx(n=256):
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
    # pétale : goutte allongée, bord adouci, nervure centrale plus claire
    py = (y + 1) / 2
    w = 0.55 * np.sin(np.clip(py, 0, 1) * np.pi) ** 0.8 * (1 - 0.25 * py)
    d = np.abs(x) / np.maximum(w, 1e-3)
    a = np.clip((1 - d) * 4, 0, 1) * np.clip(py * 8, 0, 1) * np.clip((1 - py) * 6, 0, 1)
    vein = 1 - 0.35 * np.exp(-(x / 0.04) ** 2)
    rgb = np.clip(np.stack([vein, vein, vein], -1) * (0.75 + 0.25 * d[..., None]), 0, 1)
    Image.fromarray(np.dstack([(rgb * 255).astype(np.uint8), (a * 255).astype(np.uint8)]), 'RGBA').save(f'{OUT}/FX_Petale.png')
    # flocon : étoile à 6 branches + coeur doux
    r = np.sqrt(x ** 2 + y ** 2); th = np.arctan2(y, x)
    arms = np.exp(-(np.abs(np.sin(th * 3)) * r / 0.035) ** 2) * np.clip(1 - r, 0, 1)
    side = np.exp(-(np.abs(np.sin(th * 3 + 0.5)) * np.abs(r - 0.45) / 0.03) ** 2) * (r < 0.65)
    core = np.exp(-(r / 0.18) ** 2)
    a = np.clip(arms + side * 0.6 + core, 0, 1)
    Image.fromarray(np.dstack([np.full((n, n, 3), 255, np.uint8), (a * 255).astype(np.uint8)]), 'RGBA').save(f'{OUT}/FX_Flocon.png')
    # halo doux
    a = np.exp(-(r / 0.45) ** 2) * np.clip(1 - r, 0, 1)
    Image.fromarray(np.dstack([np.full((n, n, 3), 255, np.uint8), (a * 255).astype(np.uint8)]), 'RGBA').save(f'{OUT}/FX_Halo.png')
    print('ok fx')


acier(); cuir(); maille(); tissu(); fx()
