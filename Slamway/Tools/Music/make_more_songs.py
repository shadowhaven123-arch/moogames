"""Writes three more Slamway race songs and the menu track as editable FL Studio projects, beside "Guardrail Kiss".
Original instrumentals. Uses only sounds that ship with FL Studio, and make_song.py's file writer.

    Hubcap Halo             200 BPM, E major    skate-punk
    Passenger Side Summer   160 BPM, F major    palm mutes and a wide chorus
    Blackout Overpass       175 BPM, F# minor   dark, galloping night drive
    Neon Idle               120 BPM, A minor    MENU TRACK: synths and drum machine

Run with any Python 3, for example the one inside Blender:
"C:/Program Files/Blender Foundation/Blender 5.3/5.3/python/bin/python.exe" Tools/Music/make_more_songs.py
This overwrites the .flp files, so skip it once you have edited them in FL Studio.
Then run export_more_loops.py to turn them into game loops."""
import os
import random
import struct

import make_song as ms

HERE = os.path.dirname(os.path.abspath(__file__))
BAR, S16, E8 = ms.BAR, ms.S16, ms.E8
FX, AMP, BRITISH, CLEANUP = ms.FX, ms.AMP, ms.BRITISH, ms.CLEANUP
PACK = r"Patches\Packs\%s"
SYNTH = r"Patches\Plugin presets\Generators\%s.fst"
INST = r"Patches\Packs\Instruments\%s.fst"
DRUMS = ["Kick", "Snare", "Snare soft", "Hat closed", "Hat open", "Ride", "Crash L", "Crash R", "Tom high", "Tom mid", "Tom low"]
PITCH = {"C": 0, "C#": 1, "D": 2, "D#": 3, "E": 4, "E#": 5, "F": 5, "F#": 6, "G": 7, "G#": 8, "A": 9, "Bb": 10, "B": 11}


def note(name):
    return PITCH[name[:-1]] + 12 * (int(name[-1]) + 1)


def tune(line):
    """'E5/3 r/1 B4/4' -> (start, length, key) in eighths. Every bar must add up to eight."""
    at, out = 0, []
    for word in line.split():
        name, length = word.split("/")
        if name != "r":
            out.append((at, int(length), note(name)))
        at += int(length)
    assert at == 8, line
    return out


def runs(pattern):
    """Sixteen-step pattern -> (step, length, symbol); '-' holds the previous hit, '.' is a rest."""
    assert len(pattern) == 16, pattern
    for i, c in enumerate(pattern):
        if c not in ".-":
            end = i + 1
            while end < 16 and pattern[end] == "-":
                end += 1
            yield i, end - i, c


class Band(ms.Part):
    """One section. Guitars, bass and drums are played from sixteen-step patterns."""
    def __init__(self, song):
        super().__init__()
        self.song = song

    def triad(self, chord, low):
        """Chord tones from `low` upwards, over two octaves."""
        root = self.song["roots"][chord] % 12
        third = 3 if chord.endswith("m") else 4
        tones = {(root + s) % 12 for s in (0, third, 7)}
        return [k for k in range(low, low + 25) if k % 12 in tones]

    def gtr(self, bar, chord, pattern, sides="LR", level=100):
        """X accented chord, x chord, m palm mute, o octave."""
        root = self.song["roots"][chord]
        for step, length, c in runs(pattern):
            keys = {"m": (0, 7), "o": (0, 12)}.get(c, (0, 7, 12))
            ticks = 17 if c == "m" else length * S16 - 5
            for side in sides:
                for i, k in enumerate(keys):
                    slide = i if c in "Xx" else 0
                    self.add("Guitar " + side, bar, step * S16 + slide, ticks, root + k,
                             level + {"X": 12, "x": 0, "o": 4, "m": -14 if step % 4 else -6}[c], 3 if side == "R" else 1)

    def low(self, bar, chord, pattern, level=102):
        """Bass: x root, o octave up, 5 fifth up."""
        root = self.song["roots"][chord]
        root = root - 12 if root > 46 else root
        for step, length, c in runs(pattern):
            for layer in ("Bass", "Bass grit"):
                self.add(layer, bar, step * S16, length * S16 - 5, root + {"x": 0, "o": 12, "5": 7}[c], level + (8 if step == 0 else 0))

    def hits(self, bar, channel, pattern, level=104):
        """X accent, x normal, g ghost."""
        for step, length, c in runs(pattern):
            self.add(channel, bar, step * S16, max(30, length * S16 - 4), 60, level + {"X": 10, "x": 0, "g": -30}[c])

    def kit(self, bar, kick, snare, top=None, cymbal="Hat closed", level=100):
        self.hits(bar, "Kick", kick, 106)
        self.hits(bar, "Snare", snare, 112)
        if top and cymbal == "Crash":
            for step, _, c in runs(top):
                self.add("Crash L" if step % 8 == 0 else "Crash R", bar, step * S16, 90, 60, 90 if step else 104)
        elif top:
            self.hits(bar, cymbal, top, level)

    def tune(self, bar, line, level=108, chord=None, octave=True):
        """The melody; with a chord, a second guitar harmonises on the chord tone below."""
        for start, length, key in tune(line):
            ticks = length * E8 - 5
            self.add("Lead", bar, start * E8, ticks, key, level)
            if octave:
                self.add("Lead", bar, start * E8 + 1, ticks, key - 12, level - 6)
            if chord:
                below = [k for k in self.triad(chord, key - 12) if 3 <= key - k <= 9]
                self.add("Harmony", bar, start * E8 + 2, ticks, below[-1], level - 4)

    def picked(self, bar, chord, order, low=57, step=E8, level=96, channel="Clean", hold=2):
        tones = self.triad(chord, low)
        for i, n in enumerate(order):
            if n != ".":
                self.add(channel, bar, i * step, step * hold - 4, tones[int(n)], level - (10 if i % 2 else 0))

    def pad(self, bar, chord, channel, low=54, level=92, bars=1):
        for k in self.triad(chord, low)[:4]:
            self.add(channel, bar, 0, bars * BAR - 6, k, level)

    def roll(self, bar, pattern, level=98):
        """Fill: s snare, h/m/l toms, k kick, c both crashes; one symbol per sixteenth."""
        names = {"s": "Snare", "h": "Tom high", "m": "Tom mid", "l": "Tom low", "k": "Kick"}
        for i, c in enumerate(pattern):
            if c == "c":
                self.crash(bar, i * S16, 110)
                self.add("Kick", bar, i * S16, 40, 60, 112)
            elif c in names:
                self.add(names[c], bar, i * S16, 30, 60, level + i)
                if i % 4 == 0 and c != "k":
                    self.add("Kick", bar, i * S16, 30, 60, 100)


