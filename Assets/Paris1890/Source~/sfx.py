"""SFX métalliques percutants (parade, blocage, coups) synthétisés : modes inharmoniques de lame + transitoire + reverb.
Usage : sfx.py <dossier_sortie>"""
import sys, os, numpy as np, wave
from scipy.signal import butter, sosfilt, fftconvolve

SR = 48000
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)

def t(sec): return np.arange(int(sec * SR)) / SR

def bp(x, lo, hi, order=4):
    return sosfilt(butter(order, [lo, hi], 'bandpass', fs=SR, output='sos'), x)

def hp(x, f, order=4): return sosfilt(butter(order, f, 'highpass', fs=SR, output='sos'), x)
def lp(x, f, order=4): return sosfilt(butter(order, f, 'lowpass', fs=SR, output='sos'), x)

def pad(x, n): return np.pad(x, (0, max(0, n - len(x))))[:n]

def blade(rng, f0, dur, t60, bright=1.0, pairs=True):
    """Somme de modes inharmoniques (barre libre-libre) avec paires désaccordées -> scintillement."""
    tt = t(dur); y = np.zeros_like(tt)
    ratios = [1.0, 2.756, 5.404, 8.933, 13.34, 18.64]
    for k, r in enumerate(ratios):
        f = f0 * r * (1 + rng.uniform(-0.004, 0.004))
        if f > 19000: break
        amp = (0.9 ** k) * (bright ** k) / (1 + 0.15 * k)
        tk = t60 / (1 + 0.55 * k)  # les aigus s'éteignent plus vite
        env = np.exp(-6.9 * tt / tk)
        ph = rng.uniform(0, 2 * np.pi)
        y += amp * env * np.sin(2 * np.pi * f * tt + ph)
        if pairs:  # mode jumeau légèrement désaccordé : battement « shimmer »
            df = f * rng.uniform(0.0015, 0.004)
            y += amp * 0.7 * env * np.sin(2 * np.pi * (f + df) * tt + ph + 1.0)
    return y

def click(rng, dur=0.006, lo=2500, hi=16000):
    n = rng.standard_normal(int(dur * SR)) * np.exp(-np.linspace(0, 8, int(dur * SR)))
    return bp(n, lo, hi, 2)

def shing(rng, dur, f_hi, f_lo):
    """Frottement de lame : bruit filtré en balayage descendant."""
    tt = t(dur); n = rng.standard_normal(len(tt)); y = np.zeros_like(n)
    seg = 256
    for i in range(0, len(n), seg):
        c = f_hi * (f_lo / f_hi) ** (i / len(n))
        y[i:i + seg] = bp(n[max(0, i - 512):i + seg], c * 0.8, min(c * 1.25, 23000), 2)[-len(n[i:i + seg]):]
    env = np.sin(np.pi * np.clip(tt / dur, 0, 1)) ** 0.5 * np.exp(-tt * 18)
    return y * env

def thump(f_start, f_end, dur, drive=1.5):
    tt = t(dur); f = f_end + (f_start - f_end) * np.exp(-tt * 30)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.tanh(np.sin(ph) * np.exp(-tt * 9 / dur * 0.12 * 10) * drive)

def reverb(rng, x, tail, mix, predelay=0.012, damp=6000):
    n = int(tail * SR); tt = np.arange(n) / SR
    out = []
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-6.9 * tt / tail)
        ir = lp(ir, damp, 2); ir[:int(predelay * SR)] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out.append(pad(fftconvolve(x, ir), len(x) + n))
    dry = np.pad(x, (0, n))
    return np.stack([dry * (1 - mix * 0.5) + out[0] * mix, dry * (1 - mix * 0.5) + out[1] * mix], 1)

