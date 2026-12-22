#!/bin/bash
# Packs Builds/Windows into a zip for testers. Songs in the Music folder are left out: they are not ours to share,
# and the game plays its own built-in soundtrack without them. DJ voice clips are included.
set -e
cd "$(dirname "$0")/../.."
OUT=Builds/Testers; NAME=Slamway
rm -rf "$OUT/$NAME" "$OUT/Slamway-Windows.zip"
mkdir -p "$OUT/$NAME/Music/Menu"
(cd Builds/Windows && tar cf - --exclude='./Music' --exclude='*DontShipItWithYourGame' --exclude='*DoNotShip' --exclude='*.pdb' --exclude='*.log' .) | tar xf - -C "$OUT/$NAME"
"/c/Program Files/Blender Foundation/Blender 5.3/5.3/python/bin/python.exe" Tools/Release/hide_paths.py "$OUT/$NAME"
cp "Builds/Windows/Music/READ ME.txt" "$OUT/$NAME/Music/"
cat > "$OUT/$NAME/READ ME FIRST.txt" <<'T'
SLAMWAY - TEST BUILD

Unzip the whole folder, then run Slamway.exe. Windows may warn that it doesn't
know the publisher: choose More info, then Run anyway.

                    KEYBOARD          GAMEPAD
Drive               W A S D           Left stick, RT
Brake / drift       SPACE (tap)       LT (tap in a turn)
Boost               SHIFT             A
Look around         I J K L           Right stick
Skip song           N                 LB
Reset car           R                 Y
Pause               ESC               START
Menu: change mode   M                 RB

RACE       Three laps. Shove rivals into walls, pillars and traffic.
ROAD RAGE  No laps. Take down as many rivals as you can before your 5th crash.

YOUR OWN MUSIC
Drop .mp3, .wav or .ogg files into the Music folder next to Slamway.exe, then
start the game. They replace the built-in soundtrack and play in a random order.
Name them "Artist - Song.mp3" to see both on screen. Songs in Music\Menu only
play in the menu. Empty the folder to get the built-in soundtrack back.
T
sed -i 's/$/\r/' "$OUT/$NAME/READ ME FIRST.txt"
(cd "$OUT" && /c/Windows/System32/tar.exe -a -cf Slamway-Windows.zip "$NAME")
rm -rf "$OUT/$NAME"
ls -la "$OUT"
