"""Assemble a playable VoidNovelEngine project from a vnforge source folder."""

from __future__ import annotations

import os
import shutil
import time
from dataclasses import dataclass, field
from pathlib import Path

from .assets import AssetLibrary, import_assets
from .diagnostics import Diagnostics
from .emitter import Emitter
from .script import Story, parse_story
from .util import (
    RESOURCE_DIR_TYPES,
    hide_file,
    read_json,
    read_text,
    stable_guid,
    write_json,
    write_text,
)

TOOL_VERSION = "0.1.0"
STORY_NAME = "story.vns"


@dataclass
class BuildResult:
    ok: bool
    out: Path | None
    title: str
    assets: int = 0
    labels: int = 0
    choices: int = 0
    seconds: float = 0.0
    story_file: Path | None = None
    diagnostics: Diagnostics = field(default_factory=Diagnostics)


def find_story(source: Path) -> Path:
    preferred = ["story.story", "story.vns.txt", "script.story", "story.txt"]
    for name in preferred:
        candidate = source / name
        if candidate.is_file():
            return candidate
    matches = sorted(source.glob("*.story"))
    if len(matches) == 1:
        return matches[0]
    if not matches:
        raise FileNotFoundError(f"在 {source} 中找不到剧本文件（story.story）")
    raise FileNotFoundError(
        f"找到多个 .story 剧本：{'、'.join(m.name for m in matches)}，请只保留一个或改名为 story.story"
    )


def find_engine(hint: str | Path | None) -> Path:
    candidates: list[Path] = []
    if hint:
        candidates.append(Path(hint))
    env = os.environ.get("VNFORGE_ENGINE")
    if env:
        candidates.append(Path(env))
    here = Path.cwd()
    candidates.extend(
        [
            here / "engine" / "VoidNovelEngine-0.1.0-dev.3",
            here / "engine",
            here / "VNE-0.1.0-dev.3",
            here / "_release",
            here.parent / "engine",
        ]
    )
    for candidate in candidates:
        if candidate.is_dir() and (candidate / "RaycastEngine.exe").is_file():
            return candidate.resolve()
    raise FileNotFoundError(
        "找不到 VoidNovelEngine 目录。请用 --engine 指向解压后的 VNE 发布包（其中应有 RaycastEngine.exe）"
    )


def find_ffmpeg(engine: Path, out: Path | None = None) -> Path | None:
    """Locate ffmpeg on PATH, in the engine's external dir, or a local tools dir."""
    candidates: list[Path] = []
    env = os.environ.get("VNFORGE_FFMPEG")
    if env:
        candidates.append(Path(env))
    which = shutil.which("ffmpeg")
    if which:
        candidates.append(Path(which))
    candidates.append(engine / "application" / "external" / "ffmpeg.exe")
    if out is not None:
        candidates.append(out / "application" / "external" / "ffmpeg.exe")
    candidates.extend(
        [
            Path.cwd() / "tools" / "ffmpeg" / "bin" / "ffmpeg.exe",
            Path.cwd() / "tools" / "ffmpeg.exe",
            Path.cwd() / "ffmpeg.exe",
        ]
    )
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def check_engine(engine: Path) -> None:
    required = ["RaycastEngine.exe", "project.vne"]
    missing = [name for name in required if not (engine / name).exists()]
    if not (engine / "application" / "resources").is_dir():
        missing.append("application/resources")
    if missing:
        raise FileNotFoundError(f"{engine} 不像完整的 VNE 发布包，缺少：{'、'.join(missing)}")


