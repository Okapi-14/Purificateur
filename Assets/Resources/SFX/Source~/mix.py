"""Mixage des bruitages métalliques de Purificateur à partir d'enregistrements CC0.
Usage : mix.py <dossier_sources> <dossier_sortie>"""
import sys, os, glob, wave, subprocess, zlib, numpy as np
from fractions import Fraction
from scipy.signal import butter, sosfilt, fftconvolve, resample_poly
SR = 48000
SRC, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
USED = {}
_c = {}

def load(name):
    """name : fragment unique du nom de fichier."""
    if name in _c: return _c[name]
    m = [f for f in sorted(os.listdir(SRC)) if name in f]
    assert len(m) == 1, (name, m)
    USED[m[0]] = 1
    b = subprocess.run(['ffmpeg', '-v', 'error', '-i', os.path.join(SRC, m[0]), '-f', 'f32le', '-ac', '1', '-ar', str(SR), '-'], capture_output=True, check=True).stdout
    x = np.frombuffer(b, np.float32).astype(float)
    _c[name] = x
    return x

def bq(x, kind, f, o=2): return sosfilt(butter(o, f, kind, fs=SR, output='sos'), x)
def db(v): return 10 ** (v / 20)

def L(name, g=0., p=1., at=0., hp=None, lp=None, tau=None, dur=None, skip=0., hit=True, att=0.0005, rev=False):
    """Une couche : g dB (crête normalisée), p hauteur, at décalage s, tau décroissance forcée, skip départ dans le fichier,
    hit : cale l'attaque sur t=0, att : fondu d'entrée."""
    x = load(name)[int(skip * SR):]
    if dur: x = x[:int(dur * p * SR)]
    if hit:
        a = np.abs(x); k = np.argmax(a > a.max() * 0.25)
        x = x[max(0, k - int(0.0015 * SR)):]
    if p != 1:
        fr = Fraction(p).limit_denominator(40); x = resample_poly(x, fr.denominator, fr.numerator)
    if hp: x = bq(x, 'highpass', hp)
    if lp: x = bq(x, 'lowpass', lp)
    x = x / (np.abs(x).max() + 1e-9)
    if rev: x = x[::-1]
    t = np.arange(len(x)) / SR
    if tau: x = x * np.exp(-t / tau)
    n = max(1, int(att * SR)); x[:n] *= np.linspace(0, 1, n)
    n = min(len(x) // 3, int(0.03 * SR)); x[-n:] *= np.linspace(1, 0, n)
    return at, x * db(g)

def swell(l, up, down):
    """Enveloppe montée/descente (souffles, mécanismes)."""
    at, x = l; t = np.arange(len(x)) / SR
    return at, x * np.minimum(1, t / up) ** 1.5 * np.exp(-np.maximum(0, t - up) / down)

def S(*ls):
    n = max(int(a * SR) + len(x) for a, x in ls); y = np.zeros(n)
    for a, x in ls: o = int(a * SR); y[o:o + len(x)] += x
    return y

def space(y, tail=0.7, wet=-15, slap=True, lpf=4200, seed=1):
    """Cour de cimetière : deux échos de murs + queue courte et sombre, stéréo."""
    r = np.random.default_rng(seed); n = int(tail * SR); t = np.arange(n) / SR; ch = []
    for c in range(2):
        ir = bq(r.standard_normal(n), 'lowpass', lpf) * np.exp(-6.9 * t / tail) * np.minimum(1, t / .02)
        ir /= np.sqrt((ir ** 2).sum()); ir *= db(wet)
        if slap:
            for d, g in ((.031 + .006 * c, -19), (.074 - .009 * c, -23)): ir[int(d * SR)] += db(g)
        w = fftconvolve(y, ir); w[:len(y)] += y; ch.append(w)
    return np.stack(ch, 1)

def save(name, y, sat=3., peak=-1., maxlen=None):
    if y.ndim == 1: y = np.stack([y, y], 1)
    y = np.stack([bq(y[:, c], 'highpass', 28) for c in (0, 1)], 1)
    y /= np.abs(y).max() + 1e-9
    y = np.tanh(y * db(sat)) / np.tanh(db(sat))
    y *= db(peak) / np.abs(y).max()
    if maxlen: y = y[:int(maxlen * SR)]
    k = np.nonzero(np.abs(y).max(1) > db(-58))[0][-1]; y = y[:k + 1]
    f = min(len(y) // 4, int(.06 * SR)); y[-f:] *= np.linspace(1, 0, f)[:, None] ** 2
    with wave.open(f'{OUT}/{name}.wav', 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((y * 32767).astype('<i2').tobytes())

def V(a, i): return a[i % len(a)]
def J(name, i, a): return 1 + a * np.random.default_rng(zlib.crc32(f'{name}{i}'.encode())).uniform(-1, 1)

ANV = ['VCSL_Anvil_Hit1_v3', 'VCSL_Anvil_Hit2_v3', 'VCSL_Anvil_Hit3_v3']
BRK = ['VCSL_BrakeDrum1_Hammer_v3', 'VCSL_BrakeDrum2_Hammer3_v3', 'VCSL_BrakeDrum1_Hammer_v2', 'VCSL_BrakeDrum2_Hammer1_v2']
HVY = ['wood_metal_SFX_metal_slam_01', '100_CC0_SFX_metal_09', '100_CC0_SFX_metal_07', '100_CC0_SFX_metal_12', '100_CC0_SFX_metal_08']
THK = ['Metal_Thunk_2', 'Metal_Thunk_3', 'Bang_on_Shelf_2', 'Metal_Thunk_1', 'Bang_on_Shelf_4']
AIR = ['sfx100v2_air_02', 'sfx100v2_air_01', 'sfx100v2_air_03']
GEAR = ['Ratchet_Harsh_1', 'Pipe_Wrench_5', 'Ratchet_Harsh_2', 'Pipe_Wrench_6']
RAT = ['Ratchet_Muted_1', 'Ratchet_Muted_2', 'Ratchet_Harsh_1', 'Ratchet_Muted_5']
RCK = ['rock_falling_02', 'rock_breaking_03', 'rock_falling_05', 'rock_falling_09', 'rock_breaking_01']
SWD = ['karoryfer_percussion_sword', 'karoryfer_percussion_big_metal_rods', 'karoryfer_percussion_pitchfork_socket', 'karoryfer_percussion_shoemakers_last']
TAP = ['Big_Knife_Tap_1', 'Big_Knife_Tap_2', 'Big_Knife_Tap_3']
SCR = ['Big_Knife_Scrape_4', 'Big_Knife_Scrape_5', 'Big_Knife_Scrape_8', 'Big_Knife_Scrape_9']

def knight_step(i):
    """Pied de 14 m en armure : masse d'acier, plaques qui claquent, pavés broyés, puis purge de vapeur."""
    q = J('st', i, .06)
    y = S(L(V(THK, i), -3, .62 * q, lp=700, tau=.16),
          L(V(HVY, i), 0, .62 * q, tau=.35, hp=70),
          L(V(BRK, i), -3, .42 * q, tau=.28, at=.004),
          L(V(ANV, i), -11, .40 * q, tau=.18, at=.006, lp=6000),
          L(V(RCK, i), -9, .8, at=.02, lp=7000),
          L('karoryfer_percussion_chain_drop', -18, .55 * q, at=.07, lp=8000),
          L(V(HVY, i + 2), -7, .9 * q, at=.10 + .015 * (i % 3), tau=.12, hp=120),
          L(V(BRK, i + 1), -14, .55 * q, at=.10 + .015 * (i % 3), tau=.12),
          swell(L(V(AIR, i), -15, .6 * q, at=.17, hp=600, lp=4500, dur=.5, hit=False), .04, .14))
    save(f'knight_step_{i+1}', space(y, .8, -15, seed=i), 6)

def knight_lift(i):
    """Le pied se décolle : le verrou lâche, les engrenages tournent, la vapeur se charge."""
    q = J('li', i, .06)
    y = S(L(V(HVY, i + 1), -4, .8 * q, tau=.08, hp=80), L(V(BRK, i), -9, .5 * q, tau=.08),
          swell(L(V(GEAR, i), 0, .42 * q, at=.03, skip=.5, dur=.42, hit=False, lp=6000), .06, .22),
          L(V(RAT, i), -5, .5 * q, at=.05, lp=6500, dur=.32),
          swell(L('Metal_Hinge_2', -12, .45 * q, at=.05, skip=.2 + .3 * i, dur=.35, hit=False, lp=5000), .08, .15),
          swell(L(V(AIR, i), -13, .5 * q, at=.04, dur=.4, hit=False, hp=400, lp=6000), .18, .06))
    save(f'knight_lift_{i+1}', space(y, .5, -18, seed=i + 20), 3)

def step(i):
    """Pas du Colosse : pierre et fer."""
    q = J('co', i, .06)
    y = S(L(V(THK, i + 1), -2, .7 * q, lp=700, tau=.16), L(V(HVY, i + 2), 0, .7 * q, tau=.3, hp=70), L(V(RCK, i + 1), -5, .7, at=.01, lp=6000),
          L(V(BRK, i + 1), -8, .5 * q, tau=.2, at=.005), swell(L(V(AIR, i), -18, .6, at=.14, hp=500, dur=.5, hit=False), .04, .14))
    save(f'step_{i+1}', space(y, .8, -15, seed=i + 40), 5)

def impact(i):
    """Grosse frappe au sol : tôle lourde, éclats de pierre, grondement."""
    q = J('im', i, .05)
    y = S(L(V(THK, i), 0, .75 * q), L(V(HVY, i + 3), 0, .75 * q, tau=.5), L('BDrumNew_hit_v7_rr%d' % (1 + i % 2), -5, .6 * q, tau=.5), L('Fake_Thunder_1', -11, 1., skip=6.8, dur=2., hit=False, tau=.6),
          L(V(BRK, i + 1), -7, .6 * q, tau=.35), L(V(RCK, i + 3), -8, .9, at=.02), L(V(RCK, i), -13, 1., at=.22),
          L('VCSL_hit_full2', -15, .7 * q, tau=.7, dur=2.))
    save(f'impact_{i+1}', space(y, 1.4, -13, seed=i + 60), 5, maxlen=2.4)

def swing(i):
    """Épée du joueur : air fendu + fil d'acier."""
    q = J('sw', i, .06)
    a = ['Twirl_Smol_1', 'Twirl_Smol_2', 'Twirl_Smol_4', 'Twirl_Smol_5'][i]; sk = [.24, .17, .23, .31][i]
    y = S(swell(L(a, 0, 1.25 * q, skip=sk, dur=.34, hit=False, hp=250), .10, .07),
          swell(L('100_cc0_sfx_2_sfx100v2_air_01', -7, 1.2 * q, skip=.2 + .3 * i, dur=.3, hit=False, hp=1500, lp=9000), .11, .05),
          swell(L(V(SCR, i), -17, .9 * q, skip=.45, dur=.4, hit=False, hp=2000), .07, .12))
    save(f'swing_{i+1}', space(y, .35, -22, False, seed=i + 80), 2, -3)

def knight_swing(i):
    """Lame de 8 m : masse d'air grave, acier qui chante."""
    q = J('ks', i, .05)
    a = ['Twirl_1', 'Twirl_2', 'Twirl_3'][i]; sk = [.75, .4, .75][i]
    y = S(swell(L(a, 0, .55 * q, skip=sk, dur=.9, hit=False), .30, .16),
          swell(L('100_cc0_sfx_2_sfx100v2_air_01', -10, .5 * q, skip=.1 + .4 * i, dur=.8, hit=False, hp=500, lp=3500), .32, .12),
          swell(L(V(SCR, i), -15, .42 * q, skip=.45, dur=.9, hit=False), .24, .28),
          L(V(BRK, i + 2), -24, .5, at=.02, tau=.3))
    save(f'knight_swing_{i+1}', space(y, .8, -17, seed=i + 90), 3)

def swordhit(i):
    """Lame du joueur sur l'armure : claquement d'acier, plaque qui encaisse."""
    q = J('sh', i, .06)
    y = S(L(V(SWD, i), 0, .82 * q, tau=.22), L(V(BRK, i), -5, .85 * q, tau=.12), L(V(TAP, i), -9, .8 * q, tau=.25),
          L(V(HVY, i + 1), -5, 1.1 * q, tau=.10), L(V(THK, i), -8, 1.2, tau=.06),
          L(V(SCR, i), -16, .8 * q, at=.015, skip=.5, dur=.25, hit=False))
    save(f'swordhit_{i+1}', space(y, .5, -18, seed=i + 100), 4)

def block(i):
    """Garde simple : deux aciers lourds, son étouffé par le bras."""
    q = J('bl', i, .06)
    y = S(L(V(BRK, i), 0, .7 * q, tau=.10), L(V(SWD, i + 1), -4, .62 * q, tau=.10), L(V(HVY, i), -2, 1. * q, tau=.12),
          L(V(THK, i + 1), -5, 1., tau=.08), L('bfh1_metal_hit_05', -9, .7 * q, tau=.1))
    save(f'block_{i+1}', space(y, .45, -19, lpf=3000, seed=i + 120), 5)

def parry(i):
    """Parade parfaite : lame contre lame, puis l'acier chante environ une seconde."""
    q = J('pa', i, .035)
    y = S(L(V(SWD, 0 if i % 2 else 1), 0, .78 * q, tau=.35), L(V(ANV, i), 0, .72 * q, tau=.6), L(V(TAP, i), -2, .80 * q, tau=.9, dur=1.1),
          L('karoryfer_percussion_shoemakers_last', -5, .85 * q, tau=.3), L(V(BRK, i), -7, .9 * q, tau=.25),
          L(V(THK, i), -6, 1.1, tau=.07), swell(L(V(SCR, i), -11, .9 * q, at=.01, skip=.5, dur=.5, hit=False), .02, .15))
    save(f'parry_{i+1}', space(y, 1.1, -15, lpf=6500, seed=i + 140), 4)

def brk(i):
    """Posture brisée : l'armure cède, plaques et boulons tombent."""
    y = S(L('karoryfer_percussion_sword', 0, .6), L(ANV[0], -3, .45, tau=.7), L(BRK[0], -2, .45, tau=.6), L(HVY[0], 0, .6, tau=.5), L(THK[0], 0, .6),
          L('VCSL_hit_full2', -9, .8, tau=1.1, dur=2.5), L('VCSL_cymbal_crash2_fff2', -14, .5, tau=.5, dur=1.5),
          L('wood_metal_SFX_metal_falling_01', -9, .6, at=.18), L('bfh1_metal_falling_01', -8, .7, at=.42),
          L('karoryfer_percussion_chain_drop', -14, .6, at=.55), L('Shaking_Box_of_Screws_2', -20, .7, at=.3))
    save(f'break_{i+1}', space(y, 1.8, -13, seed=160), 4, maxlen=3.2)

def glint(i):
    """Alerte avant coup : fil de lame qui tinte, net et reconnaissable."""
    y = S(L(TAP[2], 0, 1.0, hp=1500, tau=.5), L(ANV[0], -7, 1., tau=.3, hp=3000), swell(L(SCR[1], -9, 1.1, skip=.45, dur=.4, hit=False, hp=2500), .04, .12))
    save('glint_1', space(y, 1., -15, lpf=8000, seed=170), 1, -2)

def warn(i):
    """Le mécanisme se remonte avant une attaque : cliquets qui accélèrent, vérin en charge."""
    r = np.random.default_rng(180 + i); t, k, ls = 0., 0, []
    while t < .62:
        ls.append(L('Ratchet_Muted_1', -6 + 5 * t / .62, (.42 + .16 * t / .62) * (1 + r.uniform(-.03, .03)), at=t, tau=.06, lp=6000)); t += .115 * (1 - t) ** .9; k += 1
    y = S(*ls, swell(L(GEAR[i], -2, .4, hit=False, skip=.4, dur=.75, lp=6000), .55, .10), swell(L(AIR[i], -10, .5, hit=False, dur=.8, hp=400, lp=6000), .55, .05), L(HVY[i + 1], -3, .6, at=.66, tau=.15), L(BRK[i], -9, .45, at=.66, tau=.2))
    save(f'warn_{i+1}', space(y, .7, -16, seed=180 + i), 3, maxlen=1.3)

def warn_peril(i):
    """Attaque imparable : métal frotté qui hurle + gong étouffé."""
    y = S(swell(L('VCSL_BrakeDrum1_Bowed', -11, .80, skip=2.6, dur=1., hit=False), .10, .35), swell(L('VCSL_BrakeDrum2_Bowed', -12, .85, skip=1.6, dur=1., hit=False), .12, .35),
          L('VCSL_gong_fff', -5, .6, tau=.55, dur=1.4), L(HVY[0], -2, .6, tau=.25), swell(L('Pull_Saw_Oct_2021_Scrape_02', 0, .55, skip=.5, dur=.9, hit=False), .06, .35), L(BRK[1], -4, .6, tau=.3))
    save('warn_peril_1', space(y, 1., -14, seed=190), 5, maxlen=1.6)

def roar(i):
    """Le boss : souffle de bête dans une carcasse de fer."""
    b = [('creature_SFX_monster_07', .55), ('RPG_SFX_creature_roar_03', .5)][i]
    y0 = S(L(b[0], 0, b[1], hit=False), L('beast_or_animal_Growl_1', -4, .8, skip=.6, dur=1.9, hit=False, att=.15), L('creature_sfx_2_roar_05', -7, .5, at=.15, hit=False))
    y0 = np.tanh(7 * y0 / np.abs(y0).max())
    ir = load(BRK[0])[:int(.35 * SR)]; ir = resample_poly(ir, 5, 2); ir = ir / np.sqrt((ir ** 2).sum())   # la carcasse résonne : convolution par un tambour d'acier grave
    m = fftconvolve(y0, ir); m /= np.abs(m).max()
    n = len(m); z = np.zeros(n); z[:len(y0)] += y0 * .55 + bq(y0, 'highpass', 500) * 1.3; z += m * .8; z /= np.abs(z).max()
    y = S((0, z), swell(L('Pull_Saw_Oct_2021_Scrape_01', -8, .4, skip=.6, dur=1.6, hit=False), .4, .6), L(HVY[3], -7, .5, tau=.3), swell(L(AIR[1], -13, .5, at=1.1, dur=1.2, hp=400, hit=False), .15, .4))
    save(f'roar_{i+1}', space(y, 1.6, -12, seed=200 + i), 4, maxlen=3.4)

def execute(i):
    """Exécution : lame tirée, plaque percée, acier qui résonne."""
    y = S(swell(L('Big_Knife_Unsheath_1', -5, .8, skip=1.05, dur=.4, hit=False), .16, .06), L('karoryfer_percussion_sword', 0, .62, at=.18, tau=.6), L(ANV[1], -5, .5, at=.18, tau=.7),
          L(HVY[0], 0, .7, at=.18), L(THK[0], 0, .7, at=.18), L('bfh1_metal_hit_02', -4, .6, at=.2), L('wood_metal_SFX_metal_sheet_03', -8, .6, at=.26), L('VCSL_hit_full2', -9, .7, at=.18, tau=.9, dur=2.))
    save('execute_1', space(y, 1.5, -14, seed=210), 4, maxlen=2.6)

def shatter(i):
    """Cœur mécanique broyé : verre, ressorts, rouages."""
    y = S(L('glass_breaking_%02d' % (3 if i == 0 else 4), 0, .8), L('glass_breaking_01', -5, .6, at=.05), L('Spring_Loaded_Blade_%d' % (1 + i), -5, .6), L('bfh1_metal_falling_02', -6, .8, at=.08),
          L('Shaking_Box_of_Screws_2', -12, .8, at=.15), L(BRK[1], -5, .8, tau=.2))
    save(f'shatter_{i+1}', space(y, .9, -16, lpf=7000, seed=220 + i), 3)

def hurt(i):
    """Le joueur encaisse : choc sourd sur plastron."""
    q = J('hu', i, .06)
    y = S(L(V(THK, i), 0, 1.), L(V(HVY, i), -3, .9 * q, tau=.14), L(V(BRK, i), -11, .6 * q, tau=.1), L('Beefy_Thud_2', -4, 1., lp=1500), L('RPG_SFX_metal_02', -17, .9, at=.05))
    save(f'hurt_{i+1}', space(y, .4, -20, lpf=2500, seed=230 + i), 5)

def moves():
    G = [('CC0_RPG_SFX_metal_01', .22), ('CC0_RPG_SFX_metal_02', .19), ('CC0_RPG_SFX_metal_03', .18)]
    for i in range(3):
        q = J('mv', i, .06)
        save(f'jump_{i+1}', S(L(['Audio_cloth1', 'Audio_cloth2', 'Audio_cloth4'][i], 0, 1.1 * q, hit=False), L(G[i][0], -9, .85 * q, at=.02, lp=8000)), 1, -8, .5)
        save(f'land_{i+1}', space(S(L('footstep_concrete_00%d' % i, 0, .7 * q), L('Beefy_Thud_2', -3, 1.1 * q, lp=900), L('Audio_cloth3', -9, 1.), L(G[i][0], -10, .8 * q, at=.02, lp=8000)), .3, -22, seed=i), 3, -5)
        save(f'dash_{i+1}', S(swell(L(['Twirl_Smol_3', 'Twirl_Smol_6', 'Twirl_4'][i], 0, 1. * q, skip=.1, dur=.4, hit=False), .1, .1), L(['Audio_cloth1', 'Audio_cloth2', 'Audio_cloth4'][i], -4, 1., hit=False), L(G[i][0], -13, .9 * q, at=.03, lp=8000)), 2, -5)
        save(f'dodge_{i+1}', S(swell(L(['Twirl_Smol_1', 'Twirl_Smol_2', 'Twirl_Smol_5'][i], 0, .9 * q, skip=[.2, .15, .3][i], dur=.35, hit=False), .06, .1), L(['Audio_cloth4', 'Audio_cloth2', 'Audio_cloth1'][i], -6, 1.2, hit=False)), 2, -6)
    save('slide_1', S(swell(L('Audio_clothBelt2', -4, .7, hit=False), .05, .4), swell(L('Pull_Saw_Oct_2021_Scrape_01', 0, .7, skip=.9, dur=.75, hit=False, lp=5000), .06, .3), L('CC0_RPG_SFX_stones_03', -8, .8, hit=False), L(HVY[2], -9, 1.2, tau=.08)), 2, -5, .95)

def heart():
    """Cœur-horloge : boucle de 2 s sans couture, échappement d'horloge et piston sourd."""
    n = 2 * SR; y = np.zeros(n)
    def put(l):
        o = int(l[0] * SR); np.add.at(y, (o + np.arange(len(l[1]))) % n, l[1])
    for b in (0., 1.):
        put(L('Metal_Thunk_3', 0, .8, at=b, tau=.10, lp=700)); put(L('Metal_Thunk_2', -4, .95, at=b + .22, tau=.08, lp=700))
        put(L(BRK[0], -15, .38, at=b, tau=.12)); put(L(BRK[1], -18, .42, at=b + .22, tau=.12))
    for k in range(8): put(L('Spring_Loaded_Blade_%d' % (1 + k % 2 * 4), -11 - 3 * (k % 2), .75 if k % 2 else .68, at=k * .25 + .06, tau=.02, hp=600, lp=6000))
    d = load('30_cc0_sfx_loops_machine_11'); d = resample_poly(d, 5, 4)[:n + SR // 2]; w = d[:n].copy(); f = SR // 2; k = np.linspace(0, 1, f); w[:f] = d[:f] * np.sqrt(k) + d[n:n + f] * np.sqrt(1 - k)
    y += w / np.abs(w).max() * db(-13); y = np.tanh(1.3 * y / np.abs(y).max()); y *= .8 / np.abs(y).max()
    with wave.open(f'{OUT}/hum_1.wav', 'wb') as W:
        W.setnchannels(1); W.setsampwidth(2); W.setframerate(SR); W.writeframes((y * 32767).astype('<i2').tobytes())

if __name__ == '__main__':
    jobs = [(knight_step, 5), (knight_lift, 4), (step, 4), (impact, 3), (swing, 4), (knight_swing, 3), (swordhit, 4), (block, 4), (parry, 4), (brk, 1), (glint, 1), (warn, 2), (warn_peril, 1), (roar, 2), (execute, 1), (shatter, 2), (hurt, 3)]
    for f, n in jobs:
        for i in range(n): f(i)
    moves(); heart()
    open(os.path.join(OUT, '_sources.txt'), 'w').write('\n'.join(sorted(USED)))
    print(len(glob.glob(OUT + '/*.wav')), 'sons,', len(USED), 'sources')
