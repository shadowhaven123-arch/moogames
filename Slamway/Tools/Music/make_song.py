"""Writes "Guardrail Kiss", Slamway's race music, as an editable FL Studio project.
Original early-2000s-style pop-punk instrumental. Uses only sounds that ship with FL Studio.

Run with any Python 3, for example the one inside Blender:
"C:/Program Files/Blender Foundation/Blender 5.3/5.3/python/bin/python.exe" Tools/Music/make_song.py"""
import copy
import os
import random
import struct

# ---------------------------------------------------------------- settings
TEMPO = 180
FL_DATA = r"C:\Program Files\Image-Line\FL Studio 2026\Data"
# An empty template saved by FL 25.2, the version whose timeline layout this script writes. Newer FL versions
# convert it when they open it.
SHELL = r"Templates\Utility\Remix a song\Remix a song.flp"
TITLE = "Guardrail Kiss"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), TITLE + ".flp")
SEED = 4
# channel: (kind, sound, mixer track, pan -1..1, volume 0..1)
KIT = r"Patches\Packs\Drums\Kits\HQ Rock Kit\%s.wav"
CHANNELS = {
    "Kick":        ("wav", KIT % "Kick 1 HQ Rock #7", 1, 0, .86),
    "Snare":       ("wav", KIT % "Snare Hit HQ Rock #7", 2, 0, .84),
    "Snare soft":  ("wav", KIT % "Snare Hit HQ Rock #4", 2, 0, .72),
    "Hat closed":  ("wav", KIT % "HH Closed HQ Rock #6", 3, .3, .46),
    "Hat open":    ("wav", KIT % "HH Half HQ Rock #7", 3, .3, .42),
    "Ride":        ("wav", KIT % "Ride HQ Rock #7", 3, -.35, .46),
    "Crash L":     ("wav", KIT % "Crash HQ Rock #8", 3, -.55, .52),
    "Crash R":     ("wav", KIT % "Crash HQ Rock #7", 3, .55, .52),
    "Tom high":    ("wav", KIT % "Tom 1 HQ Rock #7", 4, -.25, .74),
    "Tom mid":     ("wav", KIT % "Tom 2 HQ Rock #7", 4, .1, .74),
    "Tom low":     ("wav", KIT % "Tom 3 HQ Rock #7", 4, .35, .78),
    "Bass":        ("fst", r"Patches\Packs\Instruments\Bass\Ibanez.fst", 5, 0, .78),
    "Guitar L":    ("fst", r"Patches\Packs\Instruments\Guitar\Picked Humb.fst", 6, 0, .78),
    "Guitar R":    ("fst", r"Patches\Packs\Instruments\Guitar\Strat Pos A.fst", 7, 0, .78),
    "Lead":        ("fst", r"Patches\Packs\Instruments\Guitar\Picked Humb.fst", 8, 0, .78),
    "Clean":       ("fst", r"Patches\Packs\Instruments\Guitar\Strat Pos B.fst", 9, 0, .78),
    "Bass grit":   ("fst", r"Patches\Packs\Instruments\Bass\Ibanez.fst", 10, 0, .78),   # same notes, distorted
}
FX = r"Patches\Plugin presets\Effects"
AMP = FX + r"\Distructor\Guitar\%s.fst"
BRITISH = FX + r"\Patcher\X Youlean\British Guitar AMP.fst"
CLEANUP = FX + r"\Fruity Parametric EQ 2\30Hz + 18kHz cut.fst"
# mixer track: (name, volume 0..1.25, pan -1..1, effects in order)
MIXER = {
    0: ("Master", 1.0, 0, [CLEANUP, FX + r"\Fruity Limiter\For drums.fst"]),
    1: ("Kick", 1.1, 0, []),
    2: ("Snare", 1.12, 0, []),
    3: ("Cymbals", .80, 0, []),
    4: ("Toms", 1.05, 0, []),
    5: ("Bass", .88, 0, [FX + r"\Fruity Fast Dist\warmth.fst", CLEANUP]),
    10: ("Bass grit", .64, 0, [AMP % "Mildist", CLEANUP]),
    6: ("Guitar L", .61, -.8, [AMP % "Mildist", BRITISH]),
    7: ("Guitar R", .63, .8, [AMP % "Mildist", BRITISH]),
    8: ("Lead", .84, .12, [AMP % "Soloist", CLEANUP]),
    9: ("Clean", .95, -.2, []),
}
# ----------------------------------------------------------------