# ================================================================ Hubcap Halo
HALO_RIFF = ["E5/1 B4/1 G#5/1 B4/1 F#5/1 E5/1 B4/2", "E5/1 B4/1 G#5/1 A5/1 G#5/1 F#5/1 E5/2",
             "C#5/1 A4/1 E5/1 A4/1 F#5/1 E5/1 C#5/2", "C#5/1 E5/1 F#5/1 E5/1 A5/2 G#5/2",
             "G#5/1 E5/1 C#5/1 E5/1 G#5/1 F#5/1 E5/2", "E5/1 F#5/1 G#5/1 B5/1 G#5/2 E5/2",
             "F#5/1 D#5/1 B4/1 D#5/1 F#5/1 G#5/1 F#5/2", "A5/1 G#5/1 F#5/1 D#5/1 F#5/4"]
HALO_CHORUS = ["G#5/3 F#5/1 E5/4", "F#5/3 E5/1 D#5/4", "C#5/2 F#5/2 A5/4", "G#5/2 E5/4 C#5/2",
               "E5/2 G#5/2 B5/4", "A5/2 G#5/2 F#5/4", "E5/3 F#5/3 E5/2", "C#5/2 E5/2 F#5/2 A5/2",
               "G#5/3 F#5/1 E5/4", "F#5/3 E5/1 D#5/4", "C#5/2 F#5/2 A5/4", "A5/4 G#5/2 E5/2",
               "E5/2 G#5/4 E5/2", "D#5/2 F#5/4 D#5/2", "C#5/2 E5/2 A5/2 G#5/2", "F#5/4 D#5/2 B4/2"]


