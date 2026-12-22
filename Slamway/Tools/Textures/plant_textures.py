"""Paints the leaf and palm textures used by PlantBuilder. No photos or downloads. Run with any Python 3 that has numpy:
python Tools/Textures/plant_textures.py                 (writes to TestOutput/agent-trees)
python Tools/Textures/plant_textures.py Assets/Art/Textures/Surfaces
Leaves.png  2 x 2 leaf clusters. Bottom row: sunlit, middle. Top row: warm, shaded.
Palm.png    left to right: a green frond, a dry frond, and palm trunk that repeats upwards."""
import os
import struct
import sys
import zlib

import numpy as np

# ---------------------------------------------------------------- settings
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "TestOutput", "agent-trees")
SIZE = 1024
LEAVES = 330                            # leaves in one cluster
FROND = (.0, .40)                       # parts of Palm.png, matched in PlantBuilder
DRY = (.41, .79)
TRUNK = (.82, 1.0)
# ----------------------------------------------------------------
F = np.float32


def hexa(h):
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)


def mix(a, b, t):
    return a + (b - a) * t


def calm(rgb, keep):
    """Takes some strength out of the colours. Real leaves are greyer than you'd think."""
    grey = (rgb @ np.array([.3, .59, .11], F))[..., None]
    return grey + (rgb - grey) * keep


