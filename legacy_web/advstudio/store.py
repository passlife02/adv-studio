"""Project storage, asset import, build and export for ADV Studio."""

from __future__ import annotations

import json
import re
import shutil
import time
from dataclasses import dataclass
from pathlib import Path

from .compiler import Compiler

APP_ROOT = Path(__file__).resolve().parent.parent
PROJECTS_ROOT = APP_ROOT / "projects"
CONFIG_DIR = APP_ROOT / "config"
CONFIG_PATH = CONFIG_DIR / "settings.json"
RUNTIME_DIR = Path(__file__).resolve().parent / "runtime"
TOOLS_DIR = APP_ROOT / "tools"

TEXTURE_DIRS = {"bg", "background", "chara", "character", "cg"}
AUDIO_DIRS = {"bgm", "se", "sfx", "voice", "music"}
KIND_ALIASES = {
    "bg": "bg",
    "background": "bg",
    "背景": "bg",
    "chara": "chara",
    "character": "chara",
    "立绘": "chara",
    "cg": "cg",
    "bgm": "bgm",
    "music": "bgm",
    "音乐": "bgm",
    "se": "se",
    "sfx": "se",
    "音效": "se",
    "voice": "voice",
    "video": "video",
    "视频": "video",
    "font": "font",
    "字体": "font",
}

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".gif", ".avif", ".bmp"}
AUDIO_EXTS = {".ogg", ".mp3", ".wav", ".flac", ".m4a", ".aac"}
VIDEO_EXTS = {".mp4", ".webm", ".mov", ".mkv"}
FONT_EXTS = {".ttf", ".otf", ".woff", ".woff2"}

DEFAULT_SETTINGS = {
    "ai": {
        "base_url": "https://api.openai.com/v1",
        "api_key": "",
        "model": "gpt-4o-mini",
        "temperature": 0.85,
    },
    "mcp": {
        "servers": [
            {
                "name": "demo",
                "command": "python",
                "args": ["-m", "advstudio.mcp_demo"],
                "cwd": "",
                "env": {},
            }
        ]
    },
    "recent": [],
}


@dataclass
class Project:
    slug: str
    path: Path
    title: str
    width: int
    height: int
    script: str

    @property
    def assets_dir(self) -> Path:
        return self.path / "assets"

    @property
    def build_dir(self) -> Path:
        return self.path / "build"


def ensure_dirs() -> None:
    PROJECTS_ROOT.mkdir(parents=True, exist_ok=True)
    CONFIG_DIR.mkdir(parents=True, exist_ok=True)


def safe_slug(name: str) -> str:
    slug = re.sub(r"[^\w\u4e00-\u9fa5-]+", "_", name.strip(), flags=re.UNICODE).strip("_")
    return slug[:48] or f"game_{int(time.time())}"