def halo(p, name, bar, chord, last):
    if name == "Intro":                       # half-time stabs, wide open
        p.gtr(bar, chord, ["X-----X-----X---", "X-------mmmmmmmm", "X-----X-----X---", "X-X-X-X-x-x-x-x-"][bar], level=106)
        p.low(bar, chord, ["x-----x-----x---", "x-------x-x-x-x-", "x-----x-----x---", "x-x-x-x-x-x-x-x-"][bar])
        p.tune(bar, ["B4/3 B4/3 C#5/2", "B4/8", "C#5/3 C#5/3 E5/2", "D#5/2 F#5/2 A5/2 F#5/2"][bar], 100)
        if last:
            p.roll(bar, "s.s.s.s.sssshmll", 96)
        else:
            p.kit(bar, "x-----x-----x---", "........X-------", "x---x---x---x---", "Hat open")
        if bar % 2 == 0:
            p.crash(bar)
    elif name in ("Riff", "Riff 2"):          # flat-out skate beat, one snare every other eighth
        p.gtr(bar, chord, "X-x-x-x-X-x-x-x-" if bar % 2 == 0 else "X-x-X-x-x-X-x-x-", level=98)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if bar % 4 != 3 else "x-x-x-x-o-o-5-5-")
        p.tune(bar, HALO_RIFF[bar], 108, chord if name == "Riff 2" else None)
        if last:
            p.kit(bar, "x---x---........", "..x...x.........")
            p.roll(bar, "........sshhmmll")
        else:
            p.kit(bar, "x---x---x---x---" if bar % 2 == 0 else "x---x---x-x-x---", "..x...x...x...x.", "x---x---x---x---",
                  "Hat open" if name == "Riff" else "Ride", 106)
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Verse":
        p.gtr(bar, chord, "X-m-m-m-m-m-m-m-" if bar % 2 == 0 else "m-m-m-X-m-m-X-m-", level=100)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-", 98)
        if bar >= 8:                          # answering phrases in the second half
            p.picked(bar, chord, "03254302" if bar % 2 == 0 else "42350243", 59, level=98)
        if last:
            p.roll(bar, "k.s.k.s.ss.sshml")
        elif bar < 8:
            p.kit(bar, "x-----x-x-------" if bar % 2 == 0 else "x-x---x-x-----x-", "....X-......X-..", "x-x-x-x-x-x-x-x-", level=92)
        else:
            p.kit(bar, "x---x---x---x---", "..x...x...x...x.", "x---x---x---x---", level=104)
        if bar % 8 == 0:
            p.crash(bar)
    elif name == "Lift":
        p.gtr(bar, chord, ["X-------x-x-x-x-", "X-x-x-x-x-x-x-x-", "X---X---X---X---", "X-..X-..X......."][bar], level=104)
        p.low(bar, chord, ["x-------x-x-x-x-", "x-x-x-x-x-x-x-x-", "x---x---x---x---", "x-..x-..x......."][bar])
        if last:                              # three hits, a gap, then the chorus
            p.roll(bar, "c...c...c...ssss", 104)
        else:
            p.kit(bar, "x---x---x---x---", ["....X-......X-..", "....X-......X-..", "x-x-x-x-xxxxxxxx"][bar], "x---x---x---x---", "Hat open")
    elif name in ("Chorus", "Finale"):
        p.gtr(bar, chord, "X---x-x-X---x-x-" if bar % 2 == 0 else "X---x-X---x-x-x-", level=102)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-", 106)
        p.tune(bar, HALO_CHORUS[bar], 112, chord if name == "Finale" else None)
        if bar % 8 == 7:
            p.kit(bar, "x---x---........", "....x...........")
            p.roll(bar, "........sssshhml" if bar == 7 else "........s.ss.sml")
        elif name == "Chorus" or bar < 8:
            p.kit(bar, "x-----x-x-------" if bar % 2 == 0 else "x-----x-x---x-x-", "....X-......X-..", "x---x---x---x---", "Crash")
        else:                                 # last eight bars go back to double time
            p.kit(bar, "x---x---x---x---", "..x...x...x...x.", "x---x---x---x---", "Crash")
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Bridge":
        if bar < 8:                           # half-time, clean guitar on top
            p.gtr(bar, chord, "X---------------" if bar < 4 else "X-------x-------", level=100)
            p.low(bar, chord, "x-------------x-" if bar % 2 == 0 else "x-------5---o---")
            p.picked(bar, chord, "02435342", 57, level=102)
            p.kit(bar, "x---------x-----" if bar % 2 == 0 else "x-----x---x-----", "........X-------", "x---x---x---x---", "Ride")
            if bar % 4 == 0:
                p.crash(bar)
        else:                                 # build on one chord
            p.gtr(bar, chord, "m-m-m-m-m-m-m-m-" if bar < 11 else "X-X-X-X-X-X-X-X-", level=88 + (bar - 8) * 8)
            p.low(bar, chord, "x-x-x-x-x-x-x-x-", 86 + (bar - 8) * 7)
            p.hits(bar, "Kick", "x---x---x---x---", 100)
            if bar < 11:
                p.hits(bar, "Snare soft", ["x---x---x---x---", "x-x-x-x-x-x-x-x-", "xxxxxxxxxxxxxxxx"][bar - 8], 84 + (bar - 8) * 8)
            else:
                p.roll(bar, "sssshhhhmmmmssss", 98)


# ================================================================ Passenger Side Summer
SUMMER_RIFF = ["F5/3 C5/3 A4/2", "E5/3 C5/3 A4/2", "D5/3 F5/3 G5/2", "E5/4 C5/2 D5/2",
               "F5/3 G5/3 A5/2", "G5/3 E5/3 C5/2", "D5/2 F5/2 Bb5/4", "A5/1 G5/3 E5/4"]
SUMMER_CHORUS = ["A4/2 C5/2 F5/4", "E5/2 F5/2 G5/2 A5/2", "A5/2 G5/2 F5/4", "D5/2 F5/6",
                 "A5/4 G5/2 F5/2", "F5/2 E5/2 D5/4", "E5/3 D5/1 C5/4", "C5/2 D5/2 E5/2 G5/2",
                 "A5/4 F5/2 C5/2", "F5/2 G5/2 A5/2 C6/2", "Bb5/4 A5/2 G5/2", "F5/2 D5/2 F5/4",
                 "G5/2 A5/2 Bb5/4", "A5/2 F5/2 D5/4", "E5/2 G5/4 E5/2", "G5/6 E5/2"]
SUMMER_ANSWER = {3: "r/4 A4/1 C5/1 D5/2", 7: "r/2 G4/2 C5/2 E5/2", 9: "r/4 F5/2 E5/2", 11: "C5/2 E5/2 G5/4"}


