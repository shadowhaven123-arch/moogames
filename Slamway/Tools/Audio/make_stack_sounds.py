"""Sounds for the falling chimney, made from nothing: a works siren, brickwork groaning, and the landing.
Writes only its own three files and never touches another:  python make_stack_sounds.py [output folder]"""
import os
import sys
import wave

import numpy as np

# ---- settings --------------------------------------------------
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "Assets", "Audio")
RATE = 44100
LEVEL = {"StackSiren": -19, "StackGroan": -15.5, "StackLand": -12.5}    # loudest 0.3 s, dB. Wrecks are about -15
# ----------------------------------------------------------------
rng = np.random.default_rng(77)


def band(n, low, high, soft=.5):
    f = np.fft.rfftfreq(n, 1 / RATE)
    s = np.fft.rfft(rng.standard_normal(n)) / (1 + (low / np.maximum(f, 1)) ** (4 / soft * .5)) / (1 + (f / high) ** (4 / soft * .5))
    x = np.fft.irfft(s, n)
    return x / x.std()


def slow(n, hz):
    k = int(n / RATE * hz) + 4
    return np.interp(np.linspace(0, k - 1, n), np.arange(k), rng.random(k))


def save(name, x):
    x = np.atleast_2d(x)
    x = x - x.mean(axis=1, keepdims=True)
    w = int(.3 * RATE)
    loud = np.sqrt(np.convolve((x ** 2).mean(axis=0), np.ones(w) / w, "same").max())
    x = x * 10 ** (LEVEL[name] / 20) / loud
    top = 10 ** (-1.5 / 20)
    x = np.where(np.abs(x) > .6 * top, np.sign(x) * (.6 * top + .4 * top * np.tanh((np.abs(x) - .6 * top) / (.4 * top))), x)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(len(x)); f.setsampwidth(2); f.setframerate(RATE)
        f.writeframes(np.round(x.T * 32767).astype("<i2").tobytes())
    print(f"[Sound] {name}: {x.shape[1] / RATE:.2f} s, peak {20 * np.log10(np.abs(x).max()):.1f} dB")


def siren():
    """One slow wail that loops without a seam: whole numbers of turns."""
    n = int(4 * RATE)
    t = np.arange(n) / RATE
    hz = 430 + 170 * (.5 - .5 * np.cos(2 * np.pi * t / 4)) ** .8
    hz *= round(hz.mean() * 4) / (hz.mean() * 4)
    turn = 2 * np.pi * np.cumsum(hz) / RATE
    x = np.tanh(2.2 * (np.sin(turn) + .45 * np.sin(2 * turn + .4) + .3 * np.sin(3 * turn))) * .8 + .2 * np.sin(4 * turn)
    f = np.fft.rfftfreq(n, 1 / RATE)
    x = np.fft.irfft(np.fft.rfft(x) / (1 + (f / 2300) ** 2) / (1 + (260 / np.maximum(f, 1)) ** 2), n)     # through an old horn
    save("StackSiren", x)


def groan():
    n = int(4.6 * RATE)
    t = np.arange(n) / RATE
    out = []
    grow = np.clip(t / 3.6, 0, 1) ** 1.6
    cracks = np.zeros(n)
    for at in np.concatenate([[.02, .09, .2], 4.4 * np.sqrt(rng.random(46))]):
        k, size = int(at * RATE), rng.uniform(.25, 1) * (1 if at > .3 else 1.6)
        m = min(n - k, int(.25 * RATE))
        cracks[k:k + m] += size * (band(int(.25 * RATE), 250, 4200) * np.exp(-np.arange(int(.25 * RATE)) / RATE * rng.uniform(25, 70)))[:m]
    for _ in range(2):
        rumble = band(n, 28, 120) * (.4 + .9 * grow)
        stone = band(n, 160, 900) * slow(n, 14) ** 2 * (.15 + .9 * grow)
        creak = np.zeros(n)
        for f0 in (92, 141, 233):
            bend = f0 * (1 - .28 * grow + .05 * slow(n, 3))
            creak += np.tanh(3 * np.sin(2 * np.pi * np.cumsum(bend) / RATE)) * slow(n, 9) ** 3 * .5
        out.append(rumble * .9 + stone * .55 + creak * .5 * np.exp(-((t - 1.3) / 1.2) ** 2) + cracks * .75 + .3 * band(n, 300, 2400) * grow ** 2)
    save("StackGroan", np.array(out) * np.clip((4.6 - t) / .5, 0, 1) * np.clip(t / .004, 0, 1))


def land():
    n = int(5 * RATE)
    t = np.arange(n) / RATE
    out = []
    # The foot lands first and the top last, over a third of a second.
    for ear in range(2):
        x = np.zeros(n)
        for at, size in ((0, .8), (.07, .7), (.15, .85), (.24, 1.1)):
            u = np.maximum(t - at - ear * .004, 0)
            on = u > 0
            x += size * on * (np.sin(2 * np.pi * (34 * u + 2.2 * (1 - np.exp(-u * 16)))) * np.exp(-u * 4.2) * 2.0 + band(n, 40, 260) * np.exp(-u * 5) * 1.3 + band(n, 300, 5200) * np.exp(-u * 13) * .9)
        x += band(n, 180, 3200) * slow(n, 30) ** 2 * np.exp(-t * 1.5) * np.clip(t / .2, 0, 1) * 1.1
        for at in .3 + 3.6 * rng.random(70) ** 1.7:       # bricks still coming down
            k, m = int(at * RATE), int(.12 * RATE)
            hit = band(m, 500, 5000) * np.exp(-np.arange(m) / RATE * rng.uniform(40, 110)) * rng.uniform(.1, .6) * np.exp(-at * .5)
            x[k:k + m] += hit[:max(0, n - k)]
        out.append(x)
    save("StackLand", np.array(out) * np.clip((5 - t) / 1.2, 0, 1))


siren(); groan(); land()
