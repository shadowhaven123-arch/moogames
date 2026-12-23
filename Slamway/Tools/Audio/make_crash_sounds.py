"""Synthesizes the hits, wrecks and takedown stings. No samples are used. Needs numpy (Blender's Python works).

    python make_crash_sounds.py [output folder] [names...]      default: Assets/Audio, every sound

Each hit is built from the parts a real one has: a sharp crack, a body thump you feel, sheet metal folding,
panels ringing, loose bits rattling, and an echo off the street. Several versions of each, so none repeats.
"""
import os
import sys
import wave
import zlib

import numpy as np

import make_sounds_v2 as kit
from make_sounds_v2 import RATE, TAU, bell, clock, crunch, debris, finish, highpass, lowpass, noise, shape, struck, thump, unit

# ---- settings --------------------------------------------------
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(kit.ROOT, "Assets", "Audio")
SEED = 23
PEAK = -2.5         # highest allowed peak, dB
LEVEL = {"Hit": -17, "Slam": -15, "Crash": -15, "Takedown": -14, "HardHit": -13.5, "TakenDown": -13.5, "ScrapeLoop": -18.5, "Crunch": -16}   # average of the loudest 0.3 s, dB
# ----------------------------------------------------------------


def save(name, x, level, loop=False):
    x = np.atleast_2d(x)
    x = x - x.mean(axis=1, keepdims=True)
    power = np.convolve((x ** 2).mean(axis=0), np.ones(int(.3 * RATE)) / int(.3 * RATE), "same").max()
    x = kit.soft_limit(x * 10 ** (level / 20) / np.sqrt(power), 10 ** (PEAK / 20))
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(len(x)); f.setsampwidth(2); f.setframerate(RATE)
        f.writeframes(np.round(x.T * 32767).astype("<i2").tobytes())
    print(f"[Sound] {name}: {x.shape[1] / RATE:.2f} s, {len(x)} ch, peak {20 * np.log10(np.abs(x).max()):.1f} dB")


def r(low, high):
    return kit.rng.uniform(low, high)


def crack(t, bright=1.0):
    """The first few milliseconds: everything at once, then gone."""
    n = noise(len(t))
    sharp = unit(shape(n, lambda f: highpass(f, 500) * lowpass(f, 7000, 1))) * np.exp(-t * 210)
    slap = unit(shape(n, lambda f: bell(f, 950, .9))) * np.exp(-t * 60)
    return bright * .9 * sharp + slap


def grind(t, start, length, centre):
    """Metal dragged along the road: a stuttering, slowly sinking roar."""
    n = len(t)
    stick = np.abs(kit.drift(n, 18, 60)) ** 1.4 + .25
    env = np.clip((t - start) / .05, 0, 1) * np.exp(-np.maximum(t - start, 0) / length)
    low = unit(shape(noise(n), lambda f: bell(f, centre, .55) + .5 * bell(f, centre * 2.7, .3) + .25 * bell(f, centre * 5.2, .25)))
    return low * stick * env


def room(x, amount, decay, seconds=1.1):
    """Stereo street: a few early slaps off buildings, then a dull tail. Left and right differ, so it sounds wide."""
    out = []
    for _ in range(2):
        t = clock(min(seconds, len(x) / RATE))
        echo = shape(noise(len(t)), lambda f: highpass(f, 110) * lowpass(f, 1700, 1)) * np.exp(-t * decay) * np.minimum(1, t / .02)
        echo /= np.sqrt((echo ** 2).sum())
        for _ in range(4):
            k = int(r(.018, .11) * RATE)
            if k < len(echo):
                echo[k] += r(.2, .45) * kit.rng.choice((-1, 1))
        out.append(x + amount * kit.convolve(x, np.pad(echo, (0, len(x) - len(echo)))))
    return np.array(out)


def drive(x, amount):
    """Overload, like a microphone too close: thickens the hit and evens it out."""
    return np.tanh(x * amount / np.abs(x).max()) / np.tanh(amount)


def body(t, size, dull=1.0):
    """One full collision. size 0 is a knock, 1 is a car being destroyed."""
    folding = crunch(t, (820 - 330 * size) * dull * r(.88, 1.14), 24 - 14 * size, int(14 + 30 * size))
    ring = struck(t, folding + .5 * crack(t), int(40 + 50 * size), 210 - 90 * size, 4200 * dull, 13 - 7 * size)
    x = (1.2 + .7 * size) * thump(t, r(50, 58) - 12 * size, 150 - 20 * size, 36 - 8 * size, 13 - 6 * size)
    x += (.35 + .25 * size) * thump(t, 92, 240, 55, 24)          # the knock on top of the boom, heard on small speakers
    return x + .95 * crack(t, dull) + (.55 + .15 * size) * folding + (.32 + .1 * size) * ring


# ---- hits ------------------------------------------------------

def hit():
    """Clipping a wall or a car."""
    t = clock(.55)
    x = body(t, .12) + .1 * debris(t, 6, .05, .1, 600, 2600, 30)
    return np.array([finish(c, .15) for c in room(drive(x, 1.6), .28, 13)])