def summer(p, name, bar, chord, last):
    if name == "Intro":                       # one muted guitar and a bell-like clean line
        p.gtr(bar, chord, "X-m-m-m-m-m-X-m-" if bar % 2 == 0 else "m-m-X-m-m-m-m-m-", "L", 100)
        p.picked(bar, chord, "3.42.3.2" if bar % 2 == 0 else "4.32.4.5", 60, level=106)
        p.hits(bar, "Kick", "x-------x-------", 98)
        if bar >= 2:
            p.low(bar, chord, "x-x-x-x-x-x-x-x-", 92)
            p.hits(bar, "Hat closed", "x---x---x---x---", 98)
        if last:
            p.roll(bar, "........s.s.sshl")
    elif name == "Riff":
        p.gtr(bar, chord, "X-----X-----X---" if bar % 4 != 3 else "X-----X-x-x-x-x-", level=108)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if bar % 2 == 0 else "x-x-x-x-x-x-5-5-")
        p.tune(bar, SUMMER_RIFF[bar], 108)
        if last:
            p.kit(bar, "x-----x-........", "....X-..........", "x---x-..........", "Hat open")
            p.roll(bar, "........ssshhmll")
        else:                                 # kick locks to the guitar's 3-3-2
            p.kit(bar, "x-----x-----x---", "....X-......X-..", "x---x---x---x---", "Hat open", 104)
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Verse":
        if bar < 8:
            p.gtr(bar, chord, "m-m-m-m-m-m-m-m-" if bar % 2 == 0 else "m-m-m-m-X---m-m-", level=100)
            p.picked(bar, chord, "0.2.3.2." if bar % 2 == 0 else "0.3.2.4.", 57, level=92)
            p.kit(bar, "x-------x-x-----" if bar % 2 == 0 else "x-----x---x-----", "....X-......X-.g", "x-x-x-x-x-x-x-x-", level=92)
        else:
            p.gtr(bar, chord, "X-m-m-X-m-m-X-m-", level=102)
            p.picked(bar, chord, "02342354", 57, level=100)
            p.pad(bar, chord, "Piano", 60, 88)
            p.kit(bar, "x-----x---x---x-", "....X-......X-..", "x---x---x---x---", "Hat open", 98)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if bar % 4 != 3 else "x-x-x-x-o---5---", 96)
        if bar in SUMMER_ANSWER:
            p.tune(bar, SUMMER_ANSWER[bar], 92, octave=False)
        if bar in (0, 8):
            p.crash(bar)
    elif name == "Climb":                     # held chords over toms, then a held breath
        p.gtr(bar, chord, "X---------------" if not last else "X-----X---......", level=108)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if not last else "x-----x---......", 104)
        p.pad(bar, chord, "Piano", 60, 98)
        p.crash(bar, 0, 100)
        if last:
            p.roll(bar, "c.....c.....ssss", 102)
        else:
            p.hits(bar, "Kick", "x---x---x---x---")
            p.hits(bar, "Tom low", "X-x-x-X-x-x-X-x-", 96)
            p.hits(bar, "Tom mid", "............x-x-", 94)
            p.hits(bar, "Snare", "....x-......x-..", 104)
    elif name in ("Chorus", "Finale"):
        line = SUMMER_CHORUS[bar + 4 if name == "Finale" and bar >= 8 else bar]
        p.gtr(bar, chord, "X-----x-x---x-x-" if bar % 2 == 0 else "X---x---X-x-x-x-", level=106)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if bar % 4 != 3 else "x-x-x-x-5-5-o-o-", 106)
        p.tune(bar, line, 112, chord if name == "Finale" or bar >= 8 else None)
        for k in p.triad(chord, 65)[:3]:
            for beat in range(4):
                p.add("Piano", bar, beat * 96, 86, k, 96)
        if bar == 7 or last:
            p.kit(bar, "x-----x-........", "....X-..........", "x---x-..........", "Crash")
            p.roll(bar, "........s.shhmll" if bar == 7 else "........sssshmll")
        else:
            p.kit(bar, "x-----x-x-------" if bar % 2 == 0 else "x-x---x-x-----x-", "....X-......X-..", "x---x---x---x---", "Crash")
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Bridge":                    # half-time: piano leads, guitars ring
        tones = {0: "F5/3 D5/3 C5/2", 1: "Bb4/6 C5/2", 2: "A4/3 C5/3 F5/2", 3: "E5/2 F5/6",
                 4: "G5/3 F5/3 D5/2", 5: "Bb4/4 D5/4"}
        if bar < 6:
            for start, length, key in tune(tones[bar]):
                p.add("Piano", bar, start * E8, length * E8 - 4, key, 112)
                p.add("Piano", bar, start * E8, length * E8 - 4, key + 12, 98)
            p.pad(bar, chord, "Piano", 53, 86)
            p.picked(bar, chord, "02342343", 57, level=94)
            p.low(bar, chord, "x---------------" if bar % 2 == 0 else "x-------5-------")
            if bar >= 2:
                p.gtr(bar, chord, "X---------------", level=96)
            p.kit(bar, "x---------x-----" if bar % 2 == 0 else "x-----x---x-----", "........X-------", "x---x---x---x---", "Ride", 96)
            if bar % 4 == 0:
                p.crash(bar)
        else:
            p.gtr(bar, chord, "m-m-m-m-m-m-m-m-" if bar == 6 else "X-X-X-X-X-X-X-X-", level=100 + (bar - 6) * 6)
            p.low(bar, chord, "x-x-x-x-x-x-x-x-", 100)
            p.pad(bar, chord, "Piano", 60, 96)
            p.hits(bar, "Kick", "x---x---x---x---")
            if bar == 6:
                p.hits(bar, "Snare soft", "x-x-x-x-x-x-x-x-", 92)
            else:
                p.roll(bar, "ssssssssssshhmml", 94)


# ================================================================ Blackout Overpass
NIGHT_RIFF = ["F#5/3 E5/1 C#5/2 A4/2", "B4/2 C#5/2 E5/2 C#5/2", "D5/3 C#5/1 A4/2 F#4/2", "E#5/3 G#5/1 E#5/2 C#5/2",
              "F#5/3 E5/1 C#5/2 A4/2", "A5/2 G#5/2 F#5/2 E5/2", "D5/2 F#5/2 A5/4", "G#5/3 E#5/1 C#5/4"]
