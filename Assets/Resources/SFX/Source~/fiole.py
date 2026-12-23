"""Sons de la fiole d'énergie : prise (flask_grab), craquage (flask_crack), fluide aspiré par le bras (flask_heal).
Bâtis sur les mixages déjà validés de Resources/SFX (acier lourd, grave) ; le verre est baissé pour ne pas faire jouet.
Usage : fiole.py <dossier_verre> ; verre = bfh1_glass_breaking_01/03/04.ogg, renommés verre_01/03/04.ogg."""
import sys, os
from fractions import Fraction
import numpy as np, soundfile as sf
from scipy.signal import butter, sosfilt, resample_poly
SR = 48000
SFX = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
rng = np.random.default_rng(7)
db = lambda g: 10 ** (g / 20)


def load(n, g=0., p=1., at=0., tau=None, dur=None, skip=0., lp=None, hp=None, rev=False, rise=0.):
    x, sr = sf.read(os.path.join(sys.argv[1], n + '.ogg') if n.startswith('verre') else os.path.join(SFX, n + '.wav'), always_2d=True)
    x = x.mean(1)[int(skip * sr):]
    if dur: x = x[:int(dur * p * sr)]
    f = Fraction(SR / sr / p).limit_denominator(60)
    x = resample_poly(x, f.numerator, f.denominator)
    if lp: x = sosfilt(butter(2, lp, 'lowpass', fs=SR, output='sos'), x)
    if hp: x = sosfilt(butter(2, hp, 'highpass', fs=SR, output='sos'), x)
    x = x / (np.abs(x).max() + 1e-9)
    if tau: x = x * np.exp(-np.arange(len(x)) / SR / tau)
    if rev: x = x[::-1].copy()
    k = min(len(x) // 3, int(.02 * SR)); x[-k:] *= np.linspace(1, 0, k)
    if rise: k = min(len(x), int(rise * SR)); x[:k] *= np.linspace(0, 1, k) ** 1.5
    return at, x * db(g)


def mix(*parts):
    n = max(int(a * SR) + len(x) for a, x in parts); y = np.zeros(n)
    for a, x in parts: i = int(a * SR); y[i:i + len(x)] += x
    return y


def save(name, y, dur, peak, wet=-18, room=.5, drive=0.):
    n = int(room * SR); t = np.arange(n) / SR
    out = []
    for c in range(2):   # petit écho de cour, un par canal
        ir = sosfilt(butter(1, 3500, 'lowpass', fs=SR, output='sos'), rng.standard_normal(n)) * np.exp(-t * 6.9 / room)
        ir /= np.sqrt((ir ** 2).sum()); w = np.convolve(y, ir) * db(wet)
        w[:len(y)] += y; out.append(w)
    s = np.stack(out, 1)[:int(dur * SR)]
    k = int(.12 * SR); s[-k:] *= np.linspace(1, 0, k)[:, None]
    if drive: s = np.tanh(s / np.abs(s).max() * db(drive))   # écrase la pointe d'attaque : le corps du son ressort
    s *= db(peak) / np.abs(s).max()
    sf.write(os.path.join(SFX, name + '.wav'), s, SR, subtype='PCM_16')
    print(name, round(len(s) / SR, 2), 's, rms', round(20 * np.log10(np.sqrt((s ** 2).mean())), 1), 'dB')


save('flask_grab_1', mix(load('jump_1', 0, .95), load('knight_lift_2', -9, 1.5, dur=.35, at=.03, tau=.15)), .5, -5)
for i, v in enumerate(('01', '03')):
    save(f'flask_crack_{i + 1}', mix(
        load(f'block_{i + 1}', -2, 1.15, tau=.12), load(f'swordhit_{i + 1}', -7, .8, tau=.08),       # la main d'acier se ferme
        load('verre_' + v, 0, .72, lp=6500, tau=.35), load('verre_04', -8, .55, at=.03, lp=4000, tau=.3),   # le verre épais cède
        load('shatter_1', -12, 1.1, at=.0, skip=.24, tau=.3)), 1., -2, drive=8)
grains = [load('verre_04', -19 - 5 * rng.random(), .8 + .5 * rng.random(), at=.18 + .85 * k / 15, skip=.05 + .02 * k, dur=.07, lp=5000, hp=900) for k in range(16)]
save('flask_heal_1', mix(
    load('hum_1', 0, 1.25, dur=1.35, rise=.5, tau=1.2),                          # le noyau du bras s'emballe
    load('shatter_2', -7, .8, skip=.3, dur=1.0, rev=True, lp=2500, at=.05),      # aspiration
    load('hum_1', -8, 2.5, dur=.7, at=.4, rise=.3, tau=.5), *grains,
    load('impact_1', -9, 1.2, at=1.05, tau=.18, lp=900)), 1.7, -5, wet=-15, room=.8)
