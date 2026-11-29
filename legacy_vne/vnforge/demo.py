"""Generate a runnable sample project (license-clean placeholder art/audio)."""

from __future__ import annotations

import math
import struct
import wave
import zlib
from pathlib import Path

from .util import write_text

BG_W, BG_H = 1280, 720
CH_W, CH_H = 600, 900


def _chunk(tag: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)


def _write_png(path: Path, width: int, height: int, rows: list[bytearray]) -> None:
    raw = bytearray()
    for row in rows:
        raw.append(0)
        raw += row
    png = b"\x89PNG\r\n\x1a\n"
    png += _chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    png += _chunk(b"IDAT", zlib.compress(bytes(raw), 6))
    png += _chunk(b"IEND", b"")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(png)


def _clamp(value: float, lo: float = 0.0, hi: float = 255.0) -> int:
    return int(lo if value < lo else hi if value > hi else value)


def make_background(path: Path) -> None:
    """Soft dusk-lit room abstraction: gradient + bokeh + floor line."""
    rows: list[bytearray] = []
    cx1, cy1, r1 = BG_W * 0.22, BG_H * 0.28, BG_H * 0.55
    cx2, cy2, r2 = BG_W * 0.78, BG_H * 0.22, BG_H * 0.42
    cx3, cy3, r3 = BG_W * 0.55, BG_H * 0.62, BG_H * 0.30
    for y in range(BG_H):
        t = y / (BG_H - 1)
        base_r = 24 + 62 * (1 - t) ** 1.6
        base_g = 32 + 74 * (1 - t) ** 1.4
        base_b = 52 + 96 * (1 - t) ** 1.1
        row = bytearray()
        for x in range(BG_W):
            rr, gg, bb = base_r, base_g, base_b
            for cx, cy, radius, tint in (
                (cx1, cy1, r1, (255, 176, 120)),
                (cx2, cy2, r2, (140, 190, 230)),
                (cx3, cy3, r3, (220, 150, 190)),
            ):
                dx = (x - cx) / radius
                dy = (y - cy) / radius
                d2 = dx * dx + dy * dy
                if d2 < 1.0:
                    glow = (1.0 - d2) ** 2 * 0.32
                    rr += tint[0] * glow
                    gg += tint[1] * glow
                    bb += tint[2] * glow
            # floor band
            if y > BG_H * 0.72:
                k = (y - BG_H * 0.72) / (BG_H * 0.28)
                rr = rr * (1 - 0.45 * k) + 40 * 0.45 * k
                gg = gg * (1 - 0.45 * k) + 32 * 0.45 * k
                bb = bb * (1 - 0.45 * k) + 34 * 0.45 * k
            # vignette
            vx = (x - BG_W / 2) / (BG_W / 2)
            vy = (y - BG_H / 2) / (BG_H / 2)
            v = 1.0 - 0.22 * min(1.0, (vx * vx + vy * vy) ** 1.2)
            row += bytes((_clamp(rr * v), _clamp(gg * v), _clamp(bb * v), 255))
        rows.append(row)
    _write_png(path, BG_W, BG_H, rows)


def make_character(path: Path) -> None:
    """Stylized rim-lit silhouette so the demo needs no third-party art."""
    cx = CH_W * 0.5
    head_cy, head_r = CH_H * 0.16, CH_H * 0.105
    body_cy, body_rx, body_ry = CH_H * 0.62, CH_W * 0.30, CH_H * 0.36
    rows: list[bytearray] = []
    for y in range(CH_H):
        row = bytearray()
        for x in range(CH_W):
            # body ellipse
            bdx = (x - cx) / body_rx
            bdy = (y - body_cy) / body_ry
            body = bdx * bdx + bdy * bdy
            # head circle
            hdx = (x - cx) / head_r
            hdy = (y - head_cy) / head_r
            head = hdx * hdx + hdy * hdy
            # hair/shoulder wedge
            shoulder = ((x - cx) / (body_rx * 1.05)) ** 2 + ((y - CH_H * 0.30) / (CH_H * 0.16)) ** 2
            alpha = 0.0
            if body < 1.0:
                alpha = max(alpha, min(1.0, (1.0 - body) * 12))
            if head < 1.0:
                alpha = max(alpha, min(1.0, (1.0 - head) * 16))
            if shoulder < 1.0:
                alpha = max(alpha, min(1.0, (1.0 - shoulder) * 9) * 0.92)
            if alpha <= 0.0:
                row += b"\x00\x00\x00\x00"
                continue
            # rim light from the left
            rim = max(0.0, 1.0 - abs((x - (cx - body_rx * 0.75)) / (body_rx * 0.35)))
            base = 34 + 20 * (y / CH_H)
            r = base + 120 * rim * 0.9
            g = base + 18 + 90 * rim * 0.75
            b = base + 46 + 70 * rim * 0.6
            # face area slightly warmer
            if head < 1.0 and y < head_cy + head_r * 0.4:
                r += 26
                g += 18
                b += 8
            a = alpha * 255
            row += bytes((_clamp(r), _clamp(g), _clamp(b), _clamp(a)))
        rows.append(row)
    _write_png(path, CH_W, CH_H, rows)


