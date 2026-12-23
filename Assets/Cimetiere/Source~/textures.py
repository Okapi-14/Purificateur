"""Génère des textures PBR tileables (BaseColor, Normal OpenGL, MaskMap) pour le pack Paris 1890.
MaskMap : R = métal, G = occlusion, B = 0, A = smoothness (compatible URP, HDRP et Built-in)."""
import numpy as np, sys, os
from PIL import Image
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)

def fbm(n, seed, lo=2, hi=None, beta=2.0, aniso=(1.0, 1.0)):
    """Bruit fractal périodique (tileable) via FFT. aniso étire les fréquences en x/y."""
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
    # OpenGL (Y+ vers le haut) : l'image a y vers le bas, donc +dy
    nx, ny, nz = -dx, dy, np.ones_like(h)
    l = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
    return np.stack([nx / l, ny / l, nz / l], -1) * 0.5 + 0.5

def ao_from_height(h, radius):
    blur = gaussian_filter(h, radius, mode='wrap')
    return np.clip(1 - np.clip(blur - h, 0, None) * 4, 0.35, 1)

def save(name, base, height, nstrength, metal, smooth, ao=None):
    if ao is None:
        ao = ao_from_height(height, base.shape[0] / 128)
    base = np.clip(base * ao[..., None] ** 0.5, 0, 1)
    Image.fromarray((base ** (1 / 2.2) * 255).astype(np.uint8)).save(f"{OUT}/{name}_BaseColor.png")
    n = normal_from_height(height, nstrength)
    Image.fromarray((n * 255).astype(np.uint8)).save(f"{OUT}/{name}_Normal.png")
    m = np.stack([np.broadcast_to(metal, height.shape), ao, np.zeros_like(height),
                  np.broadcast_to(smooth, height.shape)], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8), 'RGBA').save(f"{OUT}/{name}_MaskMap.png")
    print('ok', name)

def lerp(a, b, t):
    return a + (b - a) * t

def col(*c):
    return np.array(c, dtype=np.float32)

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- Pierre de taille (2 m x 2 m)
def pierre(n=2048, seed=1):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n] / n
    rows = 5  # assises de 40 cm
    row = np.floor(y * rows).astype(int)
    fy = y * rows - row
    # coupe des blocs : longueur variable par assise
    blockid = np.zeros((n, n), int); fx = np.zeros((n, n))
    for r in range(rows):
        cuts = [0.0]
        while cuts[-1] < 1.0:
            cuts.append(cuts[-1] + rng.uniform(0.28, 0.55))
        cuts = np.array(cuts) / cuts[-1] if cuts[-1] > 1.15 else np.array(cuts[:-1] + [1.0])
        off = rng.uniform(0, 1)
        m = row == r
        xs = (x[m] + off) % 1.0
        idx = np.searchsorted(cuts, xs, side='right') - 1
        left = cuts[idx]; right = cuts[idx + 1]
        blockid[m] = r * 100 + idx
        fx[m] = np.minimum(xs - left, right - xs) * n  # distance px au joint vertical
    dy = np.minimum(fy, 1 - fy) * n / rows
    d = np.minimum(fx, dy)  # distance au joint en px
    joint = 1 - smoothstep(2, 7, d)
    bevel = smoothstep(2, 16, d)
    chips = fbm(n, seed + 3, 8, 200, 1.6)
    noise_f = fbm(n, seed + 4, 30, n / 2, 1.2)
    noise_l = fbm(n, seed + 5, 2, 40, 2.4)
    erosion = (chips > 0.72) * (1 - bevel) * 0.5
    height = bevel * 0.8 + noise_f * 0.12 + noise_l * 0.1 - erosion
    # couleur : calcaire lutétien crème + variation par bloc + coulures de crasse verticales
    tint = np.array([rng.uniform(-0.06, 0.06) for _ in range(rows * 100)])[blockid]
    base = col(0.25, 0.22, 0.175)[None, None] * (1 + tint[..., None]) * (0.85 + 0.3 * noise_l[..., None])
    base *= (0.92 + 0.16 * noise_f[..., None])
    streak = fbm(n, seed + 6, 2, 24, 2.0, aniso=(0.5, 3))
    grime = smoothstep(0.35, 0.8, streak * 0.7 + noise_l * 0.3)
    base = lerp(base, col(0.17, 0.155, 0.13)[None, None], grime[..., None] * 0.75)
    base = lerp(base, col(0.22, 0.2, 0.18)[None, None], joint[..., None] * 0.8)
    moss = smoothstep(0.78, 0.92, fbm(n, seed + 7, 4, 100, 2.0)) * joint
    base = lerp(base, col(0.12, 0.14, 0.07)[None, None], moss[..., None])
    smooth = 0.12 + 0.1 * grime + 0.05 * noise_f
    save('Pierre', base, height, 6.0, 0.0, smooth)

