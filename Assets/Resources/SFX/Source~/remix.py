"""Deuxième passe : les 12 sons refusés, refaits avec la matière des sons validés (acier lourd, tambours de frein, gong, pierre).
Usage : remix.py <dossier_sources> <dossier_sortie>. Deux versions par son : suffixes _A et _B."""
from mix import *
BOW1 = 'VCSL_BrakeDrum1_Bowed'; BOW2 = 'VCSL_BrakeDrum2_Bowed'
SAW = ['Pull_Saw_Oct_2021_Scrape_01', 'Pull_Saw_Oct_2021_Scrape_02']; SK = [.7, .5]
PLA = ['100_CC0_SFX_metal_01', '100_CC0_SFX_metal_03', '100_CC0_SFX_metal_06', '100_CC0_SFX_metal_10']   # plaques d'armure
def whoosh(g, p, up, down, i, k=0, dur=.4):
    a = ['Twirl_Smol_1', 'Twirl_Smol_2', 'Twirl_Smol_4', 'Twirl_Smol_5'][(i + k) % 4]; sk = [.24, .17, .23, .31][(i + k) % 4]   # même air que le coup d'épée validé
    return swell(L(a, g, p, skip=sk, dur=dur, hit=False, hp=180), up, down)
def out(n, v, i, y, *a): save(f'{n}_{v}_{i+1}', y, *a)
def scr(i, g, p, up, down, at=0., dur=.9, **k): return swell(L(SAW[i % 2], g, p, at=at, skip=SK[i % 2] + .12 * (i // 2), dur=dur, hit=False, **k), up, down)
def bow(i, g, p, up, down, at=0., dur=.9, **k): return swell(L([BOW1, BOW2][i % 2], g, p, at=at, skip=[2.6, 1.4][i % 2], dur=dur, hit=False, **k), up, down)
def air(g, p, up, down, i=0, at=0., dur=.4, **k): return swell(L('sfx100v2_air_01', g, p, at=at, skip=.2 + .3 * i, dur=dur, hit=False, **k), up, down)

def lift(i):
    q = J('rl', i, .06)
    out('knight_lift', 'A', i, space(S(L(V(HVY, i), -1, .6 * q, tau=.16, hp=60), L(V(BRK, i), -8, .42 * q, tau=.14), scr(i, -2, .34 * q, .14, .16, at=.03, dur=.5, lp=3500), L(V(HVY, i + 2), -7, .5 * q, at=.27, tau=.10)), .7, -15, seed=i + 300), 5)
    out('knight_lift', 'B', i, space(S(L(V(HVY, i + 1), 0, .62 * q, tau=.12, hp=60), L(V(HVY, i + 3), -3, .7 * q, at=.11, tau=.10), bow(i, -20, .27 * q, .12, .12, at=.04, dur=.4), scr(i + 1, -6, .30 * q, .12, .12, at=.03, dur=.4, lp=3500), L('karoryfer_percussion_chain_drop', -15, .4 * q, at=.1, lp=5000), L(V(BRK, i + 1), -10, .36 * q, tau=.2, at=.11)), .8, -14, seed=i + 310), 5)
def warn2(i):
    q = J('rw', i, .04)
    end = lambda a: [L(V(HVY, i), 0, .55, at=a, tau=.3), L(V(THK, i), -4, .6, at=a, lp=700), L(V(BRK, i), -5, .42, at=a, tau=.3), L(V(ANV, i + 1), -14, .4, at=a, tau=.2)]
    out('warn', 'A', i, space(S(scr(i, 0, .38 * q, .56, .05, dur=.68, lp=5000), scr(i + 1, -6, .27 * q, .5, .08, dur=.68, lp=3000), *end(.66)), .9, -14, seed=i + 320), 5, -1, 1.5)
    out('warn', 'B', i, space(S(bow(i, -14, .30 * q, .56, .06, dur=.68), bow(i + 1, -13, .62 * q, .58, .05, dur=.68), L('VCSL_hit_full2', -9, .7, dur=.66, rev=True, hit=True), scr(i, -2, .3, .55, .05, dur=.68), *end(.66)), .9, -14, seed=i + 330), 5, -1, 1.5)
def shatter2(i):
    out('shatter', 'A', i, space(S(L(V(HVY, i), 0, .7, tau=.3), L(V(BRK, i), -3, .5, tau=.35), L('metal_sheet_0%d' % (3 + 3 * i), -3, .5, at=.03), L(V(RCK, 1 + i), -5, .8, at=.02), L('karoryfer_percussion_sword', -6, .55, at=.06, tau=.25), L('bfh1_metal_falling_01', -7, .6, at=.18), L('karoryfer_percussion_chain_drop', -14, .5, at=.4, lp=7000)), 1.1, -14, seed=i + 340), 5)
    out('shatter', 'B', i, space(S(scr(i, -5, .33, .2, .06, dur=.3, lp=4000), L(V(HVY, i + 3), 0, .55, at=.24, tau=.45), L(V(THK, i), -3, .55, at=.24), L(V(BRK, i + 1), -4, .4, at=.24, tau=.5), bow(i, -16, .55, .03, .3, at=.24, dur=1.), L('VCSL_hit_full2', -9, .8, at=.24, tau=.6, dur=1.6), L('bfh1_metal_falling_01', -10, .5, at=.5)), 1.3, -13, seed=i + 350), 5, -1, 2.4)
def block2(i):
    q = J('rb', i, .05)
    out('block', 'A', i, space(S(L(V(SWD, i), 0, .6 * q, tau=.2), L(V(ANV, i), -4, .5 * q, tau=.22), L(V(BRK, i), -2, .6 * q, tau=.2), L(V(HVY, i + 1), -3, .75 * q, tau=.18), scr(i, -13, .7, .02, .1, dur=.3, at=.01)), .6, -16, seed=i + 360), 5)
    out('block', 'B', i, space(S(L(V(HVY, i), 0, .7 * q, tau=.28), L(V(THK, i), -5, .75 * q, tau=.12), L(V(SWD, i + 1), -5, .5 * q, tau=.16), L(V(BRK, i + 1), -5, .42 * q, tau=.35), L('VCSL_hit_full2', -13, .9, tau=.3, dur=.8)), .8, -15, lpf=3500, seed=i + 370), 5)
def glint2(i):
    out('glint', 'A', 0, space(S(swell(L('Big_Knife_Scrape_5', 0, .8, skip=.42, dur=.45, hit=False, hp=1200), .05, .10), L(ANV[0], -8, .62, at=.05, tau=.45), L('karoryfer_percussion_sword', -9, .8, at=.05, tau=.3, hp=1500)), 1.1, -14, lpf=7000, seed=380), 3, -2)
    out('glint', 'B', 0, space(S(bow(0, -13, 1.6, .10, .18, dur=.6), scr(1, -3, 1., .10, .10, dur=.4, hp=900), L(ANV[1], 0, .7, at=.09, tau=.5), L(BRK[1], -6, 1.1, at=.09, tau=.3, hp=1000), swell(L('Big_Knife_Scrape_8', -8, .7, skip=.5, dur=.4, hit=False, hp=1500), .09, .1)), 1.1, -14, lpf=7000, seed=381), 3, -2)
def execute2(i):
    hit = lambda a: [L('karoryfer_percussion_sword', 0, .55, at=a, tau=.4), L(HVY[0], 0, .6, at=a, tau=.5), L(THK[0], -1, .6, at=a), L(BRK[0], -3, .42, at=a, tau=.6)]
    out('execute', 'A', 0, space(S(scr(1, -5, .6, .15, .04, dur=.2, hp=300), *hit(.18), L(ANV[1], -5, .42, at=.18, tau=.6), L(V(RCK, 4), -11, .7, at=.2), scr(0, -11, .4, .05, .35, at=.22, dur=.9)), 1.6, -13, seed=390), 5, -1, 2.6)
    out('execute', 'B', 0, space(S(swell(L('Twirl_2', -5, .7, skip=.55, dur=.2, hit=False), .15, .04), *hit(.18), L('VCSL_hit_full2', -5, .62, at=.18, tau=1.1, dur=2.4), bow(0, -15, .5, .05, .4, at=.2, dur=1.3), L(HVY[3], -4, .5, at=.32, tau=.3)), 1.8, -12, seed=391), 5, -1, 3.)
def hurt2(i):
    q = J('rh', i, .05)
    out('hurt', 'A', i, space(S(L(V(SWD, i), -2, .55 * q, tau=.14, lp=5000), L(V(HVY, i), 0, .8 * q, tau=.2), L(V(THK, i), -4, .8, tau=.12), L(V(BRK, i), -7, .5 * q, tau=.18)), .5, -17, lpf=3000, seed=i + 400), 5)
    out('hurt', 'B', i, space(S(L(V(HVY, i + 2), 0, .6 * q, tau=.35), L(V(THK, i + 1), -2, .6, tau=.18), L('VCSL_hit_full2', -8, .6, tau=.35, dur=1.), L(V(PLA, i), -6, .8, at=.05), L('karoryfer_percussion_chain_drop', -20, .6, at=.09, lp=6000)), .7, -16, lpf=2500, seed=i + 410), 5)
def moves2(i):
    q = J('rm', i, .06); chain = lambda g, a: L('karoryfer_percussion_chain_drop', g, .62 * q, at=a, lp=6000)
    plate = lambda g, p, a=0.: L(V(PLA, i), g, p * q, at=a, tau=.14)
    stone = lambda g, a=0., k=0: L(V(RCK, i + k), g, .75 * q, at=a, lp=5500, tau=.2)
    out('jump', 'A', i, space(S(plate(0, 1.), stone(-6), chain(-14, .04), L(V(BRK, i), -14, .8 * q, tau=.08)), .35, -20, seed=i + 420), 3, -7)
    out('jump', 'B', i, space(S(stone(0), L(V(THK, i), -5, .95, tau=.06), plate(-8, .8, .02), air(-10, .8, .08, .1, i, hp=300, lp=5000)), .35, -20, seed=i + 430), 3, -7)
    out('land', 'A', i, space(S(L(V(HVY, i), 0, .95 * q, tau=.14), plate(-3, .9, .02), stone(-5, .01), L(V(THK, i), -4, .9, tau=.08), chain(-15, .06)), .45, -18, seed=i + 440), 4, -4)
    out('land', 'B', i, space(S(L(V(THK, i), 0, .8, tau=.1), stone(-1), stone(-7, .07, 1), plate(-8, .75, .03), L(V(BRK, i), -16, .6 * q, tau=.12)), .45, -18, seed=i + 450), 4, -4)
    out('dash', 'A', i, space(S(whoosh(0, .95 * q, .09, .09, i), air(-13, .75 * q, .08, .08, i, hp=800, lp=5000), plate(-5, .95), stone(-9), chain(-15, .05)), .4, -20, False, seed=i + 460), 3, -4)
    out('dash', 'B', i, space(S(whoosh(0, .7 * q, .11, .12, i, 1, .5), scr(i, -9, .8, .07, .1, dur=.35, hp=800), L(V(HVY, i), -7, .9 * q, tau=.08)), .5, -18, False, seed=i + 470), 3, -4)
    out('dodge', 'A', i, space(S(whoosh(0, 1.3 * q, .06, .07, i, 1, .3), air(-14, 1., .05, .06, i, dur=.3, hp=800, lp=6000), plate(-7, 1.05), chain(-14, .03)), .3, -22, False, seed=i + 480), 3, -5)
    out('dodge', 'B', i, space(S(whoosh(0, 1. * q, .07, .09, i, 2, .35), swell(L(V(SCR, i), -9, .8 * q, skip=.45, dur=.3, hit=False, hp=1500), .05, .08), stone(-12)), .35, -20, False, seed=i + 490), 3, -5)
def slide2():
    out('slide', 'A', 0, space(S(scr(0, 0, .5, .05, .45, dur=.95, lp=5500), scr(1, -5, .7, .06, .35, dur=.8), L(RCK[0], -8, .8, at=.05), L(RCK[2], -10, .7, at=.35), L(PLA[0], -6, .9, tau=.12)), .5, -18, seed=500), 4, -4, 1.1)
    out('slide', 'B', 0, space(S(L('rock_breaking_01', -1, .7, at=.0), L(RCK[3], -4, .7, at=.3), scr(1, -5, .36, .06, .4, dur=.95, lp=3500), swell(L('VCSL_scrape1', -10, .7, skip=.3, dur=.9, hit=False), .06, .35), L(HVY[1], -6, .9, tau=.12)), .5, -18, seed=501), 4, -4, 1.1)
if __name__ == '__main__':
    for i in range(4): lift(i); block2(i)
    for i in range(3): hurt2(i); moves2(i)
    for i in range(2): warn2(i); shatter2(i)
    glint2(0); execute2(0); slide2()
    open(os.path.join(OUT, '_sources2.txt'), 'w').write('\n'.join(sorted(USED))); print(len(glob.glob(OUT + '/*.wav')))