NIGHT_CHORUS = ["C#5/4 F#5/4", "E5/3 C#5/3 A4/2", "B4/2 E5/2 G#5/4", "F#5/3 D5/3 B4/2",
                "C#5/2 F#5/2 A5/4", "G#5/2 E5/4 C#5/2", "F#5/4 A5/2 F#5/2", "G#5/4 E#5/4",
                "C#5/4 F#5/4", "E5/2 A5/4 G#5/2", "B5/4 G#5/2 E5/2", "F#5/2 B5/2 F#5/2 D5/2",
                "F#5/3 E5/1 D5/4", "D5/2 F#5/2 B5/4", "G#5/6 F#5/2", "E#5/2 G#5/2 C#6/4"]
NIGHT_BRIDGE = ["B4/6 D5/2", "G5/6 F#5/2", "C#5/8", "r/4 A4/2 C#5/2", "D5/6 G5/2", "B5/4 A5/2 G5/2", "F#5/8", "r/4 E5/2 C#5/2"]
GALLOP = "X-mmm-mmX-mmm-mm"


def night(p, name, bar, chord, last):
    if name == "Intro":
        p.pad(bar, chord, "Strings", 54, 84 + bar * 2)
        p.gtr(bar, chord, "m-m-m-m-m-m-m-m-" if bar % 2 == 0 else "m-m-m-m-m-X-m-X-", "L" if bar < 4 else "LR", 98)
        p.hits(bar, "Kick", "x---x---x---x---", 96)
        if bar >= 4:
            p.low(bar, chord, "x-x-x-x-x-x-x-x-", 96)
            p.hits(bar, "Tom low", "X-----x---X---x-", 84)
            p.hits(bar, "Hat closed", "..x...x...x...x.", 98)
        if bar == 4:
            p.crash(bar, 0, 96)
        if last:
            p.roll(bar, "........ssssllll", 84)
    elif name in ("Riff", "Finale"):          # gallop guitars, matching kicks
        p.gtr(bar, chord, GALLOP if bar % 4 != 3 else "X-mmX-mmX-X-X-X-", level=102)
        p.low(bar, chord, "x-xxx-xxx-xxx-xx" if bar % 4 != 3 else "x-xxx-xxx-x-x-x-")
        p.tune(bar, NIGHT_RIFF[bar], 110, chord if name == "Finale" else None)
        p.pad(bar, chord, "Strings", 54, 104 if name == "Riff" else 112)
        if last:
            p.kit(bar, "x--xx...........", "....X-..........")
            p.roll(bar, "......sshhmmllss")
        else:
            p.kit(bar, "x--x..x-x--x..x-", "....X-......X-..", "x---x---x---x---", "Hat open" if name == "Riff" else "Crash", 104)
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Verse":                     # bass and toms carry it; guitars stab
        p.low(bar, chord, "x-x-x-x-x-x-x-x-" if bar % 2 == 0 else "x-x-o-x-x-x-5-o-", 104)
        p.picked(bar, chord, "0243.342" if bar % 2 == 0 else "0324.243", 54, level=100)
        if bar < 8:
            p.gtr(bar, chord, "X---............" if bar % 2 == 0 else "..........X-X---", level=98)
            p.kit(bar, "x---x---x---x---", "............X-..", "..x...x...x...x.", "Hat open", 90)
            p.hits(bar, "Tom low", "......x-......x-", 92)
        else:
            p.gtr(bar, chord, "m-m-m-m-m-m-X-m-" if bar % 2 == 0 else "m-m-X-m-m-m-X-X-", level=98)
            p.kit(bar, "x---x---x---x---", "....X-......X-..", "x-x-x-x-x-x-x-x-", level=94)
            p.pad(bar, chord, "Strings", 54, 100)
        if last:
            p.roll(bar, "..............ss", 98)
        if bar % 8 == 0:
            p.crash(bar)
    elif name == "Rise":
        p.gtr(bar, chord, ["X---------------", "X---------------", "X-X-X-X-X-X-X-X-", "X-..X-..X-X-...."][bar], level=106)
        p.low(bar, chord, ["x-x-x-x-x-x-x-x-", "x-x-x-x-x-x-x-x-", "x-x-x-x-x-x-x-x-", "x-..x-..x-x-...."][bar])
        p.pad(bar, chord, "Strings", 57, 100 + bar * 4)
        if last:
            p.roll(bar, "c...c...c.k.ssss", 104)
        else:
            p.hits(bar, "Kick", "x---x---x---x---")
            p.hits(bar, "Snare", ["....X-......X-..", "....X-......X-xx", "x-x-x-x-xxxxxxxx"][bar], 104)
            p.hits(bar, "Tom low", "x-x-x-x-x-x-x-x-", 88)
            p.crash(bar, 0, 102)
    elif name == "Chorus":
        p.gtr(bar, chord, "X-----X-x-x-X---" if bar % 2 == 0 else "X-----X-X-x-x-x-", level=106)
        p.low(bar, chord, "x-x-x-x-x-x-x-x-", 108)
        p.tune(bar, NIGHT_CHORUS[bar], 112, chord if bar >= 8 else None)
        p.pad(bar, chord, "Strings", 57, 102)
        if bar % 8 == 7:
            p.kit(bar, "x-----x-........", "....X-..........", "x---x-..........", "Crash")
            p.roll(bar, "........ssllssll" if bar == 7 else "........hhmmllss")
        else:
            p.kit(bar, "x-----x-x-x-----" if bar % 2 == 0 else "x---..x-x-..x-xx", "....X-......X-..", "x---x---x---x---", "Crash")
        if bar % 4 == 0:
            p.crash(bar)
    elif name == "Bridge":
        if bar < 8:                           # half-time over the flat second
            p.gtr(bar, chord, "X-------X-----mm" if bar % 2 == 0 else "X-------m-m-m-mm", level=106)
            p.low(bar, chord, "x-------x-----xx" if bar % 2 == 0 else "x-------x-x-x-xx")
            p.tune(bar, NIGHT_BRIDGE[bar], 98)
            p.pad(bar, chord, "Choir", 54, 104)
            p.kit(bar, "x-----x-------xx" if bar % 2 == 0 else "x---------x---x-", "........X-------", "x---x---x---x---", "Ride", 98)
            if bar % 2 == 0:
                p.crash(bar)
        else:
            p.pad(bar, chord, "Strings", 57, 90 + (bar - 8) * 6)
            p.picked(bar, chord, "0234532043204320", 54, S16, 96)
            p.low(bar, chord, "x---------------" if bar < 10 else "x-x-x-x-x-x-x-x-", 100)
            if bar >= 10:
                p.gtr(bar, chord, "m-m-m-m-m-m-m-m-" if bar == 10 else "X-X-X-X-XXXXXXXX", level=98)
            p.hits(bar, "Kick", "x---x---x---x---", 98)
            if last:
                p.roll(bar, "s.s.s.s.ssssssss", 98)
            elif bar == 10:
                p.hits(bar, "Snare soft", "x-x-x-x-x-x-x-x-", 90)