def slam():
    """Door to door at speed."""
    t = clock(.85)
    x = body(t, .5)
    k = int(r(.055, .09) * RATE)                                   # the back end follows the front end in
    x[k:] += .55 * body(t[:-k], .3, .85)
    x += .16 * debris(t, 16, .07, .16, 600, 3000, 26)
    return np.array([finish(c, .25) for c in room(drive(x, 2.2), .3, 9)])


def crash():
    """A wreck: the hit, a breath, then tumbling down the road."""
    t = clock(2.9)
    x = body(t, 1)
    when = 0
    for size in (.75, .5, .62, .34, .2):
        when += r(.24, .46)
        k = int(when * RATE)
        x[k:] += (.35 + .5 * size) * body(t[:-k], size, r(.7, .95))
    x += .34 * grind(t, r(.3, .45), .75, r(300, 380))
    x += .42 * debris(t, 80, .05, .55, 700, 4200, 22)
    x = drive(x, 2.6)
    return np.array([finish(c, .9) for c in room(x, .34, 4.5, 1.6)])


def scrape():
    """Loop: bodywork dragged along a barrier. Metal does not slide smoothly: it catches and lets go dozens of
    times a second, and every catch rings the panel."""
    n = 4 * RATE
    catches, grip = np.zeros(n), np.zeros(n)
    at = 0.0
    while at < n / RATE:
        k = int(at * RATE)
        size = min(kit.rng.lognormal(-.5, .95), 5)
        length = int(r(.002, .010) * RATE)
        catches[(k + np.arange(length)) % n] += size * noise(length) * np.exp(-np.arange(length) / length * 3)
        tail = int(.09 * RATE)
        grip[(k + np.arange(tail)) % n] += size * np.exp(-np.arange(tail) / (r(.008, .024) * RATE))
        at += kit.rng.gamma(1.5, .021)                                 # about 32 a second, never even
    modes = panel_response(.35, 80, 170, 5200, 26)
    ringing = unit(np.fft.irfft(np.fft.rfft(catches) * np.fft.rfft(modes, n), n))
    grit = unit(shape(noise(n), lambda f: bell(f, 2700, .7) + .5 * bell(f, 900, .5), True)) * (grip / grip.mean() + .15)
    judder = unit(shape(np.abs(catches), lambda f: bell(f, 95, .8), True))
    squeal = np.zeros(n)
    t = np.arange(n) / RATE
    for f, wide in ((1270, 30), (1985, 45), (3010, 60)):
        band = shape(noise(n), lambda q: np.exp(-.5 * ((q - f) / wide) ** 2), True)
        squeal += unit(band) * np.clip(kit.drift(n, .6, 7) - .5, 0, 1.6)
    x = ringing + .8 * grit + .7 * judder + .5 * squeal
    x = np.tanh(.42 * x)
    return shape(x, lambda f: highpass(f, 65) * lowpass(f, 6500, 2), True)


def panel_response(seconds, count, low, high, ring):
    return kit.panel(clock(seconds), count, low, high, ring)


def crunch_bit():
    """A panel giving way: a burst of sharp little buckles, then a creak."""
    t = clock(r(.3, .5))
    folding = crunch(t, r(480, 1050), r(13, 21), int(r(14, 30)))
    snaps = np.zeros(len(t))
    for when in np.sort(kit.rng.exponential(.045, int(r(5, 11)))):      # separate snaps you can pick out
        k = int(when * RATE)
        if k < len(t) - 900:
            snaps[k:] += r(.3, 1) * crack(t[:len(t) - k], r(.7, 1.2))
    ring = struck(t, folding + .6 * snaps, 50, 190, 4800, 15)
    x = .8 * folding + .75 * snaps + .45 * ring + .5 * thump(t, 75, 190, 45, 20)
    return np.array([finish(c, .12) for c in room(drive(x, 2.6), .2, 14, .5)])


# ---- takedown stings -------------------------------------------

def guitar(seconds, notes, damp=.5, mute=False):
    """Plucked strings through an overdriven amp and a speaker cabinet."""
    n = int(seconds * RATE)
    dry = np.zeros(n)
    for f in notes:
        for detune in (1, r(1.002, 1.005)):
            period = RATE / (f * detune)
            whole = int(period)
            part = period - whole
            line = shape(noise(whole + 2), lambda q: lowpass(q, 3800, 1))
            line /= np.abs(line).max()
            keep = .985 if mute else .9975
            out = np.zeros(n)
            # A block of one period at a time: each pass round the string is the last one, slightly dulled.
            out[:whole + 2] = line
            at = whole + 2
            while at < n:
                m = min(whole, n - at)
                a = out[at - whole - 1:at - whole - 1 + m]
                b = out[at - whole:at - whole + m]
                c = np.concatenate(([out[at - whole - 2]], a[:-1]))
                here = (1 - part) * b + part * a
                before = (1 - part) * a + part * c
                out[at:at + m] = keep * ((1 - damp * .5) * here + damp * .5 * before)
                at += m
            dry += out
    dry = shape(dry, lambda f: highpass(f, 90))
    amp = np.tanh(9 * dry / np.abs(dry).max()) + .3 * np.tanh(3 * dry / np.abs(dry).max())
    return unit(shape(amp, lambda f: highpass(f, 85) * lowpass(f, 3900, 3) * (1 + bell(f, 2300, .5, .7) + bell(f, 130, .5, .5))))


