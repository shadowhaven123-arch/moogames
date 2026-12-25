"""Textures for the falling chimney: sooty brick, the grime over the whole stack, and the works kit's trim sheet.
Run with Blender's Python (needs numpy):  python stack_textures.py [output folder]
Alpha is smoothness, as everywhere else in the game. make_stack.py makes the rubble texture and the signs."""
import os
import struct
import sys
import zlib

import numpy as np

# ---- settings --------------------------------------------------
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "Assets", "Art", "Textures", "Surfaces")
SIZE = 2048
BRICK_METRES = 4.0      # one repeat
KIT_METRES = 8.0        # one repeat across the trim sheet
# The trim sheet's bands, bottom to top, in metres. make_stack.py reads these too.
BANDS = {"sheet": (0.0, 2.4), "hazard": (2.4, 3.0), "steel": (3.0, 4.0), "concrete": (4.0, 5.4), "signs": (5.4, 8.0)}
# ----------------------------------------------------------------
rng = np.random.default_rng(41)


def png(path, a):
    a = np.clip(np.round(a * 255), 0, 255).astype(np.uint8)[::-1]
    h, w, c = a.shape
    raw = np.zeros((h, w * c + 1), np.uint8)
    raw[:, 1:] = a.reshape(h, -1)
    def chunk(kind, data): return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw.tobytes(), 6)) + chunk(b"IEND", b""))
    print("[Texture]", os.path.basename(path), w, "x", h)


def fog(h, w, size, rough=1.0, stretch=(1, 1)):
    """Cloudy noise that repeats, 0 to 1. size is its biggest blob as a share of the picture."""
    f = np.fft.rfft2(rng.standard_normal((h, w)))
    y = np.fft.fftfreq(h)[:, None] * h * stretch[1]
    x = np.fft.rfftfreq(w)[None] * w * stretch[0]
    k = np.sqrt(x * x + y * y)
    a = np.fft.irfft2(f / (k ** 2 + (1 / size) ** 2) ** (.5 + .5 * rough), (h, w))
    lo, hi = np.percentile(a, [1, 99])
    return np.clip((a - lo) / (hi - lo), 0, 1)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t): return a + (b - a) * t[..., None]
