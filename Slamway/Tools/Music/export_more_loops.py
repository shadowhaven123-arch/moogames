"""Exports the songs from make_more_songs.py out of FL Studio and turns them into seamless game loops.

Run with any Python 3 that has numpy (Blender's bundled one works). Close FL Studio first.
Edit a song in FL Studio, save it, then run this again. Name one to do only that: export_more_loops.py HubcapHalo"""
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import wave

import numpy as np

import make_more_songs as songs

# ---- settings --------------------------------------------------
FL = r"C:\Program Files\Image-Line\FL Studio 2026\FL64.exe"
OUT = os.path.join(songs.HERE, "..", "..", "TestOutput", "agent-music")
PEAK = 0.89          # highest sample in the finished file, as in GuardrailKiss.wav
TIMEOUT = 180        # seconds to wait for FL Studio
# ----------------------------------------------------------------


def load(path):
    data = open(path, "rb").read()
    at = 12
    while at < len(data):
        tag, size = data[at:at + 4], struct.unpack("<I", data[at + 4:at + 8])[0]
        if tag == b"fmt ":
            _, channels, rate, _, _, bits = struct.unpack("<HHIIHH", data[at + 8:at + 24])
        if tag == b"data":
            body = data[at + 8:at + 8 + size]
        at += 8 + size + (size & 1)
    if bits != 16 or channels != 2:
        sys.exit("Expected a 16-bit stereo export; got %d-bit, %d channels" % (bits, channels))
    return rate, np.frombuffer(body, "<i2").reshape(-1, 2) / 32768


def render(project):
    """FL Studio's own command-line export. Stops only the copy it started if that hangs."""
    with tempfile.TemporaryDirectory() as folder:      # FL needs a path without spaces
        shutil.copy(project, os.path.join(folder, "song.flp"))
        subprocess.run([FL, "/R", "/Ewav", os.path.join(folder, "song.flp")], timeout=TIMEOUT)
        return load(os.path.join(folder, "song.wav"))


def make_loop(rate, audio, song):
    length = round(songs.bars(song) * 4 * 60 / song["bpm"] * rate)
    if len(audio) < length:
        sys.exit("The export is shorter than the song")
    loop, tail = audio[:length].copy(), audio[length:length * 2]
    loop[:len(tail)] += tail                           # ring-out carries over the join
    return loop * song.get("peak", PEAK) / abs(loop).max()


def main():
    if "FL64.exe" in subprocess.run(["tasklist"], capture_output=True, text=True).stdout:
        sys.exit("FL Studio is open. Save your work and close it first.")
    os.makedirs(OUT, exist_ok=True)
    for name in sys.argv[1:] or songs.SONGS:
        song = songs.SONGS[name]
        rate, audio = render(os.path.join(songs.HERE, song["title"] + ".flp"))
        loop = make_loop(rate, audio, song)
        path = os.path.normpath(os.path.join(OUT, name + ".wav"))
        with wave.open(path, "wb") as f:
            f.setnchannels(2)
            f.setsampwidth(2)
            f.setframerate(rate)
            f.writeframes(np.round(loop * 32767).astype("<i2").tobytes())
        print("[Loop] %s: %.3f s" % (path, len(loop) / rate))


if __name__ == "__main__":
    main()
