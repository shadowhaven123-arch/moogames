"""blender -b --factory-startup -P Tools/Audio/wav_to_ogg.py -- <folder in> <folder out> <part> <parts>
Compresses decoded songs and drops the track numbers. The menu loop stays a .wav so its loop has no gap."""
import aud, os, re, shutil, sys
src, out, part, parts = sys.argv[sys.argv.index('--') + 1:]
for n, name in enumerate(sorted(f for f in os.listdir(src) if f.endswith('.wav'))):
    if n % int(parts) != int(part): continue
    title = re.sub(r'^\d\d ', '', name[:-4])
    folder = 'Menu' if title == 'Menu Music' else 'Not used' if title == 'Intro' else ''
    os.makedirs(os.path.join(out, folder), exist_ok=True)
    if folder == 'Menu':
        shutil.copy(os.path.join(src, name), os.path.join(out, folder, title + '.wav'))
        continue
    sound = aud.Sound.file(os.path.join(src, name))
    rate, channels = sound.specs
    sound.write(os.path.join(out, folder, title + '.ogg'), int(rate), int(channels), aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 192000, 4096)
