import math
import struct
import wave
from pathlib import Path

root = Path(r"C:\Users\36213\Desktop\GALGAME\projects\galdemo")
(root / "assets" / "bgm").mkdir(parents=True, exist_ok=True)
(root / "assets" / "se").mkdir(parents=True, exist_ok=True)

RATE = 22050

def write_wav(path, seconds, notes, volume=0.22, decay=1.8):
    frames = []
    total = int(RATE * seconds)
    for i in range(total):
        t = i / RATE
        value = 0.0
        for freq in notes:
            env = math.exp(-decay * (t % 2.0))
            value += math.sin(2 * math.pi * freq * t) * env
        value = value / max(1, len(notes)) * volume
        frames.append(struct.pack("<h", int(max(-1, min(1, value)) * 32767)))
    with wave.open(str(path), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(b"".join(frames))

write_wav(root / "assets" / "bgm" / "daily.wav", 18, [261.63, 329.63, 392.00], 0.20, 1.2)
write_wav(root / "assets" / "bgm" / "night.wav", 18, [220.00, 261.63, 329.63], 0.16, 0.9)
write_wav(root / "assets" / "se" / "click.wav", 0.18, [880.0], 0.30, 18.0)
print("wav generated")
