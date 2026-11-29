"""Asset discovery, normalization and matching."""

from __future__ import annotations

import shutil
import subprocess
from dataclasses import dataclass
from pathlib import Path

from .diagnostics import Diagnostics
from .util import (
    AUDIO_EXTS,
    FONT_EXTS,
    IMAGE_EXTS,
    RESOURCE_DIR_TYPES,
    VIDEO_EXTS,
    norm_key,
    read_json,
)

FOLDER_ALIASES = {
    "bg": "texture",
    "background": "texture",
    "backgrounds": "texture",
    "背景": "texture",
    "chara": "texture",
    "character": "texture",
    "characters": "texture",
    "tachie": "texture",
    "立绘": "texture",
    "cg": "texture",
    "bgm": "audio",
    "music": "audio",
    "音乐": "audio",
    "se": "audio",
    "sfx": "audio",
    "sound": "audio",
    "音效": "audio",
    "voice": "audio",
    "语音": "audio",
    "video": "video",
    "movie": "video",
    "视频": "video",
    "font": "font",
    "fonts": "font",
    "字体": "font",
}

CONVERTIBLE_IMAGES = {".bmp", ".gif"}
CONVERTIBLE_AUDIO = {".m4a", ".aac", ".opus", ".wma", ".aiff", ".aif"}


@dataclass
class Asset:
    type: str
    path: Path
    rel: str  # relative to the type folder, includes extension, posix style

    @property
    def key(self) -> str:
        return _strip_ext(self.rel)

    @property
    def stem(self) -> str:
        name = self.rel.rsplit("/", 1)[-1]
        return _strip_ext(name).rsplit("/", 1)[-1]

    @property
    def ext(self) -> str:
        name = self.rel.rsplit("/", 1)[-1]
        dot = name.rfind(".")
        return name[dot:].lower() if dot >= 0 else ""


def _strip_ext(name: str) -> str:
    dot = name.rfind(".")
    slash = name.rfind("/")
    return name[:dot] if dot > slash else name


def _type_for_file(path: Path) -> str | None:
    ext = path.suffix.lower()
    if ext in IMAGE_EXTS:
        return "texture"
    if ext in AUDIO_EXTS:
        return "audio"
    if ext in VIDEO_EXTS:
        return "video"
    if ext in FONT_EXTS:
        return "font"
    return None


class AssetLibrary:
    def __init__(self, resources_root: Path):
        self.root = resources_root
        self.assets: list[Asset] = []
        self.scan()

    def scan(self) -> None:
        self.assets.clear()
        for folder, asset_type in RESOURCE_DIR_TYPES.items():
            base = self.root / folder
            if not base.is_dir():
                continue
            for path in sorted(base.rglob("*")):
                if not path.is_file() or path.suffix.lower() == ".meta":
                    continue
                rel = path.relative_to(base).as_posix()
                self.assets.append(Asset(asset_type, path, rel))

    def by_type(self, asset_type: str) -> list[Asset]:
        return [a for a in self.assets if a.type == asset_type]

    def resolve(self, asset_type: str, query: str, diag: Diagnostics | None = None, line: int | None = None):
        if not query:
            return None
        query = query.replace("\\", "/").strip()
        pool = self.by_type(asset_type)
        if not pool:
            if diag:
                diag.error(f"资源目录中没有 {asset_type} 类型素材", line)
            return None

        has_ext = "." in query.rsplit("/", 1)[-1]
        q_norm = norm_key(_strip_ext(query) if not has_ext else query)
        tiers: list[list[Asset]] = []

        if has_ext:
            tiers.append([a for a in pool if a.rel == query])
            tiers.append([a for a in pool if a.rel.casefold() == query.casefold()])
        else:
            tiers.append([a for a in pool if a.key == query])
            tiers.append([a for a in pool if a.key.casefold() == query.casefold()])
            tiers.append([a for a in pool if a.stem == query])
            tiers.append([a for a in pool if a.stem.casefold() == query.casefold()])
            tiers.append([a for a in pool if norm_key(a.key) == q_norm])
            tiers.append([a for a in pool if norm_key(a.stem) == q_norm])

        for tier in tiers:
            if len(tier) == 1:
                return tier[0]
            if len(tier) > 1:
                names = "、".join(a.rel for a in tier[:6])
                if diag:
                    diag.error(
                        f"{asset_type} 素材「{query}」有多个匹配：{names}，请写更完整的相对路径",
                        line,
                    )
                return None

        suggestions = self._suggest(pool, query)
        if diag:
            hint = f"；相近素材：{'、'.join(suggestions)}" if suggestions else ""
            diag.error(f"找不到 {asset_type} 素材「{query}」{hint}", line)
        return None

    def resolve_character(self, display: str, asset_name: str, expression: str | None, diag, line):
        names = [asset_name]
        if display != asset_name:
            names.append(display)
        for name in names:
            if expression:
                for pattern in (f"{name}_{expression}", f"{name}/{expression}", f"{name}-{expression}"):
                    asset = self.resolve("texture", pattern, None)
                    if asset:
                        return asset
            asset = self.resolve("texture", name, None)
            if asset:
                return asset
        hints = []
        for name in names:
            hints.extend(self._suggest(self.by_type("texture"), name))
        suffix = f"；相近素材：{'、'.join(dict.fromkeys(hints))}" if hints else ""
        diag.error(f"找不到角色立绘「{asset_name}」{'（表情 ' + expression + '）' if expression else ''}{suffix}", line)
        return None

    @staticmethod
    def _suggest(pool: list[Asset], query: str, limit: int = 4) -> list[str]:
        import difflib

        keys = [a.stem for a in pool]
        close = difflib.get_close_matches(query, keys, n=limit, cutoff=0.45)
        result = []
        seen = set()
        for stem in close:
            for asset in pool:
                if asset.stem == stem and asset.rel not in seen:
                    seen.add(asset.rel)
                    result.append(asset.rel)
                    break
        return result[:limit]