def build(
    source: Path,
    engine: Path,
    out: Path,
    *,
    editor: bool = False,
    keep_demo: bool = False,
    title: str | None = None,
    fresh: bool = False,
    sdl_compat: bool = True,
) -> BuildResult:
    started = time.time()
    diag = Diagnostics()
    source = source.resolve()
    engine = engine.resolve()
    out = out.resolve()

    check_engine(engine)
    if out == engine:
        raise ValueError("输出目录不能等于引擎目录，请换一个 -o 路径")

    story_file = find_story(source)
    diag.file = story_file.name
    story = parse_story(story_file, diag)
    if title:
        story.title = title

    if diag.has_errors:
        return BuildResult(False, None, story.title, story_file=story_file, diagnostics=diag)

    copied_engine = _prepare_out(engine, out, fresh)
    if sdl_compat:
        _apply_sdl_compat(out, diag)
    assets_dir = source / "assets"
    imported = import_assets(
        assets_dir,
        out / "application" / "resources",
        diag,
        magick=engine / "application" / "external" / "ImageMagick" / "magick.exe",
        ffmpeg=find_ffmpeg(engine, out),
    )

    library = AssetLibrary(out / "application" / "resources")
    emitter = Emitter(story, library, diag)
    script_text = emitter.emit()

    if diag.has_errors:
        return BuildResult(False, None, story.title, len(imported), len(story.labels), _choices(story), time.time() - started, story_file, diag)

    _write_story(out, script_text, story, diag)
    if not keep_demo:
        _remove_demo_flows(out)

    _cleanup_previous(out, imported, diag)
    story_guid = _story_guid(out)
    entries = _rebuild_registry(out, diag)
    _patch_project(out, story, story_guid, entries, editor)
    _write_manifest(out, imported, story, story_guid)

    ok = not diag.has_errors
    result = BuildResult(
        ok,
        out,
        story.title,
        assets=len(imported),
        labels=len(story.labels),
        choices=_choices(story),
        seconds=time.time() - started,
        story_file=story_file,
        diagnostics=diag,
    )
    write_json(
        out / ".vnforge" / "build_report.json",
        {
            "tool_version": TOOL_VERSION,
            "ok": ok,
            "title": story.title,
            "engine": str(engine),
            "output": str(out),
            "editor_mode": editor,
            "assets_imported": len(imported),
            "labels": len(story.labels),
            "choices": result.choices,
            "seconds": round(result.seconds, 2),
            "copied_engine": copied_engine,
            "diagnostics": [
                {"level": d.level, "message": d.message, "line": d.line} for d in diag.items
            ],
        },
    )
    return result


def _choices(story: Story) -> int:
    from .script import Choice

    return sum(len(n.options) for n in story.nodes if isinstance(n, Choice))


def _prepare_out(engine: Path, out: Path, fresh: bool) -> bool:
    """Copy the engine once; later builds only refresh generated files."""
    if fresh and out.exists():
        shutil.rmtree(out)
    exe = out / "RaycastEngine.exe"
    if exe.is_file() and (out / "application" / "resources").is_dir():
        return False
    out.mkdir(parents=True, exist_ok=True)
    ignore = shutil.ignore_patterns("crash_report.log", "terminate_report.log", ".vnforge")
    shutil.copytree(engine, out, dirs_exist_ok=True, ignore=ignore)
    return True


def _apply_sdl_compat(out: Path, diag: Diagnostics) -> None:
    """Make SDL init failures non-fatal.

    VNE dev.3 asserts on SDL_Init(EVERYTHING), which aborts on machines where the
    Windows GameInput service is disabled (SDL haptic -> CoCreateInstance fails).
    Everything except gamepad/haptic still works, so downgrade it to a warning.
    """
    path = out / "application" / "application.lua"
    if not path.is_file():
        diag.warn("找不到 application/application.lua，跳过 --sdl-compat")
        return
    text = path.read_text(encoding="utf-8")
    old = "assert(sdl.Init(sdl.SubSystem.EVERYTHING) == 0, sdl.GetError())"
    if old not in text:
        return
    new = (
        "local __vnforge_sdl_ok = sdl.Init(sdl.SubSystem.EVERYTHING)\n"
        "    if __vnforge_sdl_ok ~= 0 then\n"
        '        print("[vnforge] SDL init warning: " .. tostring(sdl.GetError()))\n'
        "    end"
    )
    path.write_text(text.replace(old, new, 1), encoding="utf-8")
    saved_file = diag.file
    diag.file = None
    diag.info("已应用 SDL 兼容补丁：初始化失败时仅警告，不再退出")
    diag.file = saved_file


def _write_story(out: Path, text: str, story: Story, diag: Diagnostics) -> None:
    path = out / "application" / "resources" / "flow" / STORY_NAME
    write_text(path, text)
    meta = path.with_name(path.name + ".meta")
    write_json(meta, {"version": 1, "guid": _story_guid(out), "importer": {}})
    hide_file(meta)


def _story_guid(out: Path) -> str:
    return stable_guid("flow/" + out.as_posix() + "/" + STORY_NAME)


def _remove_demo_flows(out: Path) -> None:
    flow_dir = out / "application" / "resources" / "flow"
    if not flow_dir.is_dir():
        return
    for path in flow_dir.iterdir():
        if not path.is_file():
            continue
        if path.name in (STORY_NAME, STORY_NAME + ".meta"):
            continue
        if path.suffix.lower() in (".flow", ".vns", ".meta"):
            if path.suffix.lower() == ".meta" and not path.name.lower().endswith((".flow.meta", ".vns.meta")):
                continue
            try:
                path.unlink()
            except OSError:
                pass


