"""Command line interface."""

from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

from . import __version__
from .builder import build, check_engine, find_engine, find_ffmpeg, find_story, play
from .demo import create_sample
from .diagnostics import Diagnostics
from .script import parse_story
from .util import human_size, relaunch_utf8_console

RESET = "\033[0m"
BOLD = "\033[1m"
GREEN = "\033[32m"
YELLOW = "\033[33m"
RED = "\033[31m"
CYAN = "\033[36m"
DIM = "\033[2m"


def _color(text: str, color: str) -> str:
    if not sys.stdout.isatty():
        return text
    return f"{color}{text}{RESET}"


def _header(text: str) -> None:
    print()
    print(_color("  " + text, BOLD))


def _print_diags(diag: Diagnostics) -> None:
    if not diag.items:
        return
    print()
    print(_color("  诊断", BOLD))
    for item in diag.items:
        color = {"error": RED, "warning": YELLOW}.get(item.level)
        line = item.render()
        print(_color(line, color) if color else line)


def cmd_init(args: argparse.Namespace) -> int:
    target = Path(args.dir).resolve()
    target.mkdir(parents=True, exist_ok=True)
    print(_color(f"  正在生成示例工程：{target}", CYAN))
    created = create_sample(target, force=args.force)
    if not created:
        print(_color("  目录中已存在示例文件，未覆盖（加 --force 可重建）", YELLOW))
    else:
        print(_color(f"  已创建 {len(created)} 个文件", GREEN))
    print()
    print("  下一步：")
    print(f"    python -m vnforge build \"{target}\" --engine <VNE目录> -o dist\\{target.name}")
    print(f"    python -m vnforge play dist\\{target.name}")
    return 0


def cmd_check(args: argparse.Namespace) -> int:
    source = Path(args.source).resolve()
    story_file = find_story(source)
    diag = Diagnostics()
    story = parse_story(story_file, diag)
    _header(f"检查剧本：{story_file.name}")
    print(f"  标题：{story.title}    分辨率：{story.width}x{story.height}")
    print(f"  标签 {len(story.labels)} 个，节点 {len(story.nodes)} 个")
    _print_diags(diag)
    if args.engine:
        engine = find_engine(args.engine)
        check_engine(engine)
        print(_color(f"  引擎：{engine}", DIM))
    if diag.has_errors:
        print()
        print(_color("  检查未通过", RED))
        return 1
    print()
    print(_color("  语法检查通过（素材匹配在 build 时校验）", GREEN))
    return 0


def cmd_doctor(args: argparse.Namespace) -> int:
    import platform

    from .util import read_json

    _header("环境检查")
    print(f"  Python：{platform.python_version()}  ({sys.executable})")
    try:
        engine = find_engine(args.engine)
        check_engine(engine)
        version = (read_json(engine / "project.vne", {}) or {}).get("project_version", "未知")
        print(f"  VNE 引擎：{_color('✓', GREEN)} {engine}  (project_version={version})")
    except Exception as exc:  # noqa: BLE001
        print(f"  VNE 引擎：{_color('✗', RED)} {exc}")
        return 1

    magick = engine / "application" / "external" / "ImageMagick" / "magick.exe"
    print(f"  ImageMagick：{_color('✓', GREEN) if magick.is_file() else _color('✗', RED)} {magick}")

    ffmpeg = find_ffmpeg(engine)
    if ffmpeg:
        print(f"  FFmpeg：{_color('✓', GREEN)} {ffmpeg}")
    else:
        print(f"  FFmpeg：{_color('可选', YELLOW)} 未找到（只有 m4a/aac/opus 素材需要）")
        print("    放到 application/external/ffmpeg.exe，或把 ffmpeg 加入 PATH 即可")

    enigma = engine / "application" / "external" / "EnigmaVirtualBox" / "enigmavbconsole.exe"
    if enigma.is_file():
        print(f"  Enigma Virtual Box：{_color('✓', GREEN)} {enigma}")
    else:
        print(f"  Enigma Virtual Box：{_color('可选', YELLOW)} 未安装（只有单文件发布需要，可忽略）")

    print()
    print(_color("  结论：以上“可选”项都不影响把游戏做出来和打包成文件夹发布。", DIM))
    return 0


