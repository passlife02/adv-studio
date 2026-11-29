"""Parse a writer-friendly .story script into an AST."""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path

from .diagnostics import Diagnostics
from .util import read_text

TOKEN_RE = re.compile(r'"(?:\\.|[^"\\])*"|“[^”]*”|「[^」]*」|『[^』]*』|\S+')
DIALOGUE_RE = re.compile(r"^\s*([^:：]{0,24})[:：]\s*(.*)$")
OPTION_RE = re.compile(r"^\s*-\s*(.+?)\s*->\s*(.+?)\s*$")
BAD_ROLE_CHARS = set("，。！？；、,.!?;()（）[]【】")

VALID_COMMANDS = {
    "bg",
    "bgm",
    "se",
    "stopbgm",
    "stopall",
    "wait",
    "delay",
    "click",
    "video",
    "show",
    "hide",
    "move",
    "jump",
    "scene",
    "style",
    "clearstyle",
    "ending",
    "subtitle",
    "letterbox",
}


@dataclass
class Node:
    line: int


@dataclass
class Say(Node):
    role: str
    text: str


@dataclass
class Cmd(Node):
    name: str
    args: list[str] = field(default_factory=list)
    kwargs: dict[str, str] = field(default_factory=dict)


@dataclass
class ChoiceOption:
    text: str
    target: str


@dataclass
class Choice(Node):
    options: list[ChoiceOption] = field(default_factory=list)


@dataclass
class Jump(Node):
    target: str


@dataclass
class Label(Node):
    name: str


@dataclass
class CastEntry:
    display: str
    asset: str
    scale: float | None = None


@dataclass
class Story:
    title: str = ""
    width: int = 1920
    height: int = 1080
    outline: str = ""
    style: str = "main.style"
    cast: dict[str, CastEntry] = field(default_factory=dict)
    nodes: list[Node] = field(default_factory=list)
    labels: dict[str, Label] = field(default_factory=dict)
    source: Path | None = None

    def label_names(self) -> list[str]:
        return list(self.labels.keys())

    def has_label(self, name: str) -> bool:
        return name.lstrip("#") in self.labels


def tokenize(text: str) -> list[str]:
    tokens: list[str] = []
    for match in TOKEN_RE.finditer(text):
        token = match.group(0)
        if len(token) >= 2 and token[0] in '"“‘「『' and token[-1] in '"”’」』':
            token = token[1:-1]
        tokens.append(token)
    return tokens


def split_args(tokens: list[str]) -> tuple[list[str], dict[str, str]]:
    args: list[str] = []
    kwargs: dict[str, str] = {}
    for token in tokens:
        m = re.match(r"^([A-Za-z_][A-Za-z0-9_]*)=(.*)$", token, re.S)
        if m:
            kwargs[m.group(1).lower()] = m.group(2)
        else:
            args.append(token)
    return args, kwargs


def _clean_label(text: str) -> str:
    return text.strip().lstrip("#").strip()