# ---------------------------------------------------------------- Pavés de granit (2 m x 2 m)
def paves(n=2048, seed=11):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n] / n
    rows = 14
    row = np.floor(y * rows).astype(int); fy = y * rows - row
    h = np.zeros((n, n)); sid = np.zeros((n, n), int)
    edgen = fbm(n, seed + 9, 20, 300, 1.3)
    for r in range(rows):
        cuts = [0.0]
        while cuts[-1] < 1:
            cuts.append(cuts[-1] + rng.uniform(0.07, 0.11))
        cuts = np.array(cuts) / cuts[-1]
        off = rng.uniform(0, 1)
        m = row == r
        xs = (x[m] + off) % 1.0
        idx = np.searchsorted(cuts, xs, side='right') - 1
        idx = np.clip(idx, 0, len(cuts) - 2)
        dx = np.minimum(xs - cuts[idx], cuts[idx + 1] - xs) * n
        sid[m] = r * 1000 + idx
        dyy = np.minimum(fy[m], 1 - fy[m]) * n / rows
        dd = np.minimum(dx, dyy) + (edgen[m] - 0.5) * 14 - rng.uniform(0, 4)
        dd = np.minimum(dd, np.hypot(np.maximum(0, 18 - dx), np.maximum(0, 18 - dyy)) * -1 + 18 + 0 * dd) if False else dd
        # bombé arrondi + légère inclinaison aléatoire par pavé
        h[m] = np.sqrt(np.clip((dd - 3) / 26, 0, 1)) * (0.75 + rng.uniform(-0.1, 0.1))
    gapnoise = fbm(n, seed + 1, 20, 400, 1.4)
    h = h - (h < 0.25) * gapnoise * 0.15
    fine = fbm(n, seed + 2, 60, n / 2, 1.0)
    h += fine * 0.06
    nid = sid.max() + 1
    tints = rng.uniform(-1, 1, (nid, 3)) * [0.04, 0.03, 0.04] + rng.uniform(-0.25, 0.25, (nid, 1))
    base = col(0.13, 0.125, 0.125)[None, None] * (1 + tints[sid]) * (0.85 + 0.3 * fine[..., None])
    speck = (fbm(n, seed + 3, 200, n / 2, 0.5) > 0.7)
    base = lerp(base, col(0.5, 0.47, 0.45)[None, None], speck[..., None] * 0.35)
    gap = 1 - smoothstep(0.15, 0.35, h)
    base = lerp(base, col(0.07, 0.06, 0.05)[None, None], gap[..., None])
    # flaques : zones basses à grande échelle -> lisse et sombre
    wet = smoothstep(0.55, 0.75, fbm(n, seed + 4, 2, 20, 2.5))
    base *= (1 - 0.35 * wet[..., None])
    smooth = 0.25 + 0.1 * (h > 0.5) + 0.55 * wet
    save('Paves', base, h, 9.0, 0.0, smooth)

# ---------------------------------------------------------------- Fonte peinte vert sombre (1 m)
def fonte(n=1024, seed=21):
    y, x = np.mgrid[0:n, 0:n] / n
    big = fbm(n, seed, 2, 60, 2.2); fine = fbm(n, seed + 1, 40, n / 2, 1.1)
    chips = smoothstep(0.70, 0.74, fbm(n, seed + 2, 6, 200, 1.7) * 0.8 + big * 0.2)
    rust_s = fbm(n, seed + 3, 3, 40, 1.8, aniso=(0.5, 3))
    paint = col(0.035, 0.06, 0.045)[None, None] * (0.8 + 0.4 * big[..., None])
    iron = col(0.12, 0.08, 0.06)[None, None] * (0.7 + 0.6 * fine[..., None])
    rust = col(0.25, 0.1, 0.04)[None, None]
    base = lerp(paint, iron, chips[..., None])
    rs = smoothstep(0.6, 0.85, rust_s) * (0.4 + 0.6 * chips)
    base = lerp(base, rust, rs[..., None] * 0.7)
    height = 0.5 - chips * 0.3 + fine * 0.05 + big * 0.1
    metal = chips * 0.6 * (1 - rs)
    smooth = lerp(0.45, 0.2, chips) - 0.15 * rs + 0.05 * fine
    save('Fonte', base, height, 4.0, metal, smooth)

