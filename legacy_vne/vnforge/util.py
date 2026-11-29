"""Small shared helpers for vnforge."""

from __future__ import annotations

import json
import os
import struct
import sys
import uuid
from pathlib import Path

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".tif", ".tiff", ".webp", ".avif", ".bmp", ".gif"}
AUDIO_EXTS = {".wav", ".mp3", ".ogg", ".flac", ".m4a", ".aac", ".opus"}
VIDEO_EXTS = {".mp4", ".avi", ".mkv", ".flv", ".mov", ".webm"}
FONT_EXTS = {".ttf", ".otf"}

# 与引擎 application/resources 下的目录名对应
RESOURCE_DIR_TYPES = {
    "texture": "texture",
    "audio": "audio",
    "video": "video",
    "font": "font",
    "flow": "flow",
    "ui": "ui",
    "style": "style",
    "shader": "shader",
    "save": "save_profile",
}


def read_json(path: Path, default=None):
    try:
        with open(path, "r", encoding="utf-8") as f:
            return json.load(f)
    except FileNotFoundError:
        return default
    except (json.JSONDecodeError, OSError) as exc:
        raise ValueError(f"无法读取 JSON：{path}（{exc}）") from exc


def write_json(path: Path, data, indent: int = 2) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    clear_hidden(path)
    text = json.dumps(data, ensure_ascii=False, indent=indent)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text + "\n")


def write_text(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def read_text(path: Path) -> str:
    raw = path.read_bytes()
    for enc in ("utf-8-sig", "utf-8", "gb18030"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            continue
    return raw.decode("utf-8", errors="replace")


def stable_guid(seed: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "vnforge:" + seed)).lower()


def human_size(num: int) -> str:
    value = float(num)
    for unit in ("B", "KB", "MB", "GB"):
        if value < 1024 or unit == "GB":
            return f"{value:.1f} {unit}" if unit != "B" else f"{int(value)} B"
        value /= 1024
    return f"{num} B"


def norm_key(text: str) -> str:
    """Loose comparison key: casefold and drop separators."""
    text = text.casefold()
    for ch in (" ", "\t", "_", "-", "·", "・", "　"):
        text = text.replace(ch, "")
    return text


def strip_ext(name: str) -> str:
    base = name.replace("\\", "/")
    dot = base.rfind(".")
    slash = base.rfind("/")
    if dot > slash:
        return base[:dot]
    return base


def image_size(path: Path):
    """Read image dimensions without third-party libraries.

    Supports PNG / JPEG / GIF / BMP / WebP. Returns (width, height) or None.
    """
    try:
        with open(path, "rb") as f:
            head = f.read(32)
            if len(head) < 24:
                return None
            if head[:8] == b"\x89PNG\r\n\x1a\n":
                w, h = struct.unpack(">II", head[16:24])
                return int(w), int(h)
            if head[:6] in (b"GIF87a", b"GIF89a"):
                w, h = struct.unpack("<HH", head[6:10])
                return int(w), int(h)
            if head[:2] == b"BM":
                w, h = struct.unpack("<ii", head[18:26])
                return abs(int(w)), abs(int(h))
            if head[:4] == b"RIFF" and head[8:12] == b"WEBP":
                fourcc = head[12:16]
                if fourcc == b"VP8X":
                    w = int.from_bytes(head[24:27], "little") + 1
                    h = int.from_bytes(head[27:30], "little") + 1
                    return w, h
                # Fall back to a full parse for VP8 / VP8L
                data = path.read_bytes()
                if fourcc == b"VP8 ":
                    idx = data.find(b"\x9d\x01\x2a")
                    if idx > 0 and idx + 7 <= len(data):
                        w, h = struct.unpack("<HH", data[idx + 3:idx + 7])
                        return int(w) & 0x3FFF, int(h) & 0x3FFF
                if fourcc == b"VP8L" and len(data) >= 25:
                    bits = int.from_bytes(data[21:25], "little")
                    return (bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1
                return None
            if head[:2] == b"\xff\xd8":
                return _jpeg_size(path)
    except OSError:
        return None
    return None


def _jpeg_size(path: Path):
    try:
        with open(path, "rb") as f:
            f.read(2)
            while True:
                marker = f.read(2)
                if len(marker) < 2 or marker[0] != 0xFF:
                    return None
                code = marker[1]
                if code in (0xD8, 0xD9):
                    continue
                seg = f.read(2)
                if len(seg) < 2:
                    return None
                size = struct.unpack(">H", seg)[0]
                if 0xC0 <= code <= 0xCF and code not in (0xC4, 0xC8, 0xCC):
                    body = f.read(5)
                    if len(body) < 5:
                        return None
                    h, w = struct.unpack(">HH", body[1:5])
                    return int(w), int(h)
                f.seek(size - 2, os.SEEK_CUR)
    except OSError:
        return None


def find_tool(name: str):
    from shutil import which

    return which(name)


def hide_file(path: Path) -> None:
    """Mark a generated .meta file hidden on Windows (cosmetic, best effort)."""
    if os.name != "nt":
        return
    try:
        import ctypes

        ctypes.windll.kernel32.SetFileAttributesW(str(path), 0x2)
    except Exception:
        pass


def clear_hidden(path: Path) -> None:
    """Clear the hidden attribute so the file can be rewritten."""
    if os.name != "nt" or not path.exists():
        return
    try:
        import ctypes

        ctypes.windll.kernel32.SetFileAttributesW(str(path), 0x80)
    except Exception:
        pass


def relaunch_utf8_console() -> None:
    if os.name == "nt":
        try:
            sys.stdout.reconfigure(encoding="utf-8", errors="replace")
            sys.stderr.reconfigure(encoding="utf-8", errors="replace")
        except Exception:
            pass
