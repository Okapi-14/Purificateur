"""Ornements de HUD en fer forgé (style Belle Époque, fleur de lys arrondie). Design original.
Sortie : PNG RGBA pré-éclairés (relief, bronze sombre) + layout JSON. Usage : hud_art.py <sortie>"""
import sys, os, json, math, numpy as np
from PIL import Image
from scipy.spatial import cKDTree
from scipy.ndimage import distance_transform_edt, gaussian_filter

OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
SS = 2  # suréchantillonnage

class Canvas:
    def __init__(self, w, h):
        self.w, self.h = w * SS, h * SS
        self.hgt = np.zeros((self.h, self.w), np.float32)  # relief 0..1
        self.y, self.x = np.mgrid[0:self.h, 0:self.w].astype(np.float32)

    def stroke(self, pts, r0, r1, raise_=1.0):
        """Tige ronde le long d'une polyligne dense, rayon r0 -> r1 (unités non suréchantillonnées)."""
        pts = np.asarray(pts, np.float32) * SS
        seg = np.linalg.norm(np.diff(pts, axis=0), axis=1); L = np.concatenate([[0], np.cumsum(seg)])
        # rééchantillonnage fin
        n = max(2, int(L[-1] / 0.7)); s = np.linspace(0, L[-1], n)
        P = np.stack([np.interp(s, L, pts[:, 0]), np.interp(s, L, pts[:, 1])], 1)
        R = (r0 + (r1 - r0) * s / max(L[-1], 1e-6)) * SS
        x0, y0 = int(max(0, P[:, 0].min() - R.max() - 2)), int(max(0, P[:, 1].min() - R.max() - 2))
        x1, y1 = int(min(self.w, P[:, 0].max() + R.max() + 2)), int(min(self.h, P[:, 1].max() + R.max() + 2))
        if x1 <= x0 or y1 <= y0: return
        gy, gx = np.mgrid[y0:y1, x0:x1]
        q = np.stack([gx.ravel(), gy.ravel()], 1)
        k = min(4, len(P)); d, i = cKDTree(P).query(q, k=k)
        if k == 1: d, i = d[:, None], i[:, None]
        hh = np.sqrt(np.clip(R[i] ** 2 - d ** 2, 0, None)) / R.max()
        hh = hh.max(1).reshape(gy.shape) * raise_
        reg = self.hgt[y0:y1, x0:x1]; np.maximum(reg, hh, out=reg)

    def fill(self, mask, bevel, raise_=1.0):
        """Forme pleine avec biseau arrondi (bevel en px non suréchantillonnés)."""
        d = distance_transform_edt(mask) / (bevel * SS)
        hh = np.sqrt(1 - (1 - np.clip(d, 0, 1)) ** 2) * raise_
        np.maximum(self.hgt, hh * mask, out=self.hgt)

    def render(self, light=(-0.55, -0.7, 0.8)):
        h = gaussian_filter(self.hgt, 0.6 * SS)
        mask = (self.hgt > 0.02).astype(np.float32)
        gx = np.gradient(h, axis=1) * 22 / SS; gy = np.gradient(h, axis=0) * 22 / SS
        n = np.stack([-gx, -gy, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
        L = np.array(light, np.float32); L /= np.linalg.norm(L)
        diff = np.clip((n * L).sum(-1), 0, 1)
        Hv = L + np.array([0, 0, 1], np.float32); Hv /= np.linalg.norm(Hv)
        spec = np.clip((n * Hv).sum(-1), 0, 1) ** 24
        rng = np.random.default_rng(3)
        patina = gaussian_filter(rng.standard_normal(h.shape).astype(np.float32), 3 * SS)
        patina = (patina - patina.min()) / (np.ptp(patina) + 1e-6)
        dark = np.array([0.02, 0.018, 0.017]); bronze = np.array([0.15, 0.105, 0.065]); gold = np.array([0.85, 0.62, 0.36])
        top = np.clip(h * 1.2, 0, 1)[..., None]
        base = dark + (bronze - dark) * (diff[..., None] ** 3.0) * (0.55 + 0.6 * top) * (0.75 + 0.5 * patina[..., None])
        col = base + gold * spec[..., None] * 0.75 * (0.6 + 0.4 * top)
        col = np.clip(col, 0, 1) ** (1 / 1.9)
        # ombre portée douce
        sh = gaussian_filter(np.roll(np.roll(mask, 3 * SS, 0), 2 * SS, 1), 2.5 * SS) * 0.75
        a = np.maximum(mask, sh)
        rgb = np.where(mask[..., None] > 0, col, 0)
        img = np.dstack([rgb * (mask[..., None] > 0), a]).astype(np.float32)
        im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8), 'RGBA')
        return im.resize((self.w // SS, self.h // SS), Image.LANCZOS)

def spiral(cx, cy, r_start, turns, a0, direction=1, shrink=0.72, n=220):
    t = np.linspace(0, 1, n); ang = a0 + direction * 2 * math.pi * turns * t
    r = r_start * (shrink ** (turns * t * 2.2))
    return np.stack([cx + r * np.cos(ang), cy + r * np.sin(ang)], 1)

def bez(p0, p1, p2, p3, n=120):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2, p3 = map(np.array, (p0, p1, p2, p3))
    return (1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * p1 + 3 * (1 - t) * t ** 2 * p2 + t ** 3 * p3

def join(*parts): return np.concatenate(parts, 0)

def lily_half(c, ax, cy, scale=1.0, mirror=1):
    """Demi-fleur de lys arrondie : axe vertical en x = ax, vers le haut. mirror=1 -> moitié droite."""
    s = scale
    X = lambda dx: ax + mirror * dx * s
    Y = lambda dy: cy + dy * s
    # pétale central (moitié) : forme pleine en goutte arrondie
    m = np.zeros((c.h, c.w), bool)
    yy = c.y / SS; xx = c.x / SS
    tcoord = (Y(0) - yy) / (110 * s)  # 0 au col, 1 à la pointe
    tc = np.clip(tcoord, 0, 1)
    prof = np.where((tcoord >= 0) & (tcoord <= 1), 34 * s * np.clip(np.sin(np.pi * tc ** 0.7), 0, 1) ** 0.85 * (1 - 0.4 * tc ** 2), 0)
    dx = (xx - ax) * mirror
    m |= (dx >= -0.5) & (dx <= prof) & (tcoord >= 0) & (prof > 3.0 * s)
    c.fill(m, 7 * s, 1.0)
    # nervure centrale
    # pétale latéral : part du col, monte, s'arrondit vers l'extérieur et retombe en volute
    p = join(bez((X(6), Y(-2)), (X(40), Y(-20)), (X(70), Y(-80)), (X(100), Y(-70)), 90),
             bez((X(100), Y(-70)), (X(128), Y(-60)), (X(128), Y(-22)), (X(108), Y(-14)), 60))
    c.stroke(p, 17 * s, 10 * s)
    sp = spiral(X(98), Y(-26), 12 * s, 1.15, math.radians(20 if mirror > 0 else 160), direction=-mirror)
    c.stroke(sp, 10 * s, 4.5 * s)
    # bague (col)
    band = (np.abs(yy - Y(4)) < 8 * s) & (dx >= -0.5) & (dx <= 40 * s)
    c.fill(band, 4 * s, 0.95)
    for ry in (-1, 1):
        c.stroke([(X(0), Y(4 + ry * 8)), (X(42), Y(4 + ry * 8))], 2.6 * s, 2.6 * s, 1.0)
    # partie basse : petit pétale qui retombe + volute
    q = bez((X(8), Y(12)), (X(26), Y(40)), (X(56), Y(52)), (X(66), Y(36)), 80)
    c.stroke(q, 10 * s, 6 * s)
    c.stroke(spiral(X(58), Y(36), 8 * s, 1.0, math.radians(0 if mirror > 0 else 180), direction=-mirror), 6 * s, 3 * s)

def scroll_c(c, x, y, size, mirror=1, up=1):
    """Volute en C (terminaison)."""
    p = bez((x, y), (x + mirror * size * 0.6, y - up * size * 0.1), (x + mirror * size, y - up * size * 0.6), (x + mirror * size * 0.7, y - up * size * 0.9), 60)
    c.stroke(p, size * 0.11, size * 0.08)
    c.stroke(spiral(x + mirror * size * 0.55, y - up * size * 0.7, size * 0.18, 1.0, math.radians(-30 if mirror > 0 else 210), -mirror * up), size * 0.08, size * 0.035)

def frame_bar(c, x0, y0, x1, y1, t=4.5):
    c.stroke([(x0, y0), (x1, y0)], t, t, 0.9); c.stroke([(x0, y1), (x1, y1)], t, t, 0.9)
    c.stroke([(x1, y0), (x1, y1)], t, t, 0.9)
    for xr in np.linspace(x0 + 40, x1 - 20, 5):  # rivets
        c.stroke([(xr, y0), (xr + 0.1, y0)], t * 1.25, t * 1.25, 1.0)
        c.stroke([(xr, y1), (xr + 0.1, y1)], t * 1.25, t * 1.25, 1.0)

layout = {}

# ---------------------------------------------------------------- barre de vie joueur (haut gauche)
W, H = 780, 300
c = Canvas(W, H)
bar = dict(x0=66, y0=186, x1=720, y1=212)  # zone de remplissage dans la texture
lily_half(c, 0, 200, 1.55, 1)
frame_bar(c, 60, bar['y0'] - 6, bar['x1'] + 6, bar['y1'] + 6)
scroll_c(c, bar['x1'] + 8, bar['y0'] - 6, 34, 1, 1)
scroll_c(c, bar['x1'] + 8, bar['y1'] + 6, 34, 1, -1)
# fine tige décorative au-dessus de la barre, qui prolonge le pétale
c.stroke(bez((185, 120), (260, 160), (360, 168), (470, 170), 100), 4, 1.5, 0.8)
c.stroke(spiral(480, 166, 8, 1.0, math.radians(200), -1), 2.6, 1.1, 0.8)
im = c.render(); im.save(f'{OUT}/HUD_Vie.png')
layout['HUD_Vie'] = dict(size=[W, H], fill=bar, flasks_origin=[160, 228])

# ---------------------------------------------------------------- cadre de la barre du boss (haut centre)
W2, H2 = 1000, 170
c = Canvas(W2, H2)
cx = W2 / 2
for m in (1, -1):
    lily_half(c, cx, 100, 0.62, m)
    # rinceaux horizontaux de chaque côté
    p = bez((cx + m * 40, 104), (cx + m * 120, 70), (cx + m * 200, 140), (cx + m * 300, 106), 140)
    c.stroke(p, 7, 3.5)
    c.stroke(spiral(cx + m * 300, 96, 11, 1.1, math.radians(90), -m), 5, 2.2)
    c.stroke(bez((cx + m * 160, 104), (cx + m * 220, 70), (cx + m * 300, 70), (cx + m * 360, 98), 100), 4, 1.8, 0.8)
    c.stroke(spiral(cx + m * 362, 92, 8, 1.0, math.radians(90), -m), 3.6, 1.6, 0.8)
bbar = dict(x0=cx - 330, y0=140, x1=cx + 330, y1=150)
c.stroke([(bbar['x0'] - 6, 136), (bbar['x1'] + 6, 136)], 2.8, 2.8, 0.85)
c.stroke([(bbar['x0'] - 6, 154), (bbar['x1'] + 6, 154)], 2.8, 2.8, 0.85)
for m in (1, -1):
    c.stroke(spiral(cx + m * 342, 145, 9, 1.0, math.radians(0 if m > 0 else 180), -m), 3.5, 1.5)
im = c.render(); im.save(f'{OUT}/HUD_Boss.png')
layout['HUD_Boss'] = dict(size=[W2, H2], fill=bbar)

# ---------------------------------------------------------------- fiole (cadre forgé ; l'intérieur est dessiné par le jeu)
W3 = 56
c = Canvas(W3, W3)
th = np.linspace(0, 2 * math.pi, 200)
c.stroke(np.stack([28 + 18 * np.cos(th), 30 + 18 * np.sin(th)], 1), 3.2, 3.2)
c.stroke([(28, 4), (28, 11)], 3, 3)
c.stroke(np.stack([28 + 6 * np.cos(th), 6 + 3 * np.sin(th)], 1), 2, 2)
im = c.render(); im.save(f'{OUT}/HUD_Fiole.png')
layout['HUD_Fiole'] = dict(size=[W3, W3], inner_center=[28, 30], inner_radius=15)

json.dump(layout, open(f'{OUT}/layout.json', 'w'), indent=1)
print(json.dumps(layout))