# ---------------------------------------------------------------- Zinc de toiture à joints debout (2 m)
def zinc(n=1024, seed=31):
    y, x = np.mgrid[0:n, 0:n] / n
    seams = 4  # 50 cm
    fx = (x * seams) % 1
    d = np.minimum(fx, 1 - fx) * n / seams
    seam = 1 - smoothstep(2, 8, d)
    trans = (np.abs(((y * 2) % 1) - 0.5) < 0.004)  # agrafe transversale
    big = fbm(n, seed, 2, 40, 2.2)
    streak = fbm(n, seed + 1, 2, 50, 1.8, aniso=(0.4, 4))
    ox = smoothstep(0.45, 0.8, streak * 0.6 + big * 0.4)
    base = col(0.17, 0.19, 0.2)[None, None] * (0.85 + 0.3 * big[..., None])
    base = lerp(base, col(0.32, 0.34, 0.33)[None, None], ox[..., None] * 0.5)
    base = lerp(base, col(0.1, 0.1, 0.1)[None, None], smoothstep(0.75, 0.95, streak)[..., None] * 0.5)
    height = seam * 1.0 + big * 0.05 - trans * 0.1
    metal = 0.75 - 0.5 * ox
    smooth = 0.45 - 0.25 * ox
    save('Zinc', base, height, 12.0, metal, smooth)

# ---------------------------------------------------------------- Bois vieilli (planches, 1 m)
def bois(n=1024, seed=41):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n] / n
    planks = 6
    p = np.floor(x * planks).astype(int); fx = x * planks - p
    d = np.minimum(fx, 1 - fx) * n / planks
    gap = 1 - smoothstep(1, 4, d)
    grain = np.zeros((n, n))
    for i in range(planks):
        g = fbm(n, seed + 10 + i, 2, 300, 1.4, aniso=(0.15, 8))
        grain[p == i] = g[p == i]
    knots = smoothstep(0.86, 0.95, fbm(n, seed + 2, 8, 60, 2.0))
    tint = rng.uniform(-0.12, 0.12, planks)[p]
    dark = col(0.07, 0.045, 0.028); light = col(0.17, 0.115, 0.07)
    base = lerp(dark[None, None], light[None, None], (grain * (1 + tint))[..., None])
    weather = fbm(n, seed + 3, 2, 30, 2.2)
    base = lerp(base, col(0.16, 0.155, 0.145)[None, None], smoothstep(0.5, 0.9, weather)[..., None] * 0.6)
    base = lerp(base, col(0.06, 0.04, 0.03)[None, None], np.maximum(gap, knots)[..., None] * 0.85)
    height = 0.6 + grain * 0.2 - gap * 0.6 - knots * 0.1
    save('Bois', base, height, 5.0, 0.0, 0.18 + 0.1 * grain)