def tone(note):
    return 440 * 2 ** ((note - 69) / 12)


def power(root):
    return tone(root), tone(root + 7), tone(root + 12)


def whoosh(t, peak, low, high):
    """Air rushing in, getting brighter until it peaks."""
    x = np.zeros(len(t))
    for c in np.geomspace(low, high, 5):
        at = peak * (.55 + .45 * np.log(c / low) / np.log(high / low))
        x += unit(shape(noise(len(t)), lambda f: bell(f, c, .4))) * np.exp(-.5 * ((t - at) / np.where(t < at, .09, .035)) ** 2)
    return x


def boom(t, high, low, slide, decay):
    return np.tanh(1.8 * thump(t, low, high, slide, decay))


def takedown():
    """You got them: a huge slam, then two guitar stabs that jump up, with a boom under each."""
    t = clock(2.1)
    x = 1.15 * drive(body(t, .85), 2.4) + .7 * boom(t, 120, 38, 14, 4)
    x += .2 * debris(t, 40, .05, .4, 1200, 5200, 22)
    first, second = int(.10 * RATE), int(.31 * RATE)
    stab = guitar(.24, power(40), mute=True)
    x[first:first + len(stab)] += .38 * stab * np.minimum(1, (len(stab) - np.arange(len(stab))) / 900)
    ring = guitar(2.1 - .31, power(47) + (tone(64),))
    x[second:second + len(ring)] += .46 * ring * np.exp(-clock(len(ring) / RATE) * 1.5)
    x[second:] += .75 * boom(t[:len(t) - second], 150, 55, 22, 6) + .3 * drive(body(t[:len(t) - second], .4), 2)
    return np.array([finish(c, .7) for c in room(x, .3, 5, 1.4)])


def hard_hit():
    """A rival hits you: heard from inside the car. Deep and close, with the cabin rattling and the ears ringing."""
    t = clock(1.15)
    outside = shape(drive(body(t, .8, .75), 3), lambda f: highpass(f, 55) * lowpass(f, 2400, 1) * (1 + bell(f, 420, .8, .9)))
    x = 1.5 * outside / np.abs(outside).max() + .5 * boom(t, 170, 58, 20, 8) + .3 * crack(t, .8)
    shake = np.maximum(0, np.sin(TAU * (27 * t - 6 * t ** 2))) ** 3 * np.exp(-t * 5)     # trim buzzing against its clips
    x += .5 * shake * unit(shape(noise(len(t)), lambda f: bell(f, 760, .45) + .5 * bell(f, 1900, .3)))
    x += .1 * np.sin(TAU * 1180 * t) * np.minimum(1, t / .05) * np.exp(-t * 4.2)
    return np.array([finish(c, .35) for c in room(x, .16, 16)])


def taken_down():
    """A rival gets you: the crash, then a sour chord that dies like a tape being stopped."""
    t = clock(2.6)
    x = 1.15 * drive(body(t, 1, .9), 2.8) + .8 * boom(t, 110, 30, 9, 2.6)
    k = int(.34 * RATE)
    x[k:] += .5 * drive(body(t[:-k], .7, .75), 2.4)
    chord = guitar(3, (tone(40), tone(46), tone(52)))              # a tritone: the ugly one
    place = clock(2.2)
    speed = np.clip(1 - (place / 1.75), 0, 1) ** .75               # slows to a stop
    read = np.minimum(np.cumsum(speed), len(chord) - 2)
    slow = np.interp(read, np.arange(len(chord)), chord) * np.clip(speed * 3, 0, 1) * np.exp(-place * .5)
    at = int(.12 * RATE)
    x[at:at + len(slow)] += .5 * slow
    x += .22 * debris(t, 45, .1, .5, 500, 2400, 20) + .2 * grind(t, .5, .5, 240)
    return np.array([finish(c, .8) for c in room(x, .32, 4.5, 1.5)])


JOBS = {"Hit1": hit, "Hit2": hit, "Hit3": hit, "Hit4": hit, "Slam1": slam, "Slam2": slam, "Slam3": slam,
        "Crash1": crash, "Crash2": crash, "Crash3": crash, "Takedown": takedown, "HardHit": hard_hit, "TakenDown": taken_down, "ScrapeLoop": scrape,
        **{f"Crunch{i}": crunch_bit for i in range(1, 7)}}

if __name__ == "__main__":
    # The impacts are real recordings now (make_real_sounds.py), and Takedown is final. Name what you want remade.
    if not sys.argv[2:]: sys.exit("Name the sounds to make: " + " ".join(JOBS))
    for name in sys.argv[2:]:
        kit.rng = np.random.default_rng([SEED, zlib.crc32(name.encode())])
        save(name, JOBS[name](), LEVEL[name.rstrip("123456")], name.endswith("Loop"))
