"""Replaces the Windows user name in paths the compiler leaves inside the game's files. Same length, so nothing moves."""
import os, re, sys
user = os.environ.get("USERNAME", "")
for folder, _, files in os.walk(sys.argv[1]):
    for name in files:
        if not user or not name.endswith(".dll"): continue
        path = os.path.join(folder, name)
        data = open(path, "rb").read()
        clean = re.sub(rb"(?i)(users[\\/])" + re.escape(user.encode()), lambda m: m.group(1) + b"x" * len(user), data)
        if clean != data:
            open(path, "wb").write(clean)
            print("cleaned", name)