def rgb(h): return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def normals(height, metres):
    """Height in metres to a normal map (green up)."""
    d = metres / height.shape[1]
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / (2 * d)
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / (2 * d)
    n = np.stack([-dx, -dy, np.ones_like(dx)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True) * .5 + .5


def brick():
    n, across, rows = SIZE, 18, 52
    y, x = np.mgrid[0:n, 0:n] / n
    row = np.floor(y * rows).astype(int)
    u = x * across + (row % 2) * .5
    col = np.floor(u).astype(int) % across
    bw, bh = BRICK_METRES / across, BRICK_METRES / rows
    wob = (fog(n, n, .02) - .5) * .006
    ex = np.minimum(u % 1, 1 - u % 1) * bw + wob
    ey = np.minimum(y * rows % 1, 1 - y * rows % 1) * bh + wob
    face = step(.003, .009, np.minimum(ex, ey))
    tone, warm, lift, odd = (rng.random((rows, across))[row, col] for _ in range(4))
    grain, chips, stain, soot = fog(n, n, .01, .5), fog(n, n, .015), fog(n, n, .2), fog(n, n, .12, 1, (1, .35))
    c = mix(np.broadcast_to(rgb("6E3B2A"), (n, n, 3)), np.broadcast_to(rgb("8A5138"), (n, n, 3)), tone)
    c = mix(c, np.broadcast_to(rgb("4A2A24"), (n, n, 3)), step(.8, .95, warm))
    c = mix(c, np.broadcast_to(rgb("9A6C4E"), (n, n, 3)), step(.92, 1, odd))
    c = c * (.78 + .44 * grain)[..., None]
    chip = step(.80, .90, chips) * face
    c = mix(c, np.broadcast_to(rgb("A0674B"), (n, n, 3)), chip * .5)
    mortar = rgb("77706A") * (.65 + .5 * grain)[..., None]
    c = mix(mortar, c, face)
    c = mix(c, np.broadcast_to(rgb("2A2624"), (n, n, 3)), step(.42, .95, soot) * .62)
    c = mix(c, np.broadcast_to(rgb("B7ADA0"), (n, n, 3)), step(.78, 1, stain) * .16 * grain)
    c *= (.62 + .38 * step(0, .014, np.minimum(ex, ey)))[..., None]      # dirt in the joints
    grey = c.mean(axis=-1, keepdims=True)
    c = grey + (c - grey) * .74
    height = face * .006 + lift * .0025 * face - chip * .004 + grain * .0012
    png(os.path.join(OUT, "SootBrick.png"), np.dstack([c, .10 + .12 * grain * face]))
    png(os.path.join(OUT, "SootBrick_N.png"), normals(height, BRICK_METRES))


def macro():
    """Weather over all 96 m of the stack: soot from the mouth, streaks under each iron band, damp at the foot. Mid grey changes nothing."""
    h, w = 2048, 512
    y, x = np.mgrid[0:h, 0:w]
    y = (y / h) * 96
    drips, blot, fine = fog(h, w, .25, .6, (.06, 6)), fog(h, w, .25), fog(h, w, .03)
    v = np.full((h, w), .60) + (blot - .5) * .22 + (fine - .5) * .08
    v *= 1 - .74 * step(66, 95, y + (drips - .5) * 34)
    v *= 1 - .36 * step(9, 0, y + (blot - .5) * 6)
    for k in range(18):
        top = 6 + k * 5.0
        below = np.clip((top - y) / 3.4, 0, 1)
        v *= 1 - .42 * (y < top) * (1 - below) * (.35 + .9 * step(.35, .8, drips))
    c = np.dstack([v * 1.02, v, v * .985])
    wash = step(.72, .95, drips) * step(20, 50, y) * step(84, 60, y)
    c = mix(c, np.broadcast_to(np.array([.62, .60, .57]), c.shape), wash * .35)
    # Faded white and dark red aircraft bands near the top.
    for a, b, t in ((78, 82, (.92, .88, .85)), (70, 74, (.92, .88, .85))):
        band = step(a, a + .15, y) * step(b, b - .15, y) * step(.25, .55, fine * .5 + blot * .5)
        c = mix(c, np.clip(c * 1.0 * np.array(t) * 2.3, 0, 1), band)
    png(os.path.join(OUT, "StackGrime_M.png"), np.clip(c, 0, 1))


def kit():
    n = SIZE
    y, x = np.mgrid[0:n, 0:n] / n * KIT_METRES
    grain, blot, rust, drips, scratch = fog(n, n, .01, .5), fog(n, n, .12), fog(n, n, .05), fog(n, n, .2, .7, (.12, 5)), fog(n, n, .1, .6, (.2, 14))
    c, smooth, height = np.zeros((n, n, 3)), np.full((n, n), .2), grain * .0008
    def fill(colour): return np.broadcast_to(rgb(colour), (n, n, 3)) * (.86 + .28 * grain)[..., None]
    def put(band, colour, shine):
        a, b = BANDS[band]
        m = (y >= a) & (y < b)
        c[m], smooth[m] = colour[m], shine[m]
        return y - a, b - a
    corroded = mix(fill("6B3A1E"), fill("3A2318"), blot)
    # Painted sheeting: rust climbs from the bottom and runs from the bolts.
    low, tall = y, 2.4
    paint = mix(fill("4C5A55"), fill("5F6B64"), blot) * (.75 + .3 * drips)[..., None]
    eaten = step(.52, .72, rust * .55 + drips * .3 + .42 * step(.7, 0, low) + .12 * step(2.1, 2.4, low))
    put("sheet", mix(paint, corroded, eaten), .34 - .26 * eaten)
    height = height - eaten * .0015 * (y < 2.4)
    # Hazard stripes, scraped.
    a = BANDS["hazard"][0]
    stripe = step(-.03, .03, np.sin((x + (y - a)) * np.pi * 2 / .8) * .1)
    worn = step(.58, .74, rust * .6 + scratch * .45)
    put("hazard", mix(mix(fill("C08A10"), fill("161616"), stripe) * (.7 + .35 * drips)[..., None], corroded, worn), .4 - .28 * worn)
    # Old structural steel: dark paint, rusting.
    worn = step(.45, .7, rust * .6 + drips * .45)
    put("steel", mix(fill("2E3532"), corroded, worn), .42 - .3 * worn)
    # Poured concrete, rain-stained, with chips.
    a = BANDS["concrete"][0]
    chip = step(.8, .87, rust)
    conc = mix(fill("8B867C"), fill("5E5A53"), blot) * (.68 + .42 * drips)[..., None]
    put("concrete", mix(conc, fill("A39D90"), chip * .6), .16 + 0 * chip)
    height = height - chip * .006 * ((y >= a) & (y < a + 1.4))
    # The signs are printed on by make_stack.py. Until then this is a dirty white board.
    put("signs", fill("C9C4B4") * (.7 + .35 * drips)[..., None], .3 + 0 * grain)
    png(os.path.join(OUT, "StackKit.png"), np.dstack([np.clip(c, 0, 1), np.clip(smooth, 0, 1)]))
    png(os.path.join(OUT, "StackKit_N.png"), normals(height, KIT_METRES))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    brick(); macro(); kit()