def save(name, rgb, alpha):
    data = (np.clip(np.dstack([rgb, alpha]), 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    raw = np.zeros((h, w * c + 1), np.uint8)
    raw[:, 1:] = data[::-1].reshape(h, -1)      # row 0 is the bottom, as in Unity

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    with open(os.path.join(OUT, name + ".png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw.tobytes(), 6)) + chunk(b"IEND", b""))
    print("[Texture]", name, w, "x", h, "cover %.2f" % (alpha > .45).mean(), flush=True)


def spread(rgb, a):
    """Fills the see-through parts with the nearest leaf colour, so edges and small mips never go dark or grey."""
    levels = [(rgb * a[..., None], a)]
    while levels[-1][1].shape[0] > 1 and levels[-1][1].shape[1] > 1:
        c, k = levels[-1]
        h, w = k.shape[0] // 2 * 2, k.shape[1] // 2 * 2
        c, k = c[:h, :w], k[:h, :w]
        levels.append((c.reshape(h // 2, 2, w // 2, 2, 3).mean((1, 3)), k.reshape(h // 2, 2, w // 2, 2).mean((1, 3))))
    c, k = levels[-1]
    full = c / np.maximum(k, 1e-6)[..., None]
    for c, k in levels[-2::-1]:
        up = full.repeat(2, 0).repeat(2, 1)
        up = np.pad(up, ((0, k.shape[0] - up.shape[0]), (0, k.shape[1] - up.shape[1]), (0, 0)), "edge")
        full = c + up * (1 - np.clip(k, 0, 1))[..., None]
    return full


class Card:
    """A picture with see-through parts. Lengths are in pixels."""
    def __init__(self, h, w):
        self.rgb, self.a = np.zeros((h, w, 3), F), np.zeros((h, w), F)

    def blade(self, x, y, angle, long, wide, colour, bend=0.0, blunt=.62, fold=.12, rib=.18, shadow=0.0):
        """One leaf from its stalk. bend curls it sideways, in radians from stalk to tip."""
        h, w = self.a.shape
        reach = long + wide + 4
        mx, my = x + np.cos(angle + bend / 2) * long / 2, y + np.sin(angle + bend / 2) * long / 2
        half = reach / 2 + abs(bend) * long * .3 + 3
        x0, x1, y0, y1 = int(max(0, mx - half)), int(min(w, mx + half)), int(max(0, my - half)), int(min(h, my + half))
        if x1 <= x0 or y1 <= y0:
            return
        Y, X = np.mgrid[y0:y1, x0:x1].astype(F)
        X, Y = X + .5 - x, Y + .5 - y
        u, v = (X * np.cos(angle) + Y * np.sin(angle)) / long, -X * np.sin(angle) + Y * np.cos(angle)
        v = v - bend * long * .5 * np.clip(u, 0, 1.2) ** 2
        t = np.clip(u, 0, 1)
        edge = wide / 2 * np.sin(np.pi * t ** blunt) ** .85
        inside = np.minimum(edge - np.abs(v), np.minimum(u, 1 - u) * long)
        m = np.clip(inside + .5, 0, 1) * (u > 0) * (u < 1)
        rgb, a = self.rgb[y0:y1, x0:x1], self.a[y0:y1, x0:x1]
        if shadow:
            dark = np.clip((inside + wide * .22) / (wide * .3), 0, 1) * (u > -.05) * (u < 1.1)
            rgb *= (1 - shadow * dark)[..., None]
        shade = 1 + fold * np.tanh(v / 1.5) + .22 * (t - .5) + rib * np.exp(-(v / max(.8, wide * .05)) ** 2)
        k = m[..., None]
        rgb[:] = rgb * (1 - k) + np.clip(colour * shade[..., None], 0, 1) * k
        a[:] = np.maximum(a, m)

    def twig(self, x, y, angle, long, wide, colour):
        self.blade(x, y, angle, long, wide, colour, 0, .3, .2, 0)


def cluster(seed, dark, light, power):
    """A loose round spray of leaves on twigs, seen from outside the crown."""
    n = SIZE // 2
    c, r = Card(n, n), np.random.default_rng(seed)
    arms = 9
    turn = r.uniform(0, 7)
    twigs = [(turn + (k + r.uniform(-.3, .3)) * 2 * np.pi / arms, n * r.uniform(.31, .42)) for k in range(arms)]
    for a, long in twigs:
        c.twig(n / 2, n / 2, a, long, 5, hexa("45382a") * power)
    for k in range(LEAVES):
        depth = k / LEAVES                      # later leaves lie on top
        if r.random() < .42:
            a, d = r.uniform(0, 7), n * .22 * r.random() ** .6
        else:
            a, long = twigs[r.integers(arms)]
            d = long * r.uniform(.2, 1.0) ** .75
            a = a + r.normal(0, .17)
        x, y = n / 2 + np.cos(a) * d, n / 2 + np.sin(a) * d
        long = n * r.uniform(.072, .112)
        face = a + r.normal(0, .85)
        # Stay clear of the neighbouring clusters.
        if np.hypot(x + np.cos(face) * long - n / 2, y + np.sin(face) * long - n / 2) > n * .475:
            continue
        colour = mix(dark, light, np.clip(r.normal(.25 + .5 * depth, .2), 0, 1)) * power * (.62 + .38 * depth) * r.uniform(.88, 1.1)
        c.blade(x, y, face, long, long * r.uniform(.50, .68), colour, r.normal(0, .25), .66, .10, .16, .30)
    return calm(spread(c.rgb, c.a), .78), c.a


def leaves():
    looks = [(41, "4c6a2b", "93ab4c", 1.0), (42, "40602a", "7d9a44", .90), (43, "566a2a", "a5aa4a", .96), (44, "3a572c", "65853f", .84)]
    tiles = [cluster(seed, hexa(d), hexa(l), p) for seed, d, l, p in looks]
    row = lambda i, k: np.concatenate([tiles[i][k], tiles[i + 1][k]], 1)
    save("Leaves", *[np.concatenate([row(0, k), row(2, k)], 0) for k in (0, 1)])


def frond(seed, wide, dark, light, stem, dry):
    c, r = Card(SIZE, wide), np.random.default_rng(seed)
    mid, count = wide / 2, 74
    for k in range(count):
        t = k / (count - 1)
        y = SIZE * (.10 + .84 * t)
        # Longest a third of the way up, short at the tip.
        long = wide * .60 * (np.sin(np.pi * (.13 + .80 * t ** .85)) ** .75)
        for s in (-1, 1):
            if dry and r.random() < .22:
                continue
            a = np.pi / 2 - s * (1.02 - .62 * t + r.normal(0, .06 + .12 * dry))
            size = long * r.uniform(.88, 1.05) * (r.uniform(.6, 1) if dry else 1)
            size = min(size, (mid - 5) / max(.2, abs(np.cos(a))), (SIZE - 6 - y) / max(.05, np.sin(a)))
            colour = mix(dark, light, np.clip(r.normal(.35 + .3 * t, .22), 0, 1)) * r.uniform(.85, 1.08)
            c.blade(mid, y, a, size, 13.5 - 4 * t, colour, -s * r.uniform(-.02, .12), .42, .16, .10, .22)
    for k in range(60):
        t = k / 60
        c.blade(mid, SIZE * (.002 + .95 * t), np.pi / 2, SIZE * .04, 15 * (1 - .8 * t), stem * (1.05 - .1 * (k % 2)), 0, .5, .15, .1)
    return calm(spread(c.rgb, c.a), .8), c.a


def trunk(wide):
    """Ringed grey-brown trunk with old leaf scars. Tiles upwards and around."""
    r = np.random.default_rng(53)
    rings = 14
    y, x = np.mgrid[0:SIZE, 0:wide].astype(F)
    u, v = x / wide, y / SIZE
    wave = .10 * np.sin(2 * np.pi * (u * 2 + .1)) + .05 * np.sin(2 * np.pi * (u * 5 + v * 3))
    p = (v * rings + wave) % 1
    ring = (np.floor(v * rings + wave) % rings).astype(int)
    tone = r.uniform(.86, 1.12, rings)[ring]
    grain = r.standard_normal((SIZE, wide)).astype(F)
    grain = np.fft.irfft2(np.fft.rfft2(grain) * np.exp(-(np.fft.fftfreq(SIZE)[:, None] * 26) ** 2 - (np.fft.rfftfreq(wide)[None] * 3) ** 2), (SIZE, wide))
    grain /= grain.std()
    lip = np.exp(-((p - .10) / .07) ** 2) - .9 * np.exp(-(np.minimum(p, 1 - p) / .055) ** 2)
    light = np.clip(.52 + .16 * p + .22 * lip + .085 * grain, 0, 1) * tone
    return mix(hexa("46403c"), hexa("b3aba2"), np.clip(light, 0, 1)[..., None]), np.ones((SIZE, wide), F)


def palms():
    rgb, a = np.zeros((SIZE, SIZE, 3), F), np.zeros((SIZE, SIZE), F)
    px = lambda part: (int(round(part[0] * SIZE)), int(round(part[1] * SIZE)))
    for part, made in ((FROND, lambda w: frond(51, w, hexa("40602c"), hexa("8fa656"), hexa("a09a5c"), False)),
                       (DRY, lambda w: frond(52, w, hexa("665844"), hexa("a5967c"), hexa("877a64"), True)), (TRUNK, trunk)):
        x0, x1 = px(part)
        rgb[:, x0:x1], a[:, x0:x1] = made(x1 - x0)
    # Give the gaps their neighbour's colour. The one beside the trunk is solid, so small mips never eat into it.
    x0, x1 = px((FROND[1], DRY[0]))
    rgb[:, x0:x1] = rgb[:, x0 - 1:x0]
    x0, x1 = px((DRY[1], TRUNK[0]))
    rgb[:, x0:x1] = rgb[:, x1:x1 + 1]
    a[:, x1 - 14:x1] = 1
    save("Palm", rgb, a)


if __name__ == "__main__":
    OUT = sys.argv[1] if len(sys.argv) > 1 else OUT
    os.makedirs(OUT, exist_ok=True)
    leaves()
    palms()