def cmd_build(args: argparse.Namespace) -> int:
    source = Path(args.source).resolve()
    engine = find_engine(args.engine)
    out = Path(args.out).resolve() if args.out else (Path.cwd() / "dist" / source.name).resolve()

    _header("自动构建 Galgame")
    print(f"  源工程：{source}")
    print(f"  引擎：  {engine}")
    print(f"  输出：  {out}")
    print(f"  模式：  {'编辑器工程' if args.editor else '直接游玩（release）'}")

    result = build(
        source,
        engine,
        out,
        editor=args.editor,
        keep_demo=args.keep_demo,
        title=args.title,
        fresh=args.fresh,
        sdl_compat=args.sdl_compat,
    )
    _print_diags(result.diagnostics)

    if not result.ok or result.out is None:
        print()
        print(_color(f"  构建失败（{len(result.diagnostics.errors)} 个错误）", RED))
        return 1

    print()
    print(_color(f"  构建完成：{result.title}", GREEN))
    print(f"  素材 {result.assets} 个 · 标签 {result.labels} 个 · 选项 {result.choices} 个 · 用时 {result.seconds:.1f}s")
    print(f"  输出目录：{_color(str(result.out), CYAN)}")
    exe = result.out / "RaycastEngine.exe"
    if exe.is_file():
        print(f"  体积：{human_size(_dir_size(result.out))}")
        print()
        print("  运行：")
        print(f"    {exe}")
        print(f"    python -m vnforge play \"{result.out}\"")
        if args.editor:
            print()
            print("  编辑器已打开生成的剧本，按 F5 调试。")
    return 0


def cmd_play(args: argparse.Namespace) -> int:
    out = Path(args.out).resolve()
    play(out)
    print(_color(f"  已启动：{out / 'RaycastEngine.exe'}", GREEN))
    return 0


def cmd_version(_args: argparse.Namespace) -> int:
    print(f"vnforge {__version__}")
    return 0


def _dir_size(path: Path) -> int:
    total = 0
    for item in path.rglob("*"):
        if item.is_file():
            try:
                total += item.stat().st_size
            except OSError:
                pass
    return total


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="vnforge",
        description="把图片、音乐和纯文本剧本自动打包成可交互的 VoidNovelEngine 视觉小说",
    )
    parser.add_argument("--version", action="version", version=f"vnforge {__version__}")
    sub = parser.add_subparsers(dest="command")

    p_init = sub.add_parser("init", help="创建一个可运行的示例输入工程")
    p_init.add_argument("dir", nargs="?", default="my_game")
    p_init.add_argument("--force", action="store_true", help="覆盖已有示例文件")
    p_init.set_defaults(func=cmd_init)

    p_check = sub.add_parser("check", help="只检查剧本语法")
    p_check.add_argument("source")
    p_check.add_argument("--engine")
    p_check.set_defaults(func=cmd_check)

    p_doctor = sub.add_parser("doctor", help="检查引擎和转码工具是否齐全")
    p_doctor.add_argument("--engine")
    p_doctor.set_defaults(func=cmd_doctor)

    p_build = sub.add_parser("build", help="生成可运行的 VNE 工程")
    p_build.add_argument("source", nargs="?", default=".")
    p_build.add_argument("--engine", help="VNE 发布包目录（含 RaycastEngine.exe）")
    p_build.add_argument("-o", "--out", help="输出目录，默认 dist/<工程名>")
    p_build.add_argument("--editor", action="store_true", help="生成编辑器工程（可继续在 VNE 里改）")
    p_build.add_argument("--keep-demo", action="store_true", help="保留引擎自带的演示流程")
    p_build.add_argument("--title", help="覆盖标题")
    p_build.add_argument("--fresh", action="store_true", help="删除输出目录后重新复制引擎")
    p_build.add_argument(
        "--no-sdl-compat",
        dest="sdl_compat",
        action="store_false",
        help="保持引擎原样：SDL 初始化失败时直接退出（默认会自动降级为警告）",
    )
    p_build.set_defaults(func=cmd_build, sdl_compat=True)

    p_play = sub.add_parser("play", help="启动已构建的游戏")
    p_play.add_argument("out")
    p_play.set_defaults(func=cmd_play)
    return parser


def main(argv: list[str] | None = None) -> int:
    relaunch_utf8_console()
    parser = build_parser()
    args = parser.parse_args(argv)
    if not getattr(args, "func", None):
        parser.print_help()
        return 0
    started = time.time()
    try:
        code = args.func(args)
    except (FileNotFoundError, ValueError) as exc:
        print(_color(f"  错误：{exc}", RED))
        return 2
    if args.command == "build":
        print(_color(f"  总耗时 {time.time() - started:.1f}s", DIM))
    return code