# ================================================================ Neon Idle (menu)
IDLE_HOOK = ["A4/3 C5/3 E5/2", "D5/3 B4/3 G4/2", "C5/1 r/1 C5/1 E5/2 A5/3", "G5/3 E5/5",
             "A4/3 C5/3 F5/2", "G5/3 D5/3 B4/2", "E5/2 r/1 E5/1 G#5/2 B5/2", "B5/3 G#5/2 r/3"]
IDLE_ARP = ["0.2.3.2.4.2.3.2.", "0.2.3.5.4.3.2.3."]


def idle(p, name, bar, chord, last):
    hook = name.startswith("Hook")
    full = name == "Hook 2"
    root = p.song["roots"][chord]
    # arpeggio: the thread through the whole track, busier as it goes
    order = "0232432343235342" if full else IDLE_ARP[bar % 2]
    low = 57 if name in ("Intro", "Groove") else 60
    level = {"Intro": 84 + bar * 5, "Break": 88 + bar * 6}.get(name, 92 if hook else 98)
    p.picked(bar, chord, order, low, S16, level, "Arp", 1)
    # bass answers the kick
    if name not in ("Intro", "Break"):
        for step, length, c in runs("..xx..xx..xx..xo" if bar % 2 == 0 else "..xx..xo..xx.oxo"):
            p.add("Synth bass", bar, step * S16, S16 - 4, root + (12 if c == "o" else 0), 104)
        if not hook and bar % 4 == 0:
            p.add("Synth bass", bar, 0, S16 - 4, root, 108)
    elif name == "Break" or bar >= 2:
        p.add("Synth bass", bar, 0, BAR - 12, root, 92)
    # chords
    if name == "Break":
        p.pad(bar, chord, "Pad", 57, 90 + bar * 5)
    elif hook or bar >= 4:
        pattern = "..X-..X-..X-..X-" if hook else "X--X--X-........"
        for step, length, c in runs(pattern):
            for k in p.triad(chord, 57)[:4 if full else 3]:
                p.add("Stab", bar, step * S16, length * S16 - 8, k, 104 if hook else 90)
    if full:
        p.pad(bar, chord, "Pad", 57, 88)
    # hook
    if hook:
        for start, length, key in tune(IDLE_HOOK[bar]):
            p.add("Lead", bar, start * E8, length * E8 - 6, key, 108)
            if full:
                p.add("Lead 2", bar, start * E8, length * E8 - 6, key + 12, 100)
    elif name == "Groove 2" and bar % 4 == 3:     # the hook's first call comes back, small
        for start, length, key in tune("r/2 B4/1 D5/2 G5/3"):
            p.add("Lead 2", bar, start * E8, length * E8 - 6, key, 96)
    # drums
    if name == "Break":
        if bar < 2:
            p.hits(bar, "Kick", "X---............", 96)
        p.hits(bar, "Hat", "..x...x...x...x." if bar < 2 else "x.x.x.x.x.x.x.x.", 84)
        if bar == 0:
            p.add("Crash", bar, 0, 300, 60, 100)
            p.add("Riser", bar, 0, 4 * BAR, 60, 100)
        if bar == 2:
            p.hits(bar, "Snare", "x...x...x...x...", 78)
        if last:
            p.hits(bar, "Snare", "x.x.x.x.xxxxx...", 90)
        return
    p.hits(bar, "Kick", "x...x...x...x..." if not last else "x...x...x.....x.", 108)
    p.hits(bar, "Hat", "x.xgx.xgx.xgx.xg" if name != "Intro" else "..x...x...x...x.", 92)
    if name != "Intro":
        p.hits(bar, "Clap", "....x.......x..." if bar % 4 != 3 else "....x.......x..g", 104)
        if hook or bar >= 4:
            p.hits(bar, "Open hat", "..x...x...x...x.", 88 if hook else 76)
    if last:
        p.hits(bar, "Snare", "..........x.xxxx", 88)
    if bar == 0:
        p.add("Crash", bar, 0, 300, 60, 104 if hook else 88)