def parse_story(path: Path, diag: Diagnostics) -> Story:
    diag.file = path.name
    raw = read_text(path)
    lines = raw.splitlines()
    story = Story(source=path)
    i = 0

    while i < len(lines):
        line = lines[i]
        stripped = line.strip()
        lineno = i + 1

        if not stripped or stripped.startswith(";") or stripped.startswith("//"):
            i += 1
            continue

        if stripped.startswith("#"):
            name = stripped[1:].strip()
            if not name:
                diag.error("标签名不能为空", lineno)
            elif re.search(r"\s", name):
                diag.error(f"标签名不能包含空格：{name!r}", lineno)
            elif name in story.labels:
                diag.error(f"重复的标签 #{name}", lineno)
            else:
                story.labels[name] = Label(lineno, name)
                story.nodes.append(Label(lineno, name))
            i += 1
            continue

        if stripped.startswith("@@"):
            directive = stripped[2:]
            _parse_directive(directive, story, diag, lineno)
            i += 1
            continue

        if stripped.startswith("@"):
            body = stripped[1:]
            name_match = re.match(r"([A-Za-z_][A-Za-z0-9_]*)\s*(.*)$", body, re.S)
            if not name_match:
                diag.error(f"无法识别的指令：{stripped}", lineno)
                i += 1
                continue
            name = name_match.group(1).lower()
            rest = name_match.group(2).strip()

            if name in {"title", "size", "outline", "cast", "style"}:
                _parse_directive(body, story, diag, lineno)
                i += 1
                continue

            if name == "choice":
                if rest:
                    diag.warn("@choice 的参数会被忽略，请在选项前用对白/字幕给出提示", lineno)
                options: list[ChoiceOption] = []
                i += 1
                closed = False
                while i < len(lines):
                    option_line = lines[i]
                    option_stripped = option_line.strip()
                    option_lineno = i + 1
                    if not option_stripped or option_stripped.startswith(";") or option_stripped.startswith("//"):
                        i += 1
                        continue
                    if option_stripped.lower() in ("@end", "@end()"):
                        closed = True
                        i += 1
                        break
                    m = OPTION_RE.match(option_line)
                    if not m:
                        diag.error("选项行格式应为：- \"选项文本\" -> 标签", option_lineno)
                        i += 1
                        continue
                    text = m.group(1).strip().strip('"').strip("“”").strip()
                    target = _clean_label(m.group(2))
                    options.append(ChoiceOption(text, target))
                    i += 1
                if not closed:
                    diag.error("@choice 缺少 @end", lineno)
                if len(options) < 2:
                    diag.error(f"@choice 至少需要 2 个选项（当前 {len(options)} 个）", lineno)
                elif len(options) > 5:
                    diag.error(f"@choice 最多支持 5 个选项（当前 {len(options)} 个）", lineno)
                story.nodes.append(Choice(lineno, options))
                continue

            if name == "end":
                diag.error("多余的 @end", lineno)
                i += 1
                continue

            args, kwargs = split_args(tokenize(rest))
            story.nodes.append(Cmd(lineno, name, args, kwargs))
            i += 1
            continue

        if stripped.startswith("-"):
            diag.error("选项行必须写在 @choice 与 @end 之间", lineno)
            i += 1
            continue

        m = DIALOGUE_RE.match(line)
        if m:
            role = m.group(1).strip()
            text = m.group(2).strip()
            if role and (len(role) > 16 or any(ch in BAD_ROLE_CHARS for ch in role) or " " in role):
                role = ""
                text = stripped
            story.nodes.append(Say(lineno, role, text))
            i += 1
            continue

        story.nodes.append(Say(lineno, "", stripped))
        i += 1

    if not story.title:
        story.title = path.parent.name or path.stem
    if not story.outline:
        story.outline = story.title

    _validate(story, diag)
    return story


def _parse_directive(body: str, story: Story, diag: Diagnostics, lineno: int) -> None:
    name_match = re.match(r"([A-Za-z_][A-Za-z0-9_]*)\s*(.*)$", body, re.S)
    if not name_match:
        diag.error(f"无法识别的编译指令：@@{body}", lineno)
        return
    name = name_match.group(1).lower()
    rest = name_match.group(2).strip()
    args, kwargs = split_args(tokenize(rest))

    if name == "title":
        story.title = kwargs.get("text") or (args[0] if args else story.title)
    elif name == "outline":
        story.outline = kwargs.get("title") or kwargs.get("name") or (args[0] if args else story.outline)
    elif name == "style":
        story.style = args[0] if args else "main.style"
        if story.style.lower() in ("none", "off", "false"):
            story.style = ""
    elif name == "size":
        if args and "x" in args[0].lower():
            left, right = re.split("[xX]", args[0], maxsplit=1)
            try:
                story.width, story.height = int(left), int(right)
            except ValueError:
                diag.error(f"无法解析分辨率：{rest}", lineno)
        elif len(args) >= 2:
            try:
                story.width, story.height = int(args[0]), int(args[1])
            except ValueError:
                diag.error(f"无法解析分辨率：{rest}", lineno)
        else:
            diag.error("@size 用法：@size 1920x1080", lineno)
        if story.width < 320 or story.height < 240:
            diag.error(f"分辨率过小：{story.width}x{story.height}", lineno)
    elif name == "cast":
        if len(args) < 2:
            diag.error("@cast 用法：@cast 显示名 立绘素材名 [scale=0.9]", lineno)
            return
        display, asset = args[0], args[1]
        scale = None
        if "scale" in kwargs:
            try:
                scale = float(kwargs["scale"])
            except ValueError:
                diag.error(f"scale 不是数字：{kwargs['scale']}", lineno)
        story.cast[display] = CastEntry(display, asset, scale)
    else:
        diag.error(f"未知的编译指令：@{name}", lineno)


def _validate(story: Story, diag: Diagnostics) -> None:
    for node in story.nodes:
        if isinstance(node, Jump):
            target = node.target.lstrip("#")
            if target not in story.labels:
                diag.error(f"@jump 指向不存在的标签：#{target}", node.line)
        elif isinstance(node, Choice):
            for option in node.options:
                if option.target not in story.labels:
                    diag.error(f"选项「{option.text}」指向不存在的标签：#{option.target}", node.line)
        elif isinstance(node, Cmd) and node.name == "scene":
            if not node.args:
                diag.error("@scene 需要一个流程文件路径", node.line)
        elif isinstance(node, Cmd) and node.name not in VALID_COMMANDS:
            diag.error(f"未知命令 @{node.name}（可用命令见 README 命令表）", node.line)