def _rebuild_registry(out: Path, diag: Diagnostics) -> list[dict]:
    resources = out / "application" / "resources"
    entries: list[dict] = []
    for folder in sorted(resources.iterdir()):
        if not folder.is_dir():
            continue
        default_type = RESOURCE_DIR_TYPES.get(folder.name)
        if not default_type:
            continue
        for path in sorted(folder.rglob("*")):
            if not path.is_file() or path.suffix.lower() == ".meta":
                continue
            asset_type = default_type
            if folder.name == "save" and path.suffix.lower() != ".saveprofile":
                continue
            if not _meta_guid(path):
                meta = path.with_name(path.name + ".meta")
                write_json(
                    meta,
                    {"version": 1, "guid": stable_guid(_rel_to(out, path)), "importer": {}},
                )
                hide_file(meta)
            guid = _meta_guid(path) or stable_guid(_rel_to(out, path))
            rel = path.relative_to(resources).as_posix()
            try:
                stat = path.stat()
            except OSError as exc:
                diag.warn(f"读取资源失败：{rel}（{exc}）")
                continue
            entries.append(
                {
                    "guid": guid,
                    "type": asset_type,
                    "file_signature": {"mtime": int(stat.st_mtime), "size": stat.st_size},
                    "last_known_meta_path": f"application/resources/{rel}.meta",
                    "last_known_relative_path": rel,
                }
            )
    entries.sort(key=lambda item: (item["type"], item["last_known_relative_path"]))
    return entries


def _meta_guid(path: Path) -> str | None:
    meta = path.with_name(path.name + ".meta")
    if not meta.is_file():
        return None
    try:
        data = read_json(meta, {})
    except ValueError:
        return None
    guid = data.get("guid") if isinstance(data, dict) else None
    if isinstance(guid, str) and len(guid) == 36:
        return guid.lower()
    return None


def _rel_to(out: Path, path: Path) -> str:
    return path.relative_to(out).as_posix()


def _patch_project(out: Path, story: Story, story_guid: str, entries: list[dict], editor: bool) -> None:
    project_path = out / "project.vne"
    data = read_json(project_path)
    if not isinstance(data, dict):
        raise ValueError(f"project.vne 格式异常：{project_path}")

    guids = {entry["guid"] for entry in entries}
    icon_guid = data.get("window_icon_guid", "")
    if icon_guid and icon_guid not in guids:
        icon_guid = ""
    save_guid = data.get("save_profile_guid", "")
    if save_guid and save_guid not in guids:
        save_guid = ""
    style_guid = data.get("current_style_guid", "")
    if style_guid and style_guid not in guids:
        style_guid = ""

    data.update(
        {
            "title": story.title,
            "width_game_window": story.width,
            "height_game_window": story.height,
            "release_mode": not editor,
            "entry_flow_guid": story_guid,
            "current_flow_guid": story_guid,
            "current_text_flow_guid": story_guid if editor else "",
            "current_graph_flow_guid": "",
            "current_ui_guid": "",
            "open_flow_guid_list": [story_guid] if editor else [],
            "open_ui_guid_list": [],
            "window_icon_guid": icon_guid,
            "save_profile_guid": save_guid,
            "current_style_guid": style_guid,
            "project_guid": stable_guid("project/" + out.as_posix()),
            "project_version": data.get("project_version", "0.1.0-dev.3"),
            "release_version": "1.0.0",
            "file_description": story.title,
            "asset_registry": {"version": 1, "assets": entries},
        }
    )
    write_json(project_path, data, indent=None)


def _cleanup_previous(out: Path, imported: list[Path], diag: Diagnostics) -> None:
    manifest_path = out / ".vnforge" / "manifest.json"
    previous = read_json(manifest_path, {}) or {}
    old_files = set(previous.get("imported", []) or [])
    new_files = {str(path.relative_to(out)).replace("\\", "/") for path in imported if path.exists()}
    for rel in sorted(old_files - new_files):
        target = out / rel
        try:
            if target.is_file():
                target.unlink()
            meta = target.with_name(target.name + ".meta")
            if meta.is_file():
                meta.unlink()
        except OSError as exc:
            diag.warn(f"清理旧素材失败：{rel}（{exc}）")


def _write_manifest(out: Path, imported: list[Path], story: Story, story_guid: str) -> None:
    write_json(
        out / ".vnforge" / "manifest.json",
        {
            "tool": "vnforge",
            "tool_version": TOOL_VERSION,
            "title": story.title,
            "story_guid": story_guid,
            "imported": [str(path.relative_to(out)).replace("\\", "/") for path in imported],
            "generated": [
                f"application/resources/flow/{STORY_NAME}",
                f"application/resources/flow/{STORY_NAME}.meta",
            ],
        },
    )


def play(out: Path) -> None:
    exe = out / "RaycastEngine.exe"
    if not exe.is_file():
        raise FileNotFoundError(f"{out} 中没有 RaycastEngine.exe，请先 build")
    import subprocess

    subprocess.Popen([str(exe)], cwd=str(out))