def make_tone(path: Path, seconds: float, notes: list[float], volume: float = 0.22) -> None:
    rate = 22050
    frames = int(rate * seconds)
    data = bytearray()
    fade = rate * 0.8
    for i in range(frames):
        t = i / rate
        env = 1.0
        if i < fade:
            env = i / fade
        elif i > frames - fade:
            env = max(0.0, (frames - i) / fade)
        sample = 0.0
        for index, freq in enumerate(notes):
            detune = 1.0 + (index - len(notes) / 2) * 0.0015
            sample += math.sin(2 * math.pi * freq * detune * t) * (0.6 if index == 0 else 0.25)
        sample = sample / max(1.0, len(notes) * 0.8)
        # slow tremolo
        sample *= 0.9 + 0.1 * math.sin(2 * math.pi * 0.15 * t)
        value = int(max(-1.0, min(1.0, sample * env * volume)) * 32767)
        data += struct.pack("<h", value)
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(rate)
        wav.writeframes(bytes(data))


SAMPLE_STORY = """@title 房间里的第一句话
@size 1920x1080
@style main.style
@cast 凛 rin scale=0.95

#start
@bg room fade=0.8
@bgm room loop vol=0.45 fade=1.2
@wait 0.6
：午后的光从窗帘缝里漏进来。
@show 凛 pos=center fade=0.6
凛：你终于醒了。
凛：我做了一个很长的梦，梦里你不在。
@choice
- 「我在呢。」 -> warm
- 「你是谁？」 -> cold
@end

#warm
@se click
凛：……那就好。
凛：说好了，今天哪儿也别去。
@ending

#cold
@se click
凛：你连我都忘了？
凛：算了，从今天重新认识也可以。
@ending
"""

SAMPLE_README = """# 示例工程

这个目录是一个 vnforge 输入工程：

- `story.story`：剧本（纯文本，可用任何编辑器修改）
- `assets/bg/`：背景图
- `assets/chara/`：立绘
- `assets/bgm/`：音乐
- `assets/se/`：音效

构建：

```
python -m vnforge build . --engine <VNE目录> -o <输出目录>
```
"""


def create_sample(target: Path, force: bool = False) -> list[Path]:
    created: list[Path] = []
    story = target / "story.story"
    if story.exists() and not force:
        return created
    write_text(story, SAMPLE_STORY)
    created.append(story)
    write_text(target / "README.md", SAMPLE_README)
    created.append(target / "README.md")

    bg = target / "assets" / "bg" / "room.png"
    if not bg.exists() or force:
        make_background(bg)
        created.append(bg)
    chara = target / "assets" / "chara" / "rin.png"
    if not chara.exists() or force:
        make_character(chara)
        created.append(chara)
    bgm = target / "assets" / "bgm" / "room.wav"
    if not bgm.exists() or force:
        make_tone(bgm, 8.0, [196.0, 246.94, 293.66], 0.16)
        created.append(bgm)
    se = target / "assets" / "se" / "click.wav"
    if not se.exists() or force:
        make_tone(se, 0.35, [880.0, 1320.0], 0.25)
        created.append(se)
    return created
