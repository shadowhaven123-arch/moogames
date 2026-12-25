"""Paints the road grime sheet: skid marks, tar seams, patches, oil, drain covers and litter, with see-through edges.
python Tools/Textures/grime_textures.py"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_textures import F, cells, noise, save, step

# ---------------------------------------------------------------- settings
# Left half: four strips, one eighth of the sheet wide and as long as it (two skids, a tar seam, a gutter of dirt).
# Right half: 2 x 4 squares. From the bottom: oil, oil trail | patch, patch | manhole, drain | litter, burnt ring.
N = 2048
# ----------------------------------------------------------------
rng = np.random.default_rng(77)
colour, alpha = np.zeros((N, N, 3), F), np.zeros((N, N), F)


def put(x, y, c, a):
    h, w = a.shape
    colour[y:y + h, x:x + w] = c if np.ndim(c) == 3 else np.broadcast_to(np.array(c, F), (h, w, 3))
    alpha[y:y + h, x:x + w] = np.clip(a, 0, 1)


def strips():
    w, h = N // 8, N
    v, u = np.mgrid[0:h, 0:w].astype(F)
    u, v = (u + .5) / w, (v + .5) / h
    for k in range(2):
        a = np.zeros((h, w), F)
        grain, slow = noise(rng, h, w, .3, 30, None, .15), noise(rng, h, w, 1.5, 1, None, 2)
        for side, power in ((.2, 1.0), (.8, .8 if k == 0 else .45)):
            wide = .085 + .02 * k
            d = np.abs(u - side) / wide
            rib = .75 + .25 * np.cos((u - side) / wide * np.pi * 3)
            a = np.maximum(a, step(1.05, .8, d) * rib * power)
        a *= step(0, .18, v) * step(1, .62, v) * (.35 + .9 * slow) * (.55 + .7 * grain)
        put(k * w, 0, (.028, .027, .026), a * .95)
    # Tar seam: a wandering shiny black line.
    walk = noise(rng, h, 8, 1.8, 1)[:, :1]
    d = np.abs(u - .5 - (walk - .5) * .75) * 8
    a = step(.42, .25, d + .25 * (noise(rng, h, w, 1, 8) - .5)) * step(0, .02, v) * step(1, .98, v)
    put(2 * w, 0, (.022, .022, .024), a * .93)
    # Dirt blown against the kerb: thick on the right side.
    n = noise(rng, h, w, 1.1, 4)
    a = step(.15, 1.0, u + (n - .5) * .9) * (.45 + .6 * noise(rng, h, w, .5, 30)) * step(0, .08, v) * step(1, .92, v)
    put(3 * w, 0, np.dstack([.17 + .08 * n, .145 + .07 * n, .115 + .055 * n]), a * .85)


def squares():
    n = N // 4
    v, u = np.mgrid[0:n, 0:n].astype(F)
    x, y = (u + .5) / n * 2 - 1, (v + .5) / n * 2 - 1
    r = np.hypot(x, y)
    def soft(p=1.5, low=1): return noise(rng, n, n, p, low)
    X = lambda c: N // 2 + c * n
    a = step(.8, .35, r + (soft() - .5) * 1.0) * (.55 + .6 * soft(1.2, 4))
    put(X(0), 0, (.03, .028, .026), a * .8)
    f1, _, val = cells(rng, n, n, 9, 9)
    a = step(.34, .16, f1 * (1.2 - .5 * val)) * step(.55, .1, np.abs(x) + .3 * (soft() - .5)) * step(1, .85, np.abs(y))
    put(X(1), 0, (.03, .028, .026), a * .8)
    for c in range(2):
        d = np.maximum(np.abs(x) - .86, np.abs(y) - .86) + (soft(1.4, 2) - .5) * .05
        inside, fine = step(.012, -.012, d), soft(.3, 40)
        shade = (.105 if c == 0 else .21) + .07 * (fine - .5) + .05 * (soft() - .5)
        edge = np.exp(-(d / .028) ** 2)
        shade = shade * (1 - edge) + .022 * edge
        put(X(c), n, np.dstack([shade, shade, shade * 1.02]), np.maximum(inside * .93, edge * .95))
    # Manhole and storm drain, both in a square of worn concrete.
    iron = .16 + .1 * (soft(.6, 8) - .5)
    studs = (np.cos(x * 42) * np.cos(y * 42) > .25) * .07
    lid = np.where(r < .70, iron + studs, .035)
    lid = np.where((r > .76) & (r < .86), .13, lid)
    put(X(0), 2 * n, np.dstack([lid * 1.06, lid, lid * .93]), step(.9, .87, r))
    bars = (np.abs(x) < .8) & (np.abs(y) < .45)
    slot = bars & (np.cos(x * 34) > -.1)
    g = np.where(slot, .012, np.where(bars, iron, .2 + .1 * (soft(.8, 6) - .5)))
    put(X(1), 2 * n, np.dstack([g * 1.05, g, g * .94]), step(.02, -.02, np.maximum(np.abs(x) - .92, np.abs(y) - .58)))
    # Litter: torn paper, flattened cups, leaves.
    c, a = np.full((n, n, 3), .2, F), np.zeros((n, n), F)
    tints = [(.52, .5, .45), (.45, .43, .38), (.33, .25, .16), (.24, .17, .09), (.4, .1, .07), (.15, .2, .26)]
    for k in range(46):
        px, py = rng.normal(0, .36, 2)
        turn, wide, tall = rng.uniform(0, 3.2), rng.uniform(.012, .05), rng.uniform(.01, .035)
        dx, dy = x - px, y - py
        p, q = dx * np.cos(turn) + dy * np.sin(turn), dy * np.cos(turn) - dx * np.sin(turn)
        m = np.maximum(np.abs(p) / wide, np.abs(q) / tall + .35 * np.sin(p * 90 + k)) < 1
        c[m] = np.array(tints[k % 6]) * rng.uniform(.5, 1)
        a[m] = .97
    put(X(0), 3 * n, c, a)
    d = np.abs(r - .62) / .075
    a = step(1.1, .7, d) * (.5 + .6 * soft(1, 3)) + step(1.1, .7, np.abs(np.hypot(x - .14, y + .1) - .56) / .06) * .5 * (soft(1, 2) > .45)
    put(X(1), 3 * n, (.028, .027, .026), a * .9)


strips()
squares()
if __name__ == "__main__":
    if len(sys.argv) > 1:
        import make_textures
        make_textures.OUT = sys.argv[1]
    # Bleed colour into the clear parts so far-away copies don't get dark fringes.
    save("Grime", colour, alpha)