def detect_source_type(path: Path) -> str | None:
    ext = path.suffix.lower()
    if ext in IMAGE_EXTS or ext in CONVERTIBLE_IMAGES:
        return "texture"
    if ext in AUDIO_EXTS or ext in CONVERTIBLE_AUDIO:
        return "audio"
    if ext in VIDEO_EXTS:
        return "video"
    if ext in FONT_EXTS:
        return "font"
    return None


def import_assets(
    source_assets: Path,
    resources_root: Path,
    diag: Diagnostics,
    magick: Path | None = None,
    ffmpeg: Path | None = None,
) -> list[Path]:
    """Copy/normalize every file under source_assets into the VNE resource tree."""
    copied: list[Path] = []
    if not source_assets.is_dir():
        diag.warn(f"素材目录不存在，跳过：{source_assets}")
        return copied

    for src in sorted(source_assets.rglob("*")):
        if not src.is_file():
            continue
        if src.name.startswith(".") or src.name.lower() in {"thumbs.db", "desktop.ini"}:
            continue

        asset_type = detect_source_type(src)
        if not asset_type:
            diag.warn(f"跳过不支持的素材格式：{src.name}")
            continue

        rel_parts = list(src.relative_to(source_assets).parts)
        first = rel_parts[0].casefold() if rel_parts else ""
        if first in RESOURCE_DIR_TYPES and first == asset_type:
            rel_parts = rel_parts[1:]
        elif first in FOLDER_ALIASES and FOLDER_ALIASES[first] == asset_type:
            rel_parts = rel_parts[1:]
        if not rel_parts:
            diag.warn(f"素材路径无法归一化，跳过：{src}")
            continue

        dest_dir = resources_root / asset_type / Path(*rel_parts[:-1])
        dest_dir.mkdir(parents=True, exist_ok=True)
        dest = dest_dir / rel_parts[-1]

        ext = src.suffix.lower()
        if ext in CONVERTIBLE_IMAGES or ext in CONVERTIBLE_AUDIO:
            converted = _convert(src, dest, asset_type, magick, ffmpeg, diag)
            if converted:
                copied.append(converted)
            continue

        if dest.exists() and dest.resolve() == src.resolve():
            copied.append(dest)
            continue
        shutil.copy2(src, dest)
        copied.append(dest)

    return copied


def _convert(
    src: Path,
    dest: Path,
    asset_type: str,
    magick: Path | None,
    ffmpeg: Path | None,
    diag: Diagnostics,
) -> Path | None:
    if asset_type == "texture":
        target = dest.with_suffix(".png")
        if magick and magick.is_file():
            try:
                subprocess.run(
                    [str(magick), str(src) + "[0]", str(target)],
                    check=True,
                    capture_output=True,
                    timeout=120,
                )
                if target.is_file():
                    return target
            except Exception as exc:  # noqa: BLE001
                diag.warn(f"ImageMagick 转换失败：{src.name}（{exc}）")
        diag.error(f"图片格式需要转换但 ImageMagick 不可用：{src.name}，请先转成 PNG/JPG/WebP")
        return None

    target = dest.with_suffix(".mp3")
    if ffmpeg and ffmpeg.is_file():
        try:
            subprocess.run(
                [str(ffmpeg), "-y", "-i", str(src), "-vn", "-codec:a", "libmp3lame", "-q:a", "4", str(target)],
                check=True,
                capture_output=True,
                timeout=300,
            )
            if target.is_file():
                return target
        except Exception as exc:  # noqa: BLE001
            diag.warn(f"FFmpeg 转换失败：{src.name}（{exc}）")
    diag.error(f"音频格式需要转换但 FFmpeg 不可用：{src.name}，请安装 FFmpeg 或先转成 OGG/MP3/WAV")
    return None


def story_cast_from_json(path: Path) -> dict:
    data = read_json(path, {})
    if not isinstance(data, dict):
        return {}
    return data