# ================================================================ the songs
def rock(**changes):
    """Guardrail Kiss's sounds, with changes."""
    return {**ms.CHANNELS, "Harmony": ("fst", INST % r"Guitar\Picked Humb", 11, 0, .78), **changes}


def desk(**changes):
    """Guardrail Kiss's mixer, plus the extra tracks."""
    tracks = {**ms.MIXER, 11: ("Harmony", .76, -.3, [AMP % "Soloist", CLEANUP])}
    tracks.update({int(k[1:]): v for k, v in changes.items()})
    return tracks



SONGS = {
    "HubcapHalo": dict(
        title="Hubcap Halo", bpm=200, seed=11, play=halo,
        roots={"E": 40, "B": 47, "C#m": 49, "A": 45, "F#m": 42, "G#m": 44},
        channels=rock(), mixer=desk(),
        sections=[("Intro", "E E A B"), ("Riff", "E E A A C#m C#m B B"),
                  ("Verse", "E E G#m G#m A A F#m B " * 2), ("Lift", "F#m A B B"),
                  ("Chorus", "E B F#m A E B A A E B F#m A C#m B A B"),
                  ("Riff 2", "E E A A C#m C#m B B"),
                  ("Bridge", "C#m C#m A A F#m F#m G#m G#m B B B B"),
                  ("Finale", "E B F#m A E B A A E B F#m A C#m B A B")]),
    "PassengerSideSummer": dict(
        title="Passenger Side Summer", bpm=160, seed=22, play=summer, peak=.78,   # denser mix, so a lower peak matches the others
       
        roots={"F": 41, "C": 48, "Dm": 50, "Bb": 46, "Gm": 43, "Am": 45},
        channels=rock(Piano=("fst", INST % r"Keyboard\Stage Grand", 12, 0, .78)),
        mixer=desk(t12=("Piano", .8, .15, [])),
        sections=[("Intro", "F F Bb Bb"), ("Riff", "F Am Bb C " * 2),
                  ("Verse", "F F Dm Dm Bb Bb C C Dm Dm Bb C"), ("Climb", "Gm Am Bb C"),
                  ("Chorus", "F F Bb Bb Dm Dm C C F F Bb Bb Gm Bb C C"),
                  ("Bridge", "Bb Bb F F Gm Gm C C"),
                  ("Finale", "F F Bb Bb Dm Dm C C Gm Bb C C")]),
    "BlackoutOverpass": dict(
        title="Blackout Overpass", bpm=175, seed=33, play=night,
        roots={"F#m": 42, "D": 50, "A": 45, "E": 40, "Bm": 47, "C#": 49, "G": 43},
        channels=rock(Strings=("fst", INST % r"Orchestral\Strings Section", 12, 0, .78),
                      Choir=("fst", INST % r"Orchestral\Choir Ahh", 13, 0, .78)),
        mixer=desk(t12=("Strings", .89, .1, []), t13=("Choir", .95, -.1, [])),
        sections=[("Intro", "F#m F#m D D F#m F#m D C#"), ("Riff", "F#m F#m D C# " * 2),
                  ("Verse", "F#m F#m F#m F#m D D E E F#m F#m A A D D C# C#"), ("Rise", "Bm Bm C# C#"),
                  ("Chorus", "F#m A E Bm F#m A D C# F#m A E Bm D Bm C# C#"),
                  ("Bridge", "G G F#m F#m G G F#m F#m D D C# C#"),
                  ("Finale", "F#m F#m D C# " * 2)]),
    "NeonIdle": dict(                         # the main menu's track; sits a little quieter than the race songs
        title="Neon Idle", bpm=120, seed=44, play=idle, peak=.7,
        roots={"Am": 45, "F": 41, "G": 43, "C": 48, "Dm": 50, "E": 40},
        channels={
            "Kick": ("wav", PACK % r"Drums\Kicks\909 Kick.wav", 1, 0, .9),
            "Clap": ("wav", PACK % r"Drums (ModeAudio)\Claps\HouseGen Clap 03.wv", 2, 0, .78),
            "Snare": ("wav", PACK % r"Drums\Snares\909 Snare.wav", 2, 0, .7),
            "Hat": ("wav", PACK % r"Drums\Hats\909 CH 1.wav", 3, .15, .5),
            "Open hat": ("wav", PACK % r"Drums\Hats\909 OH.wav", 3, -.15, .42),
            "Crash": ("wav", PACK % r"Drums\Cymbals\909 Crash.wav", 3, 0, .5),
            "Riser": ("wav", PACK % r"Risers\Riser Noise.wv", 4, 0, .9),
            "Synth bass": ("fst", SYNTH % r"SimSynth\BassOberheim", 5, 0, .78),
            "Stab": ("fst", SYNTH % r"Sytrus\Synth string\Fat saw", 6, 0, .7),
            "Pad": ("fst", SYNTH % r"Sytrus\Synth string\Hypersaw", 7, 0, .7),
            "Lead": ("fst", SYNTH % r"SimSynth\Brass80", 8, 0, .78),
            "Lead 2": ("fst", SYNTH % r"Sytrus\Short synth\Trance pluck 2", 10, 0, .78),
            "Arp": ("fst", SYNTH % r"Sytrus\Short synth\Trance pluck 2", 9, 0, .78)},
        groups={"Drums": ["Kick", "Clap", "Snare", "Hat", "Open hat", "Crash"]},
        mixer={0: ms.MIXER[0], 1: ("Kick", .89, 0, []), 2: ("Clap", 1.0, 0, []), 3: ("Hats", 1.0, 0, []), 4: ("Riser", 1.0, 0, []),
               5: ("Bass", .98, 0, []), 6: ("Stabs", .7, 0, []), 7: ("Pad", .55, 0, []),
               8: ("Lead", .9, 0, [FX + r"\Fruity Reeverb 2\Small Studio.fst"]), 9: ("Arp", .9, -.15, []), 10: ("Lead 2", .7, .2, [])},
        sections=[("Intro", "Am Am F G"), ("Groove", "Am Am F G " * 2), ("Hook", "F G Am C F G E E"),
                  ("Break", "Dm F E E"), ("Hook 2", "F G Am C F G E E"), ("Groove 2", "Am Am F G " * 2)]),
}
COLOURS = {"Drums": 0x3C5AFF, "Bass": 0xC8782E, "Guitars": 0x1C4AFF, "Lead": 0x1FD2FF, "Clean": 0xB6C42E,
           "Harmony": 0x5FE0FF, "Piano": 0xE0A0C0, "Strings": 0xA050A0, "Choir": 0x808060,
           "Synth bass": 0xC8782E, "Stab": 0x1C4AFF, "Pad": 0xA050A0, "Lead 2": 0x5FE0FF, "Arp": 0xB6C42E, "Riser": 0x808060}