def load_settings() -> dict:
    ensure_dirs()
    if not CONFIG_PATH.is_file():
        save_settings(DEFAULT_SETTINGS)
        return json.loads(json.dumps(DEFAULT_SETTINGS))
    try:
        data = json.loads(CONFIG_PATH.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        data = {}
    merged = json.loads(json.dumps(DEFAULT_SETTINGS))
    if isinstance(data, dict):
        for key, value in data.items():
            if isinstance(value, dict) and isinstance(merged.get(key), dict):
                merged[key].update(value)
            else:
                merged[key] = value
    return merged


def save_settings(settings: dict) -> None:
    ensure_dirs()
    CONFIG_PATH.write_text(json.dumps(settings, ensure_ascii=False, indent=2), encoding="utf-8")


def create_project(name: str, title: str | None = None) -> Project:
    ensure_dirs()
    slug = safe_slug(name)
    path = PROJECTS_ROOT / slug
    counter = 2
    while path.exists():
        path = PROJECTS_ROOT / f"{slug}_{counter}"
        counter += 1
    path.mkdir(parents=True)
    for kind in ("bg", "chara", "bgm", "se"):
        (path / "assets" / kind).mkdir(parents=True)
    templates = Path(__file__).resolve().parent / "templates"
    if templates.is_dir():
        for item in templates.rglob("*"):
            if item.is_file():
                dest = path / "assets" / item.relative_to(templates)
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(item, dest)
    title = (title or name).strip() or "未命名游戏"
    script = f"""@title {title}
@size 1920 1080
@cast 凛 rin

#start
@bg room fade=0.7
@show 凛 pos=center fade=0.4
：这是你的第一句旁白，点击继续。
凛：把右边的 story.adv 改成你的故事吧。
@ending
"""
    project = Project(path.name, path, title, 1920, 1080, script)
    save_project(project, script, title, 1920, 1080)
    return project


def _project_meta_path(path: Path) -> Path:
    return path / "project.json"


def save_project(project: Project, script: str | None = None, title: str | None = None,
                 width: int | None = None, height: int | None = None) -> None:
    project.path.mkdir(parents=True, exist_ok=True)
    if script is not None:
        project.script = script
        (project.path / "story.adv").write_text(script, encoding="utf-8")
    if title is not None:
        project.title = title
    if width is not None:
        project.width = int(width)
    if height is not None:
        project.height = int(height)
    meta = {
        "title": project.title,
        "width": project.width,
        "height": project.height,
        "updated": time.time(),
    }
    _project_meta_path(project.path).write_text(
        json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8"
    )


def load_project(slug: str) -> Project:
    path = PROJECTS_ROOT / slug
    if not path.is_dir():
        raise FileNotFoundError(f"项目不存在：{slug}")
    meta = {}
    if _project_meta_path(path).is_file():
        try:
            meta = json.loads(_project_meta_path(path).read_text(encoding="utf-8"))
        except ValueError:
            meta = {}
    script_path = path / "story.adv"
    script = script_path.read_text(encoding="utf-8") if script_path.is_file() else ""
    return Project(
        slug,
        path,
        meta.get("title", slug),
        int(meta.get("width", 1920)),
        int(meta.get("height", 1080)),
        script,
    )


def list_projects() -> list[dict]:
    ensure_dirs()
    items = []
    for path in sorted(PROJECTS_ROOT.iterdir(), key=lambda p: p.stat().st_mtime, reverse=True):
        if not path.is_dir():
            continue
        try:
            project = load_project(path.name)
        except Exception:
            continue
        items.append(
            {
                "slug": project.slug,
                "title": project.title,
                "updated": _project_meta_path(path).stat().st_mtime if _project_meta_path(path).exists() else 0,
                "assets": len(list_assets(project)),
            }
        )
    return items


def list_assets(project: Project) -> list[dict]:
    assets = []
    root = project.assets_dir
    if not root.is_dir():
        return assets
    for path in sorted(root.rglob("*")):
        if not path.is_file():
            continue
        rel = path.relative_to(root).as_posix()
        kind = rel.split("/")[0]
        assets.append(
            {
                "rel": rel,
                "name": path.stem,
                "kind": kind,
                "size": path.stat().st_size,
                "ext": path.suffix.lower(),
            }
        )
    return assets


def _kind_for(rel: str, hint: str | None, ext: str) -> str:
    if hint:
        hint = KIND_ALIASES.get(hint.casefold(), hint)
        if hint in ("bg", "chara", "cg", "bgm", "se", "voice", "video", "font"):
            return hint
    top = rel.replace("\\", "/").split("/")[0].casefold()
    if top in KIND_ALIASES:
        return KIND_ALIASES[top]
    if ext in IMAGE_EXTS:
        return "bg"
    if ext in AUDIO_EXTS:
        return "bgm"
    if ext in VIDEO_EXTS:
        return "video"
    if ext in FONT_EXTS:
        return "font"
    return "bg"


def import_asset(project: Project, rel_path: str, data: bytes, hint: str | None = None) -> str | None:
    rel = rel_path.replace("\\", "/").lstrip("/")
    rel = re.sub(r"^[A-Za-z]:", "", rel)
    parts = [p for p in rel.split("/") if p not in ("", ".", "..")]
    if not parts:
        return None
    filename = parts[-1]
    ext = Path(filename).suffix.lower()
    kind = _kind_for(rel, hint, ext)
    # drop the leading folder if it already names a kind
    if parts[0].casefold() in KIND_ALIASES and KIND_ALIASES[parts[0].casefold()] == kind:
        parts = parts[1:]
    if not parts:
        parts = [filename]
    dest = project.assets_dir / kind / Path(*parts)
    dest.parent.mkdir(parents=True, exist_ok=True)
    if dest.exists() and dest.is_file():
        dest.unlink()
    dest.write_bytes(data)
    return dest.relative_to(project.assets_dir).as_posix()


def relative_assets(project: Project) -> list[str]:
    return [a["rel"] for a in list_assets(project)]


def build(project: Project) -> dict:
    compiler = Compiler(project.script, relative_assets(project))
    result = compiler.compile()
    report = {
        "ok": result.ok,
        "issues": [i.as_dict() for i in result.issues],
        "nodes": len(result.data["nodes"]) if result.data else 0,
        "used": sorted(result.used_assets),
        "built_at": time.time(),
    }
    if not result.ok or not result.data:
        return report

    build_dir = project.build_dir
    if build_dir.exists():
        shutil.rmtree(build_dir)
    build_dir.mkdir(parents=True)
    for name in ("index.html", "game.js", "style.css"):
        src = RUNTIME_DIR / name
        if src.is_file():
            shutil.copy2(src, build_dir / name)
    for rel in result.used_assets:
        src = project.assets_dir / rel
        if src.is_file():
            dest = build_dir / "assets" / rel
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dest)

    data = result.data
    data["meta"]["title"] = project.title
    data["meta"]["width"] = project.width
    data["meta"]["height"] = project.height
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    (build_dir / "game-data.js").write_text(
        "window.GAME_DATA = " + payload + ";\n", encoding="utf-8"
    )
    report["build_dir"] = str(build_dir)
    report["size"] = sum(p.stat().st_size for p in build_dir.rglob("*") if p.is_file())
    return report


def export_game(project: Project) -> dict:
    report = build(project)
    if not report["ok"]:
        return {"ok": False, "report": report, "error": "构建失败，请先修复剧本错误"}
    export_root = APP_ROOT / "exports" / project.slug
    if export_root.exists():
        shutil.rmtree(export_root)
    shutil.copytree(project.build_dir, export_root)
    player_dir = TOOLS_DIR / "GamePlayer"
    player = export_root / "GamePlayer.exe"
    if player_dir.is_dir():
        for item in player_dir.iterdir():
            if item.is_file():
                shutil.copy2(item, export_root / item.name)
    elif (TOOLS_DIR / "GamePlayer.exe").is_file():
        shutil.copy2(TOOLS_DIR / "GamePlayer.exe", player)
    readme = (
        f"{project.title}\n\n"
        "双击 GamePlayer.exe 开始游戏（使用 Edge 的应用窗口，无浏览器地址栏，需要 .NET 8）。\n"
        "如果打不开，双击“启动游戏.bat”用默认浏览器运行。\n"
    )
    (export_root / "README.txt").write_text(readme, encoding="utf-8")
    (export_root / "启动游戏.bat").write_bytes(
        b"@echo off\r\nstart \"\" \"%~dp0index.html\"\r\n"
    )
    return {"ok": True, "path": str(export_root), "player": player.is_file()}