def master(y, gain_db=3.0):
    y = y / (np.max(np.abs(y)) + 1e-9)
    y = np.tanh(y * 10 ** (gain_db / 20)) / np.tanh(10 ** (gain_db / 20))  # saturation douce = plus de punch
    y *= 10 ** (-1 / 20) / (np.max(np.abs(y)) + 1e-9)
    # fondu de fin
    f = min(len(y) // 4, int(0.05 * SR)); y[-f:] *= np.linspace(1, 0, f)[:, None]
    return y

def save(name, y):
    a = np.max(np.abs(y), 1); idx = np.nonzero(a > 10 ** (-62 / 20))[0]
    y = y[:idx[-1] + int(0.02 * SR)] if len(idx) else y
    f = min(len(y) // 4, int(0.03 * SR)); y = y.copy(); y[-f:] *= np.linspace(1, 0, f)[:, None]
    y = (np.clip(y, -1, 1) * 32767).astype(np.int16)
    with wave.open(f'{OUT}/{name}.wav', 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())

def mix(*parts):
    n = max(len(p[1]) + int(p[0] * SR) for p in parts); y = np.zeros(n)
    for off, s, g in parts:
        o = int(off * SR); y[o:o + len(s)] += s * g
    return y

def cluster(rng, base, dur, t60, ratios=(0.75, 1.0, 1.25, 1.55, 1.8), amps=(0.5, 1.0, 0.9, 0.7, 0.45)):
    """Grappe de partiels serrés entre ~2 et 5 kHz (mesurée sur la référence) : cling « plein » plutôt que cristallin."""
    tt = t(dur); y = np.zeros_like(tt)
    for k, (r_, a) in enumerate(zip(ratios, amps)):
        f = base * r_ * (1 + rng.uniform(-0.006, 0.006))
        env = np.exp(-6.9 * tt / (t60 * (1.15 - 0.1 * k)))
        ph = rng.uniform(0, 2 * np.pi); df = f * rng.uniform(0.002, 0.005)
        y += a * env * (np.sin(2 * np.pi * f * tt + ph) + 0.6 * np.sin(2 * np.pi * (f + df) * tt + ph + 1.3))
    return y

# ------------------------------------------------------------------ sons
def parry(seed):
    """Parade parfaite : CLING plein centré 2,5-4,7 kHz, corps grave, scintillement ~1 s, coup sourd."""
    r = np.random.default_rng(seed)
    b = r.uniform(2450, 2750)
    y = mix((0, click(r, 0.004, 2500, 12000), 1.8),
            (0.0005, cluster(r, b, 1.6, 1.1), 1.0),
            (0.0005, blade(r, b * 0.5, 1.2, 0.7, 0.6, False), 0.35),
            (0, shing(r, 0.07, 9000, 3000), 0.6),
            (0, thump(340, 180, 0.12, 2.0), 0.7),
            (0, thump(140, 55, 0.18, 2.0), 0.8))
    y = lp(hp(y, 40, 2), 9500, 2)
    return master(reverb(r, y, 1.4, 0.32), 4.5)

def block(seed):
    """Blocage simple : CLANK plus grave et étouffé, court."""
    r = np.random.default_rng(seed)
    f0 = r.uniform(520, 640)
    y = mix((0, click(r, 0.008, 1500, 9000), 1.6),
            (0.001, blade(r, f0, 0.6, 0.35, 0.7), 1.0),
            (0, bp(r.standard_normal(int(0.06 * SR)) * np.exp(-np.linspace(0, 6, int(0.06 * SR))), 400, 3000, 2), 1.4),
            (0, thump(130, 50, 0.16, 2.5), 1.2))
    y = lp(y, 9000, 2)
    return master(reverb(r, y, 0.9, 0.25), 6.0)

def swordhit(seed):
    """Coup d'épée sur le Colosse (pierre/armure) : impact sec + tintement court."""
    r = np.random.default_rng(seed)
    f0 = r.uniform(800, 1000)
    crunch = bp(r.standard_normal(int(0.12 * SR)), 300, 5000, 2) * np.exp(-np.linspace(0, 10, int(0.12 * SR)))
    y = mix((0, click(r, 0.006, 2000, 14000), 1.8),
            (0, crunch, 1.3),
            (0.002, cluster(r, r.uniform(1800, 2100), 0.5, 0.3), 0.6),
            (0, thump(110, 45, 0.15, 3.0), 1.0))
    return master(reverb(r, y, 0.8, 0.22), 6.0)

def posture_break(seed):
    """Posture du boss brisée : énorme CLING + grave métallique + boom + longue queue."""
    r = np.random.default_rng(seed)
    y = mix((0, click(r, 0.005, 2500, 18000), 2.5),
            (0, cluster(r, 2600, 3.0, 2.2), 1.0),
            (0, cluster(r, 1950, 2.4, 1.6), 0.5),
            (0, blade(r, 410, 3.0, 2.4, 0.8), 0.9),
            (0, shing(r, 0.25, 14000, 2500), 1.0),
            (0, thump(120, 32, 0.6, 3.0), 1.6),
            (0.04, shing(r, 0.5, 9000, 6000) * 0.5, 0.6))
    y = hp(y, 28, 2)
    return master(reverb(r, y, 3.2, 0.45, 0.02), 5.0)

def glint(seed):
    """Reflet d'alerte avant une attaque : ting cristallin aigu."""
    r = np.random.default_rng(seed)
    y = mix((0, click(r, 0.003, 6000, 18000), 1.0),
            (0, blade(r, 2600, 1.2, 1.0, 0.8), 1.0),
            (0.03, blade(r, 3900, 1.0, 0.8, 0.7), 0.5))
    return master(reverb(r, y, 1.8, 0.5), 2.0)

if __name__ == '__main__':
    for i in range(3):
        save(f'parry_{i + 1}', parry(10 + i))
        save(f'block_{i + 1}', block(20 + i))
        save(f'swordhit_{i + 1}', swordhit(30 + i))
    save('break_1', posture_break(40))
    save('glint_1', glint(50))
    print('ok')
