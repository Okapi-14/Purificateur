"""Troisième passe : exécution, coup reçu, glissade (versions C et D), bâtis sur les mixages déjà validés.
Usage : tour3.py <dossier_sources> <dossier_sortie> ; les sons validés sont lus dans le dossier VAL."""
from remix import *
VAL = os.environ['VAL']
def K(n, g=0., p=1., at=0., tau=None, dur=None, skip=0., lp=None, hp=None):
    w = wave.open(f'{VAL}/{n}.wav'); x = np.frombuffer(w.readframes(-1), '<i2').reshape(-1, w.getnchannels()).mean(1) / 32768
    x = x[int(skip * SR):]
    if dur: x = x[:int(dur * p * SR)]
    fr = Fraction(p).limit_denominator(40); x = resample_poly(x, fr.denominator, fr.numerator)
    if lp: x = bq(x, 'lowpass', lp)
    if hp: x = bq(x, 'highpass', hp)
    x = x / np.abs(x).max(); t = np.arange(len(x)) / SR
    if tau: x = x * np.exp(-t / tau)
    n = min(len(x) // 3, int(.03 * SR)); x[-n:] *= np.linspace(1, 0, n)
    return at, x * db(g)
# exécution : C = l'épée traverse l'armure (coup, parade, frappe), D = très grave, coup unique et armure qui s'effondre
save('execute_C_1', space(S(K('swing_2', -5, .85), K('swordhit_2', 0, .8, at=.18), K('parry_1', -5, .7, at=.18, tau=.5), K('impact_1', -2, 1., at=.18, tau=.6), K('swordhit_4', -7, .65, at=.36)), 1., -17, seed=600), 4, -1, 2.2)
save('execute_D_1', space(S(K('knight_swing_2', -5, 1.2, skip=.2, dur=.45), K('impact_3', 0, .85, at=.18), K('knight_step_3', -2, .85, at=.18), K('break_1', -6, .75, at=.22, tau=1.)), 1.2, -16, seed=601), 5, -1, 2.8)
for i in range(3):
    q = J('t3', i, .05)
    save(f'hurt_C_{i+1}', space(S(K(f'swordhit_{i+1}', 0, .7 * q, tau=.12, lp=4500), K(f'land_A_{i+1}', 0, .8 * q), K(f'knight_step_{i+1}', -7, 1.1 * q, tau=.12)), .3, -22, lpf=2500, seed=602 + i), 5)
    save(f'hurt_D_{i+1}', space(S(K(f'block_B_{i+1}', 0, .75 * q, tau=.22, lp=3500), K(f'knight_step_{i+2}', -3, .95 * q, tau=.16, lp=2500)), .35, -21, lpf=2000, seed=612 + i), 5)
save('slide_C_1', space(S(K('jump_B_1', -2, .9), swell(K('knight_swing_1', 0, .9, skip=.15, dur=.8), .06, .3), swell(L(SCR[1], -10, .5, skip=.45, dur=.8, hit=False, lp=4500), .05, .3)), .4, -20, seed=620), 3, -5, .95)
save('slide_D_1', space(S(K('land_A_2', -3, 1.), swell(L('Fake_Thunder_1', -4, 1.6, skip=6.8, dur=.8, hit=False, hp=90, lp=900), .06, .3), *[L(RCK[k % 5], -7 - 2 * k, .6, at=.05 + .13 * k, lp=3500, tau=.12) for k in range(5)], K('dash_A_2', -8, .8)), .4, -20, seed=621), 3, -5, .9)