def groups(song):
    fixed = song.get("groups") or {"Drums": DRUMS, "Bass": ["Bass", "Bass grit"], "Guitars": ["Guitar L", "Guitar R"]}
    used = sum(fixed.values(), [])
    return {**fixed, **{n: [n] for n in song["channels"] if n not in used}}


def bars(song):
    return sum(len(chords.split()) for _, chords in song["sections"])


def compose(song):
    """Section parts in order: (name, bars, notes by channel)."""
    ms.rng = random.Random(song["seed"])
    out = []
    for name, chords in song["sections"]:
        chords, band = chords.split(), Band(song)
        for bar, chord in enumerate(chords):
            song["play"](band, name, bar, chord, bar == len(chords) - 1)
        out.append((name, len(chords), band.notes))
    return out


def build(song, out, only=None, parts=None):
    """Writes the project. `only` keeps just those channels, for checking stems."""
    head, events = ms.parse(os.path.join(ms.FL_DATA, ms.SHELL))
    first = next(i for i, e in enumerate(events) if e[0] == 64)
    arrange = next(i for i, e in enumerate(events) if e[0] == 99)
    second = next((i for i in range(first + 1, arrange) if events[i][0] == 64), arrange)
    versions = {199: b"25.2.5.5319\0", 159: 5319, 192: ms.text("FL Studio 25.2.5.5319.5319"), 169: 7,
                156: song["bpm"] * 1000, 194: ms.text(song["title"])}
    start = [(c, versions.get(c, v)) for c, v in events[:first]]
    sampler = [(c, v) for c, v in events[first:second] if c != 251]

    names, patterns, clips, where = list(song["channels"]), [], [], 0
    for section, count, played in parts or compose(song):
        for row, (group, members) in enumerate(groups(song).items()):
            notes = sorted((pos, names.index(m), length, key, vel) for m in members if not only or m in only
                           for pos, length, key, vel in played.get(m, []))
            if notes:
                patterns.append((f"{section} - {group}", notes, COLOURS[group]))
                clips.append((where, len(patterns), count * BAR, row))
        where += count * BAR

    body = []
    for number, (_, notes, _) in enumerate(patterns, 1):
        body += [(65, number), (224, b"".join(
            struct.pack("<IHHIHHBBBBBBBB", pos, 0x4000, ch, length, key, 0, 0x78, 0, 64, 0, 64, vel, 128, 128)
            for pos, ch, length, key, vel in notes))]
    for number, (name, _, colour) in enumerate(patterns, 1):
        body += [(65, number), (193, ms.text(name)), (150, colour), (157, 0xFFFFFFFF), (158, 0xFFFFFFFF), (164, 0)]
    for _, sound, *_ in song["channels"].values():
        assert os.path.exists(os.path.join(ms.FL_DATA, sound)), sound
    for index, name in enumerate(names):
        body += ms.channel_events(sampler, index, name, song["channels"][name])
    playlist = b"".join(
        struct.pack("<IHHIHHHBBBBBBII I", pos, 0x5000, 0x5000 + number, length, 499 - row, 0, 0x78, 0x40, 0, 0x40, 0x64, 0x80, 0x80, 0, length, i + 1)
        + bytes(28) + struct.pack("<d", 1.0) + bytes(8)
        for i, (pos, number, length, row) in enumerate(sorted(clips)))
    ms.MIXER = song["mixer"]
    rest = ms.mixer([(c, playlist) if c == 233 else (c, v) for c, v in events[arrange:]])
    ms.save(out, head[:2] + struct.pack("<H", len(names)) + head[4:], start + body + rest)
    print(f"[Song] {out}: {where // BAR} bars, {where // BAR * 240 / song['bpm']:.3f} s, {sum(len(p[1]) for p in patterns)} notes")


if __name__ == "__main__":
    for song in SONGS.values():
        build(song, os.path.join(HERE, song["title"] + ".flp"))