# ---------------------------------------------------------------- Affiches anciennes pour colonne (1 x 1, sans texte réel)
def affiches(n=1024, seed=51):
    rng = np.random.default_rng(seed)
    base = np.ones((n, n, 3)) * col(0.4, 0.36, 0.28)
    palette = [col(0.6, 0.15, 0.1), col(0.8, 0.65, 0.3), col(0.15, 0.25, 0.35), col(0.85, 0.8, 0.65),
               col(0.2, 0.3, 0.2), col(0.75, 0.45, 0.2)]
    for _ in range(26):
        w, hgt = rng.integers(n // 6, n // 3), rng.integers(n // 4, n // 2)
        x0, y0 = rng.integers(0, n), rng.integers(0, n)
        c = palette[rng.integers(len(palette))]
        ys = np.arange(y0, y0 + hgt) % n; xs = np.arange(x0, x0 + w) % n
        block = np.ones((hgt, w, 3)) * c
        # bandeaux de "titres" et lignes de pseudo-texte illisible
        tc = palette[rng.integers(len(palette))] * 0.4
        for k in range(rng.integers(2, 6)):
            ly = rng.integers(4, hgt - 10); lh = rng.integers(3, 14)
            lw = rng.integers(w // 3, w - 8)
            seg = (np.random.default_rng(k).random(lw) > 0.25)
            block[ly:ly + lh, 4:4 + lw][:, seg] = tc
        block[:6] *= 0.6; block[-6:] *= 0.6
        base[np.ix_(ys, xs)] = block
    tear = fbm(n, seed + 1, 3, 200, 1.6)
    age = fbm(n, seed + 2, 2, 60, 2.0)
    base = base * (0.45 + 0.35 * age[..., None])
    base = lerp(base, col(0.2, 0.17, 0.12)[None, None], smoothstep(0.7, 0.9, tear)[..., None])
    height = 0.5 - smoothstep(0.7, 0.9, tear) * 0.3 + fbm(n, seed + 3, 50, n / 2, 1.0) * 0.08
    save('Affiches', base, height, 3.0, 0.0, 0.15)

if __name__ == '__main__' and len(sys.argv) == 2:
    for f in (pierre, paves, fonte, zinc, bois, affiches):
        f()

# ================================================================ variantes mouillées (pluie)
def mouille(name, puddle_amount, seed):
    """Assombrit l'albédo et rend lisses les zones basses + flaques (PBR mouillé)."""
    bc = np.asarray(Image.open(f"{OUT}/{name}_BaseColor.png")).astype(np.float32) / 255
    mk = np.asarray(Image.open(f"{OUT}/{name}_MaskMap.png")).astype(np.float32) / 255
    nm = np.asarray(Image.open(f"{OUT}/{name}_Normal.png")).astype(np.float32) / 255
    n = bc.shape[0]
    lin = bc ** 2.2
    low = 1 - mk[..., 1]  # occlusion = creux
    puddle = smoothstep(0.62 - puddle_amount, 0.75 - puddle_amount, fbm(n, seed, 2, 18, 2.6))
    wet = np.clip(0.75 + low * 0.5, 0, 1)
    lin = lin * (1 - 0.45 * wet[..., None]) * (1 - 0.35 * puddle[..., None])
    smooth = np.clip(np.maximum(mk[..., 3] + 0.45 * wet, puddle * 0.98), 0, 0.98)
    # dans les flaques, la normale s'aplatit (surface d'eau)
    flat = np.array([0.5, 0.5, 1.0])
    nm = nm * (1 - puddle[..., None] * 0.9) + flat * puddle[..., None] * 0.9
    Image.fromarray((np.clip(lin, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).save(f"{OUT}/{name}Mouille_BaseColor.png")
    Image.fromarray((np.clip(nm, 0, 1) * 255).astype(np.uint8)).save(f"{OUT}/{name}Mouille_Normal.png")
    mk2 = mk.copy(); mk2[..., 3] = smooth
    Image.fromarray((mk2 * 255).astype(np.uint8), 'RGBA').save(f"{OUT}/{name}Mouille_MaskMap.png")
    print('ok', name + 'Mouille')

def fx(n=256):
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n
    r = np.hypot(x - 0.5, y - 0.5) * 2
    def save_a(name, a, rgb=(1, 1, 1)):
        img = np.dstack([np.ones_like(a) * rgb[0], np.ones_like(a) * rgb[1], np.ones_like(a) * rgb[2], np.clip(a, 0, 1)])
        Image.fromarray((img * 255).astype(np.uint8), 'RGBA').save(f"{OUT}/FX_{name}.png")
    # halo : coeur + queue large (pour les lampes)
    save_a('Halo', np.exp(-(r / 0.12) ** 2) * 0.9 + np.exp(-r / 0.28) * 0.5 * (r < 1) * (1 - r))
    # goutte de pluie : trait vertical fin, fondu aux extrémités
    save_a('Goutte', np.exp(-((x - 0.5) / 0.06) ** 2) * np.sin(np.pi * y) ** 0.6)
    # poussière / braise : point doux
    save_a('Poussiere', np.clip(1 - r, 0, 1) ** 2.5)
    # éclaboussure : anneau
    save_a('Eclabousse', np.exp(-((r - 0.75) / 0.08) ** 2) * (r < 1))
    # rayon : dégradé vertical + stries de poussière
    stripes = fbm(n, 99, 2, 40, 1.5, aniso=(1, 0.05))
    a = (np.sin(np.pi * x) ** 2) * (y ** 1.3) * (0.55 + 0.45 * stripes)
    save_a('Rayon', a)
    print('ok fx')

if __name__ == '__main__' and len(sys.argv) > 2 and sys.argv[2] == 'pluie':
    mouille('Paves', 0.08, 201); mouille('Pierre', -0.6, 202); fx()

# ================================================================ cimetière
def pierre_variant(name, base_col, grime_amt, moss_amt, seed, rows=5, lichen=False):
    rng = np.random.default_rng(seed); n = 1024
    y, x = np.mgrid[0:n, 0:n] / n
    row = np.floor(y * rows).astype(int); fy = y * rows - row
    blockid = np.zeros((n, n), int); fx = np.zeros((n, n))
    for r in range(rows):
        cuts = [0.0]
        while cuts[-1] < 1.0: cuts.append(cuts[-1] + rng.uniform(0.3, 0.6))
        cuts = np.array(cuts) / cuts[-1]
        off = rng.uniform(0, 1); m = row == r; xs = (x[m] + off) % 1.0
        idx = np.clip(np.searchsorted(cuts, xs, side='right') - 1, 0, len(cuts) - 2)
        blockid[m] = r * 100 + idx
        fx[m] = np.minimum(xs - cuts[idx], cuts[idx + 1] - xs) * n
    d = np.minimum(fx, np.minimum(fy, 1 - fy) * n / rows)
    joint = 1 - smoothstep(1.5, 5, d); bevel = smoothstep(1.5, 10, d)
    nf = fbm(n, seed + 1, 30, n / 2, 1.2); nl = fbm(n, seed + 2, 2, 40, 2.4)
    chips = fbm(n, seed + 3, 8, 200, 1.6)
    height = bevel * 0.8 + nf * 0.14 + nl * 0.1 - (chips > 0.7) * (1 - bevel) * 0.5
    tint = rng.uniform(-0.07, 0.07, rows * 100)[blockid]
    base = col(*base_col)[None, None] * (1 + tint[..., None]) * (0.82 + 0.36 * nl[..., None]) * (0.9 + 0.2 * nf[..., None])
    streak = fbm(n, seed + 6, 2, 24, 2.0, aniso=(0.5, 3))
    grime = smoothstep(0.35, 0.8, streak * 0.7 + nl * 0.3)
    base = lerp(base, col(0.05, 0.05, 0.045)[None, None], grime[..., None] * grime_amt)
    base = lerp(base, col(0.07, 0.065, 0.06)[None, None], joint[..., None] * 0.85)
    moss = smoothstep(0.45, 0.7, fbm(n, seed + 7, 3, 80, 2.0) * 0.6 + y * 0.2 + joint * 0.3) * moss_amt
    base = lerp(base, col(0.06, 0.09, 0.025)[None, None], moss[..., None])
    if lichen:
        li = smoothstep(0.78, 0.9, fbm(n, seed + 8, 10, 300, 1.5))
        base = lerp(base, col(0.32, 0.31, 0.22)[None, None], li[..., None] * 0.6)
    smooth = 0.1 + 0.1 * grime + 0.05 * moss
    save(name, base, height + moss * 0.1, 6.0, 0.0, smooth)

def marbre(seed=71):
    n = 1024; y, x = np.mgrid[0:n, 0:n] / n
    v = fbm(n, seed, 2, 60, 2.0); w = fbm(n, seed + 1, 4, 200, 1.6)
    veins = 1 - smoothstep(0.0, 0.12, np.abs(np.sin((x * 2 + y + v * 3 + w * 0.5) * np.pi)))
    base = col(0.55, 0.54, 0.5)[None, None] * (0.85 + 0.2 * v[..., None])
    base = lerp(base, col(0.2, 0.2, 0.2)[None, None], veins[..., None] * 0.5)
    streak = fbm(n, seed + 2, 2, 30, 2.0, aniso=(0.5, 3))
    grime = smoothstep(0.4, 0.85, streak)
    base = lerp(base, col(0.12, 0.12, 0.11)[None, None], grime[..., None] * 0.3)
    li = smoothstep(0.75, 0.9, fbm(n, seed + 3, 10, 300, 1.5))
    base = lerp(base, col(0.25, 0.27, 0.12)[None, None], li[..., None] * 0.5)
    h = 0.5 + 0.05 * w - li * 0.03
    save('Marbre', base, h, 3.0, 0.0, 0.35 - 0.2 * grime)

if __name__ == '__main__' and len(sys.argv) > 2 and sys.argv[2] == 'cimetiere':
    pierre_variant('PierreCrypte', (0.22, 0.2, 0.165), 0.8, 0.35, 301, 5, lichen=True)
    pierre_variant('PierreSombre', (0.085, 0.085, 0.085), 0.5, 0.15, 302, 3)
    pierre_variant('PierreMousse', (0.16, 0.15, 0.12), 0.9, 0.85, 303, 4)
    marbre()