PPQ = 96
E8, S16, BAR = 48, 24, 384
rng = random.Random(SEED)

# Root notes; a power chord adds the fifth and the octave.
# The Ibanez samples sound two octaves below the key that plays them.
TRANSPOSE = {"Bass": 24, "Bass grit": 24}
ROOT = {"D": 50, "A": 45, "Bm": 47, "G": 43, "Em": 40, "F#": 42}
# Melodies as (eighth, length in eighths, MIDI note), one list per bar.
HOOK = [
    [(0, 1, 78), (1, 1, 78), (2, 1, 76), (3, 2, 74), (5, 1, 69), (6, 2, 74)],
    [(0, 1, 76), (1, 1, 76), (2, 1, 74), (3, 2, 73), (5, 1, 69), (6, 2, 73)],
    [(0, 1, 74), (1, 1, 74), (2, 1, 73), (3, 2, 71), (5, 1, 74), (6, 1, 76), (7, 1, 78)],
    [(0, 3, 79), (3, 3, 78), (6, 2, 76)],
]
HOOK_END = [(0, 2, 79), (2, 2, 78), (4, 2, 76), (6, 2, 74)]
CHORUS = [
    [(0, 3, 74), (3, 3, 71), (6, 2, 74)], [(0, 3, 76), (3, 3, 73), (6, 2, 76)],
    [(0, 4, 78), (4, 2, 81), (6, 2, 78)], [(0, 3, 76), (3, 3, 74), (6, 2, 71)],
    [(0, 3, 74), (3, 3, 71), (6, 2, 74)], [(0, 3, 76), (3, 1, 78), (4, 2, 76), (6, 2, 73)],
    [(0, 6, 74), (6, 2, 69)], [(0, 1, 74), (1, 1, 76), (2, 2, 78), (4, 4, 81)],
    [(0, 3, 74), (3, 3, 71), (6, 2, 74)], [(0, 3, 76), (3, 3, 73), (6, 2, 76)],
    [(0, 4, 78), (4, 2, 81), (6, 2, 78)], [(0, 3, 76), (3, 3, 74), (6, 2, 71)],
    [(0, 3, 79), (3, 3, 78), (6, 2, 76)], [(0, 3, 78), (3, 3, 76), (6, 2, 74)],
    [(0, 6, 76), (6, 2, 73)], [(0, 2, 76), (2, 2, 78), (4, 2, 79), (6, 2, 81)],
]
ARPEGGIO = {"Bm": (59, 66, 71, 74, 71, 66, 74, 71), "G": (55, 62, 67, 71, 74, 71, 67, 62),
            "D": (62, 69, 74, 78, 74, 69, 78, 74), "A": (57, 64, 69, 73, 76, 73, 69, 64)}
SECTIONS = [  # name, chords one per bar
    ("Intro", ["D", "A", "Bm", "G"]),
    ("Hook", ["D", "A", "Bm", "G"] * 2),
    ("Verse", ["Bm", "Bm", "G", "G", "D", "D", "A", "A"] * 2),
    ("Build", ["Em", "Em", "G", "G", "A", "A", "A", "A"]),
    ("Chorus", ["G", "A", "D", "Bm", "G", "A", "D", "D", "G", "A", "D", "Bm", "Em", "G", "A", "A"]),
    ("Break", ["Bm", "G", "D", "A"] * 2),
    ("Finale", ["D", "A", "Bm", "G"] * 4),
]


class Part:
    """Notes for one section, grouped by channel."""
    def __init__(self):
        self.notes = {}

    def add(self, channel, bar, tick, length, key, velocity, loose=0):
        key += TRANSPOSE.get(channel, 0)
        shift = rng.randint(0, loose) if loose else 0
        velocity = max(1, min(127, int(velocity + rng.randint(-5, 5))))
        self.notes.setdefault(channel, []).append((bar * BAR + tick + shift, max(6, int(length)), key, velocity))

    def chord(self, bar, tick, length, name, velocity, sides="LR"):
        root = ROOT[name]
        for side in sides:
            for step, key in enumerate((root, root + 7, root + 12)):
                self.add("Guitar " + side, bar, tick + step, length, key, velocity, 3 if side == "R" else 1)

    def mute(self, bar, tick, name, velocity, sides="LR"):
        root = ROOT[name]
        for side in sides:
            for key in (root, root + 7):
                self.add("Guitar " + side, bar, tick, 17, key, velocity, 3 if side == "R" else 1)

    def lead(self, bar, melody, velocity=100, octave=True):
        for start, length, key in melody:
            ticks = length * E8 - 5
            self.add("Lead", bar, start * E8, ticks, key, velocity)
            if octave:
                self.add("Lead", bar, start * E8 + 1, ticks, key - 12, velocity - 6)

    def bass(self, bar, name, pattern="eighths", velocity=104):
        root = ROOT[name]
        low = root - 12 if root > 45 else root
        low = low if low >= 28 else low + 12
        if pattern == "eighths":
            for i in range(8):
                for layer in ("Bass", "Bass grit"):
                    self.add(layer, bar, i * E8, E8 - 6, low, velocity + (8 if i % 4 == 0 else 0))
        else:
            for layer in ("Bass", "Bass grit"):
                self.add(layer, bar, 0, BAR - 10, low, velocity)

    # ---- drums
    def beat(self, bar, kicks, top, accents=(2, 6)):
        for k in kicks:
            self.add("Kick", bar, k * E8, 40, 60, 112 if k == 0 else 102)
        for s in accents:
            self.add("Snare", bar, s * E8, 40, 60, 114)
        if top == "closed":
            for i in range(8):
                self.add("Hat closed", bar, i * E8, 30, 60, 104 if i % 2 == 0 else 78)
        elif top == "open":
            for i in range(0, 8, 2):
                self.add("Hat open", bar, i * E8, 60, 60, 108)
        elif top == "ride":
            for i in range(0, 8):
                self.add("Ride", bar, i * E8, 60, 60, 104 if i % 2 == 0 else 76)
        elif top == "crash":
            for i in range(0, 8, 2):
                self.add("Crash L" if i % 4 == 0 else "Crash R", bar, i * E8, 90, 60, 92 if i else 108)

    def crash(self, bar, tick=0, velocity=116):
        self.add("Crash L", bar, tick, 300, 60, velocity)
        self.add("Crash R", bar, tick, 300, 60, velocity - 14)

    def fill(self, bar, start=4):
        """Sixteenth roll down the toms from the given eighth to the end of the bar."""
        drums = ["Snare", "Snare", "Snare soft", "Snare", "Tom high", "Tom high", "Tom mid", "Tom low"]
        count = (8 - start) * 2
        for i in range(count):
            self.add(drums[int(i * len(drums) / count)], bar, start * E8 + i * S16, 30, 60, 96 + i * 3)
            if i % 4 == 0:
                self.add("Kick", bar, start * E8 + i * S16, 30, 60, 100)


def write(name, chords):
    p = Part()
    n = len(chords)
    for bar, c in enumerate(chords):
        last = bar == n - 1
        if name == "Intro":
            # One guitar states the riff, the band kicks the door in.
            for i in range(8):
                if i in (0, 3, 6):
                    p.chord(bar, i * E8, E8 * (2 if i != 3 else 2.6) - 8, c, 108, "L")
                else:
                    p.mute(bar, i * E8, c, 84, "L")
            if bar >= 2:
                for i in range(4):
                    p.add("Hat closed", bar, i * 2 * E8, 30, 60, 100)
            if last:
                p.fill(bar, 2)
        elif name in ("Hook", "Finale"):
            strums = (0, 1, 2, 3, 4, 5, 6, 7) if bar % 2 else (0, 1, 3, 4, 6, 7)
            for i in strums:
                p.chord(bar, i * E8, E8 - 4, c, 112 if i in (0, 3, 6) else 98)
            p.bass(bar, c)
            line = HOOK[bar % 4] if not (bar % 8 == 7) else HOOK_END
            p.lead(bar, line, 108)
            top = "open" if name == "Hook" or bar < 8 else "crash"
            if bar % 8 == 7:
                p.beat(bar, (0, 3), top, (2,))
                p.fill(bar)
            else:
                p.beat(bar, (0, 3, 4) if bar % 2 == 0 else (0, 1, 3, 5), top)
            if bar % 4 == 0:
                p.crash(bar)
        elif name == "Verse":
            for i in range(8):
                if i == 0 or (bar % 2 == 1 and i in (5, 6)):
                    p.chord(bar, i * E8, E8 - 6, c, 106)
                else:
                    p.mute(bar, i * E8, c, 92 if i % 2 == 0 else 80)
            p.bass(bar, c, velocity=98)
            if bar >= 8:
                for i, key in enumerate(ARPEGGIO[c]):
                    p.add("Clean", bar, i * E8, E8 * 1.8, key, 96 if i % 2 == 0 else 84)
            if last:
                p.beat(bar, (0, 3), "closed", (2,))
                p.fill(bar)
            else:
                p.beat(bar, (0, 3, 5) if bar % 2 == 0 else (0, 4, 5), "closed")
            if bar % 8 == 0:
                p.crash(bar)
        elif name == "Build":
            if bar < 4:
                p.chord(bar, 0, BAR - 12, c, 112)
                p.bass(bar, c)
                for i in range(8):
                    p.add("Tom low" if i % 4 else "Tom mid", bar, i * E8, 40, 60, 96 + (10 if i % 4 == 0 else 0))
                p.add("Snare", bar, 4 * E8, 40, 60, 114)
                p.add("Kick", bar, 0, 40, 60, 112)
                if bar % 2 == 0:
                    p.crash(bar)
            elif not last:
                for i in range(8):
                    p.mute(bar, i * E8, c, 80 + (bar - 4) * 10 + i)
                p.bass(bar, c, velocity=88 + (bar - 4) * 8)
                step = E8 if bar < 6 else S16
                for i in range(BAR // step):
                    p.add("Snare soft" if bar < 6 else "Snare", bar, i * step, 30, 60, 62 + (bar - 4) * 14 + i * 2)
                for i in range(0, 8, 2):
                    p.add("Kick", bar, i * E8, 40, 60, 100)
            else:
                # Two hits, then silence before the chorus lands.
                for tick in (0, 3 * E8):
                    p.chord(bar, tick, E8 * 1.6, c, 118)
                    for layer in ("Bass", "Bass grit"):
                        p.add(layer, bar, tick, E8 * 1.6, ROOT[c] - 12, 110)
                    p.add("Kick", bar, tick, 40, 60, 116)
                    p.add("Snare", bar, tick, 40, 60, 112)
                    p.crash(bar, tick, 104)
                for i in range(4):
                    p.add("Snare", bar, 6 * E8 + i * S16, 30, 60, 98 + i * 7)
        elif name == "Chorus":
            for i in (0, 2, 3, 4, 6, 7):
                p.chord(bar, i * E8, E8 * (2 if i in (0, 4) else 1) - 4, c, 114 if i in (0, 4) else 100)
            p.bass(bar, c, velocity=108)
            p.lead(bar, CHORUS[bar], 112)
            if bar % 8 == 7:
                p.beat(bar, (0, 3), "crash", (2,))
                p.fill(bar)
            else:
                p.beat(bar, (0, 3, 4) if bar % 2 == 0 else (0, 3, 4, 7), "crash")
            if bar % 4 == 0:
                p.crash(bar)
        elif name == "Break":
            if bar < 6:
                p.chord(bar, 0, BAR - 14, c, 104)
                p.bass(bar, c, "long")
                for i, key in enumerate(ARPEGGIO[c]):
                    p.add("Clean", bar, i * E8, E8 * 2, key, 102 if i % 2 == 0 else 90)
                p.beat(bar, (0, 3), "ride", (4,))
                if bar % 4 == 0:
                    p.crash(bar)
            else:
                for i in range(8):
                    p.mute(bar, i * E8, c, 88 + (bar - 6) * 12 + i)
                p.bass(bar, c, velocity=94 + (bar - 6) * 10)
                if bar == 6:
                    for i in range(8):
                        p.add("Snare soft", bar, i * E8, 30, 60, 74 + i * 4)
                else:
                    p.fill(bar, 0)
                for i in range(0, 8, 2):
                    p.add("Kick", bar, i * E8, 40, 60, 102)
    return p


# ---------------------------------------------------------------- FL Studio file format
def parse(path):
    data = open(path, "rb").read()
    size = struct.unpack("<I", data[4:8])[0]
    head, p, events = data[8:8 + size], 8 + size + 8, []
    while p < len(data):
        code = data[p]
        p += 1
        if code < 64:
            value, p = data[p], p + 1
        elif code < 128:
            value, p = struct.unpack_from("<H", data, p)[0], p + 2
        elif code == 172:   # the one event with a three-byte value
            value, p = data[p:p + 3], p + 3
        elif code < 192:
            value, p = struct.unpack_from("<I", data, p)[0], p + 4
        else:
            length = shift = 0
            while True:
                byte = data[p]
                p += 1
                length |= (byte & 127) << shift
                shift += 7
                if byte < 128:
                    break
            value, p = data[p:p + length], p + length
        events.append((code, value))
    return head, events


def save(path, head, events):
    out = bytearray()
    for code, value in events:
        out.append(code)
        if code < 64:
            out.append(value)
        elif code < 128:
            out += struct.pack("<H", value)
        elif code == 172:
            out += value
        elif code < 192:
            out += struct.pack("<I", value)
        else:
            length = len(value)
            while True:
                out.append((length & 127) | (128 if length > 127 else 0))
                length >>= 7
                if not length:
                    break
            out += value
    with open(path, "wb") as f:
        f.write(b"FLhd" + struct.pack("<I", len(head)) + head + b"FLdt" + struct.pack("<I", len(out)) + out)


def text(s):
    return (s + "\0").encode("utf-16-le")


def preset(path):
    """Plugin name, wrapper settings and state from one of FL's preset files."""
    _, events = parse(os.path.join(FL_DATA, path))
    version = next(v for c, v in events if c == 199).rstrip(b"\0").decode()
    raw = next(v for c, v in events if c == 201)
    name = raw.decode("utf-16-le").rstrip("\0") if len(raw) > 3 and raw[1] == 0 else raw.rstrip(b"\0").decode()
    state = next((v for c, v in events if c == 213), b"")
    wrapper = bytearray(next(v for c, v in events if c == 212))
    wrapper[16] &= 0xFE   # start with the plugin's window closed
    return name, bytes(wrapper), state, version


def channel_events(template, index, name, spec):
    kind, sound, track, pan, volume = spec
    plugin = preset(sound) if kind == "fst" else None
    events = []
    for code, value in template:
        if code == 64:
            value = index
        elif code == 203:
            value = text(name)
        elif code == 104:
            value = track
        elif code == 219:
            value = struct.pack("<II", int(6400 + pan * 6400), int(volume * 12800)) + value[8:]
        elif plugin and code == 21:
            value = 2
        elif plugin and code == 201:
            value = text(plugin[0])
        elif plugin and code == 212:
            value = plugin[1]
        events.append((code, value))
        if code == 20 and not plugin:   # the empty template has no sample, so its path goes here
            events.append((196, text("%FLStudioFactoryData%\\Data\\" + sound)))
        if plugin and code == 41:
            events.append((213, plugin[2]))
    return events


def main():
    head, events = parse(os.path.join(FL_DATA, SHELL))
    first = next(i for i, e in enumerate(events) if e[0] == 64)
    arrange = next(i for i, e in enumerate(events) if e[0] == 99)
    second = next((i for i in range(first + 1, arrange) if events[i][0] == 64), arrange)
    sampler, start, rest = events[first:second], events[:first], events[arrange:]
    start = [(156, TEMPO * 1000) if c == 156 else (c, text(TITLE)) if c == 194 else (c, v) for c, v in start]

    # Mark the file as FL 25.2.5, whose timeline layout is written below, and drop the one newer event.
    versions = {199: b"25.2.5.5319\0", 159: 5319, 192: text("FL Studio 25.2.5.5319.5319"), 169: 7}
    start = [(c, versions.get(c, v)) for c, v in start]
    sampler = [(c, v) for c, v in sampler if c != 251]

    names = list(CHANNELS)
    patterns, clips, where = [], [], 0
    groups = {"Drums": names[:11], "Bass": ["Bass", "Bass grit"], "Guitars": ["Guitar L", "Guitar R"], "Lead": ["Lead"], "Clean": ["Clean"]}
    colours = {"Drums": 0x3C5AFF, "Bass": 0xC8782E, "Guitars": 0x1C4AFF, "Lead": 0x1FD2FF, "Clean": 0xB6C42E}
    for section, chords in SECTIONS:
        part = write(section, chords)
        for row, (group, members) in enumerate(groups.items()):
            notes = sorted((pos, names.index(m), length, key, vel) for m in members for pos, length, key, vel in part.notes.get(m, []))
            if notes:
                patterns.append((f"{section} - {group}", notes, colours[group]))
                clips.append((where, len(patterns), len(chords) * BAR, row))
        where += len(chords) * BAR

    body = []
    for number, (_, notes, _) in enumerate(patterns, 1):
        body.append((65, number))
        body.append((224, b"".join(struct.pack("<IHHIHHBBBBBBBB", pos, 0x4000, ch, length, key, 0, 0x78, 0, 64, 0, 64, vel, 128, 128)
                                   for pos, ch, length, key, vel in notes)))
    for number, (name, _, colour) in enumerate(patterns, 1):
        body += [(65, number), (193, text(name)), (150, colour), (157, 0xFFFFFFFF), (158, 0xFFFFFFFF), (164, 0)]
    for index, name in enumerate(names):
        body += channel_events(sampler, index, name, CHANNELS[name])

    playlist = b"".join(
        struct.pack("<IHHIHHHBBBBBBII I", pos, 0x5000, 0x5000 + number, length, 499 - row, 0, 0x78, 0x40, 0, 0x40, 0x64, 0x80, 0x80, 0, length, i + 1)
        + bytes(28) + struct.pack("<d", 1.0) + bytes(8)
        for i, (pos, number, length, row) in enumerate(sorted(clips)))
    assert len(playlist) == 80 * len(clips), len(playlist) / len(clips)
    rest = [(c, playlist) if c == 233 else (c, v) for c, v in rest]
    rest = mixer(rest)
    head = head[:2] + struct.pack("<H", len(names)) + head[4:]
    save(OUT, head, start + body + rest)
    bars = where // BAR
    print(f"[Song] {OUT}: {bars} bars, {bars * 4 * 60 / TEMPO:.2f} s, {len(patterns)} patterns, {sum(len(p[1]) for p in patterns)} notes")


def mixer(events):
    """Names each mixer track, loads its effects, and sets volume and pan."""
    out, track, slot, skipping = [], -1, 0, False
    loaded = set()
    for code, value in events:
        if code == 236:
            track += 1
            out.append((code, value))
            if track in MIXER:
                out.append((204, text(MIXER[track][0])))
            continue
        if track in MIXER and code in (201, 212, 155, 128, 41, 213):
            continue   # drop the template's own master effect
        if track in MIXER and code == 98:
            effects = MIXER[track][3]
            if value < len(effects):
                name, wrapper, state, _ = preset(effects[value])
                wrapper = struct.pack("<II", track, value) + wrapper[8:]
                out += [(201, text(name)), (212, wrapper), (155, 0), (128, 6972764), (41, 0), (213, state)]
                loaded.add((track, value))
        if code == 225:
            value = mixer_levels(value)
        out.append((code, value))
    return out


def mixer_levels(data):
    data = bytearray(data)
    found = 0
    for p in range(0, len(data) - 11, 12):
        ident, place = data[p + 4], struct.unpack_from("<H", data, p + 6)[0]
        track = (place - 0x7000) >> 6
        if track not in MIXER:
            continue
        _, volume, pan, effects = MIXER[track]
        if ident == 192:
            struct.pack_into("<i", data, p + 8, int(volume * 12800))
            found += 1
        elif ident == 193:
            struct.pack_into("<i", data, p + 8, int(pan * 6400))
    print("[Song] mixer volumes set:", found)
    return bytes(data)


if __name__ == "__main__":
    main()
