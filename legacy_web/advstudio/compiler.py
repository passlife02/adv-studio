"""ADVScript -> runtime program compiler (pure standard library)."""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path

TOKEN_RE = re.compile(r'"(?:\\.|[^"\\])*"|“[^”]*”|「[^」]*」|『[^』]*』|\S+')
DIALOGUE_RE = re.compile(r"^\s*([^:：]{0,24})[:：]\s*(.*)$")
OPTION_RE = re.compile(r"^\s*-\s*(.+?)\s*->\s*(.+?)\s*$")
COND_RE = re.compile(r"^\$?([A-Za-z_\u4e00-\u9fa5][\w\u4e00-\u9fa5.]*)\s*(==|!=|>=|<=|>|<)\s*(.+)$")
SET_RE = re.compile(r"^\$?([A-Za-z_\u4e00-\u9fa5][\w\u4e00-\u9fa5.]*)\s*(\+=|-=|=)\s*(.+)$")

TEXTURE_DIRS = {"bg", "background", "chara", "character", "cg", "立绘", "背景"}
AUDIO_DIRS = {"bgm", "se", "sfx", "voice", "music", "音效", "音乐"}


@dataclass
class Issue:
    level: str
    message: str
    line: int | None = None

    def as_dict(self) -> dict:
        return {"level": self.level, "message": self.message, "line": self.line}


@dataclass
class CompileResult:
    data: dict | None = None
    issues: list[Issue] = field(default_factory=list)
    used_assets: set[str] = field(default_factory=set)

    @property
    def ok(self) -> bool:
        return self.data is not None and not any(i.level == "error" for i in self.issues)


def tokenize(text: str) -> list[str]:
    tokens = []
    for m in TOKEN_RE.finditer(text):
        t = m.group(0)
        if len(t) >= 2 and t[0] in '"“‘「『' and t[-1] in '"”’」』':
            t = t[1:-1]
        tokens.append(t)
    return tokens


def split_args(tokens: list[str]):
    args, kwargs = [], {}
    for t in tokens:
        m = re.match(r"^([A-Za-z_][A-Za-z0-9_]*)=(.+)$", t, re.S)
        if m:
            kwargs[m.group(1).lower()] = m.group(2)
        else:
            args.append(t)
    return args, kwargs


def parse_value(raw: str):
    text = raw.strip()
    if len(text) >= 2 and text[0] in '"“「' and text[-1] in '"”」':
        return text[1:-1]
    low = text.lower()
    if low in ("true", "false"):
        return low == "true"
    if low in ("null", "nil", "none"):
        return None
    try:
        return int(text)
    except ValueError:
        pass
    try:
        return float(text)
    except ValueError:
        return text


def _num(value, default: float) -> float:
    try:
        return float(value)
    except (TypeError, ValueError):
        return default


def _clean_label(text: str) -> str:
    return text.strip().lstrip("#").strip()


class Compiler:
    def __init__(self, text: str, assets: list[str]):
        self.text = text
        self.issues: list[Issue] = []
        self.used: set[str] = set()
        self.assets = assets
        self.by_stem: dict[str, list[str]] = {}
        self.by_rel: dict[str, str] = {}
        for rel in assets:
            self.by_rel[rel.replace("\\", "/").casefold()] = rel
            stem = Path(rel).stem
            self.by_stem.setdefault(stem.casefold(), []).append(rel)

        self.nodes: list[dict] = []
        self.labels: dict[str, int] = {}
        self.pending: list[dict] = []
        self.cast: dict[str, str] = {}
        self.cast_scale: dict[str, float] = {}
        self.meta = {"title": "未命名游戏", "width": 1920, "height": 1080}
        self._if_stack: list[dict] = []
        self._choice_open = False

    # ---------------------------------------------------------------- helpers
    def error(self, message: str, line: int):
        self.issues.append(Issue("error", message, line))

    def warn(self, message: str, line: int):
        self.issues.append(Issue("warning", message, line))

    def resolve(self, query: str, want: str, line: int) -> str | None:
        q = query.strip().replace("\\", "/")
        key = q.casefold()
        if key in self.by_rel:
            self.used.add(self.by_rel[key])
            return self.by_rel[key]
        # full relative path without extension
        if "." in q and key in self.by_rel:
            self.used.add(self.by_rel[key])
            return self.by_rel[key]
        stem = Path(q).stem.casefold()
        for candidate in self.by_stem.get(stem, []):
            kind = _kind_of(candidate)
            if kind == want:
                self.used.add(candidate)
                return candidate
        # substring / normalized match
        norm = _norm(q)
        matches = [rel for rel in self.assets if _kind_of(rel) == want and _norm(Path(rel).stem) == norm]
        if len(matches) == 1:
            self.used.add(matches[0])
            return matches[0]
        candidates = self._suggest(q, want)
        hint = f"；相近素材：{'、'.join(candidates)}" if candidates else ""
        self.error(f"找不到{want}素材「{query}」{hint}", line)
        return None

    def _suggest(self, query: str, want: str) -> list[str]:
        import difflib

        pool = [Path(rel).stem for rel in self.assets if _kind_of(rel) == want]
        return difflib.get_close_matches(query, pool, n=4, cutoff=0.45)

    # ---------------------------------------------------------------- compile
    def compile(self) -> CompileResult:
        lines = self.text.splitlines()
        i = 0
        while i < len(lines):
            raw = lines[i]
            line = i + 1
            stripped = raw.strip()
            if not stripped or stripped.startswith(";") or stripped.startswith("//"):
                i += 1
                continue

            if stripped.startswith("@"):
                body = stripped[1:].strip()
                if body.startswith("@"):
                    body = body[1:].strip()
                name_m = re.match(r"([A-Za-z_][A-Za-z0-9_]*)", body)
                if not name_m:
                    self.error(f"无法识别的指令：{stripped}", line)
                    i += 1
                    continue
                name = name_m.group(1).lower()
                rest = body[name_m.end():].strip()

                if name in ("title", "size", "cast", "outline"):
                    self._directive(name, rest, line)
                    i += 1
                    continue

                if name == "choice":
                    i = self._parse_choice(lines, i, line)
                    continue
                if name in ("if", "elif", "else", "end"):
                    self._parse_if(name, rest, line)
                    i += 1
                    continue
                if name == "set":
                    self._parse_set(rest, line)
                    i += 1
                    continue
                self._command(name, rest, line)
                i += 1
                continue

            if stripped.startswith("#"):
                label = stripped[1:].strip()
                if not label:
                    self.error("标签名不能为空", line)
                elif re.search(r"\s", label):
                    self.error(f"标签名不能包含空格：{label}", line)
                elif label in self.labels:
                    self.error(f"重复的标签 #{label}", line)
                else:
                    self.labels[label] = len(self.nodes)
                i += 1
                continue

            if stripped.startswith("-"):
                self.error("选项必须写在 @choice 与 @end 之间", line)
                i += 1
                continue

            m = DIALOGUE_RE.match(raw)
            if m:
                role, text = m.group(1).strip(), m.group(2).strip()
                if role and (len(role) > 16 or any(ch in role for ch in "，。！？；、,.!?;()（）[]【】")):
                    role, text = "", stripped
                self.nodes.append({"t": "say", "who": role, "text": text, "line": line})
            else:
                self.nodes.append({"t": "say", "who": "", "text": stripped, "line": line})
            i += 1

        if self._if_stack:
            for frame in self._if_stack:
                self.error("有未闭合的 @if（缺少 @end）", frame["line"])
        if self._choice_open:
            self.error("有未闭合的 @choice（缺少 @end）", 0)

        for node in self.pending:
            target = node.get("target")
            if target not in self.labels:
                self.error(f"跳转目标不存在：#{target}", node.get("line", 0))
            elif node.get("t") == "_option":
                node["ref"]["target"] = self.labels[target]
            else:
                node["target"] = self.labels[target]

        if any(i.level == "error" for i in self.issues):
            return CompileResult(None, self.issues, self.used)

        if "start" not in self.labels and self.nodes:
            self.labels["start"] = 0

        data = {
            "meta": self.meta,
            "labels": self.labels,
            "nodes": [{k: v for k, v in n.items() if k != "line"} for n in self.nodes],
            "cast": self.cast,
        }
        return CompileResult(data, self.issues, self.used)

    def _directive(self, name: str, rest: str, line: int):
        args, kwargs = split_args(tokenize(rest))
        if name == "title":
            if args:
                self.meta["title"] = args[0]
        elif name == "size":
            nums = re.findall(r"\d+", rest)
            if len(nums) >= 2:
                self.meta["width"], self.meta["height"] = int(nums[0]), int(nums[1])
        elif name == "cast":
            if len(args) >= 2:
                self.cast[args[0]] = args[1]
                if "scale" in kwargs:
                    self.cast_scale[args[0]] = _num(kwargs["scale"], 0.0)
        elif name == "outline":
            pass

    def _command(self, name: str, rest: str, line: int):
        args, kwargs = split_args(tokenize(rest))

        def need(n=1) -> bool:
            if len(args) < n:
                self.error(f"@{name} 至少需要 {n} 个参数", line)
                return False
            return True

        if name == "bg":
            if not need():
                return
            src = self.resolve(args[0], "texture", line)
            if src:
                self.nodes.append({"t": "bg", "src": src, "fade": _num(kwargs.get("fade"), 0.5)})
        elif name == "show":
            if not need():
                return
            who = args[0]
            expr = args[1] if len(args) > 1 else kwargs.get("expr")
            asset_name = self.cast.get(who, who)
            src = None
            if expr:
                for pattern in (f"{asset_name}_{expr}", f"{asset_name}/{expr}", f"{asset_name}-{expr}"):
                    src = self.resolve(pattern, "texture", line)
                    if src:
                        break
            if not src:
                src = self.resolve(asset_name, "texture", line)
            if src:
                self.nodes.append({
                    "t": "show", "id": who, "src": src,
                    "pos": kwargs.get("pos", kwargs.get("position", "center")),
                    "scale": _num(kwargs["scale"], self.cast_scale.get(who, 0.0)) if "scale" in kwargs
                    else self.cast_scale.get(who, 0.0),
                    "fade": _num(kwargs.get("fade"), 0.3),
                    "line": line,
                })
        elif name == "hide":
            if need():
                self.nodes.append({"t": "hide", "id": args[0], "fade": _num(kwargs.get("fade"), 0.3)})
        elif name == "move":
            if need(2):
                self.nodes.append({"t": "move", "id": args[0], "pos": args[1], "dur": _num(kwargs.get("dur"), 0.3)})
        elif name == "bgm":
            if need():
                src = self.resolve(args[0], "audio", line)
                if src:
                    self.nodes.append({
                        "t": "bgm", "src": src,
                        "vol": _num(kwargs.get("vol", kwargs.get("volume")), 0.6),
                        "loop": str(kwargs.get("loop", "true")).lower() != "false",
                        "fade": _num(kwargs.get("fade"), 1.0),
                    })
        elif name == "se":
            if need():
                src = self.resolve(args[0], "audio", line)
                if src:
                    self.nodes.append({"t": "se", "src": src, "vol": _num(kwargs.get("vol", kwargs.get("volume")), 0.9)})
        elif name == "stopbgm":
            self.nodes.append({"t": "stopbgm", "fade": _num(kwargs.get("fade"), 0.6)})
        elif name == "wait":
            self.nodes.append({"t": "wait", "sec": _num(args[0] if args else 0.5, 0.5)})
        elif name == "click":
            self.nodes.append({"t": "pause"})
        elif name == "jump":
            if need():
                node = {"t": "jump", "target": _clean_label(args[0]), "line": line}
                self.pending.append(node)
                self.nodes.append(node)
        elif name == "ending":
            self.nodes.append({"t": "end"})
        elif name in ("style", "clearstyle"):
            pass  # 兼容 VNE 风格剧本，本运行时不需要样式资源
        elif name == "video":
            if need():
                src = self.resolve(args[0], "video", line)
                if src:
                    self.nodes.append({"t": "video", "src": src, "vol": _num(kwargs.get("vol"), 1.0)})
        else:
            self.error(f"未知命令 @{name}", line)

    def _parse_choice(self, lines: list[str], index: int, line: int) -> int:
        options = []
        self._choice_open = True
        i = index + 1
        while i < len(lines):
            s = lines[i].strip()
            lineno = i + 1
            if not s or s.startswith(";") or s.startswith("//"):
                i += 1
                continue
            if s.lower() in ("@end", "@end()"):
                self._choice_open = False
                i += 1
                break
            m = OPTION_RE.match(lines[i])
            if not m:
                self.error("选项格式应为：- \"选项文本\" -> 标签", lineno)
                i += 1
                continue
            options.append({"text": m.group(1).strip().strip('"“”'), "target": _clean_label(m.group(2)), "line": lineno})
            i += 1
        else:
            self.error("@choice 缺少 @end", line)
        if len(options) < 2:
            self.error("@choice 至少需要 2 个选项", line)
        if len(options) > 5:
            self.error("@choice 最多支持 5 个选项", line)
        node = {"t": "choice", "options": options, "line": line}
        self.nodes.append(node)
        for opt in options:
            self.pending.append({"t": "_option", "target": opt["target"], "line": opt["line"], "ref": opt})
        return i

    def _parse_if(self, name: str, rest: str, line: int):
        if name == "end":
            if not self._if_stack:
                self.error("多余的 @end", line)
                return
            frame = self._if_stack.pop()
            end = len(self.nodes)
            for jump in frame["jumps"]:
                jump["target"] = end
            if frame["if"]["target"] is None:
                frame["if"]["target"] = end
            return

        if name == "else":
            if not self._if_stack:
                self.error("@else 没有对应的 @if", line)
                return
            frame = self._if_stack[-1]
            jump = {"t": "jump", "target": None, "line": line}
            frame["jumps"].append(jump)
            self.nodes.append(jump)
            if frame["if"]["target"] is None:
                frame["if"]["target"] = len(self.nodes)
            return

        if name == "elif":
            if not self._if_stack:
                self.error("@elif 没有对应的 @if", line)
                return
            frame = self._if_stack[-1]
            jump = {"t": "jump", "target": None, "line": line}
            frame["jumps"].append(jump)
            self.nodes.append(jump)
            if frame["if"]["target"] is None:
                frame["if"]["target"] = len(self.nodes)
            cond = _parse_cond(rest.strip().strip("()"))
            if cond is None:
                self.error(f"无法解析条件：{rest}", line)
                return
            new_if = {"t": "if", "cond": cond, "target": None, "line": line}
            frame["if"] = new_if
            self.nodes.append(new_if)
            return

        cond = _parse_cond(rest.strip().strip("()"))
        if cond is None:
            self.error(f"无法解析条件：{rest}", line)
            return
        frame = {"if": {"t": "if", "cond": cond, "target": None, "line": line}, "jumps": [], "line": line}
        self.nodes.append(frame["if"])
        self._if_stack.append(frame)

    def _parse_set(self, rest: str, line: int):
        m = SET_RE.match(rest)
        if not m:
            self.error(f"@set 格式应为：@set 变量 = 值（或 += / -=）", line)
            return
        var, op, value = m.group(1), m.group(2), parse_value(m.group(3))
        if var.startswith("global."):
            var = var[7:]
        self.nodes.append({"t": "set", "var": var, "op": op, "value": value, "line": line})


def _kind_of(rel: str) -> str:
    top = rel.replace("\\", "/").split("/")[0].lower()
    if top in TEXTURE_DIRS:
        return "texture"
    if top in AUDIO_DIRS:
        return "audio"
    if top == "video":
        return "video"
    ext = Path(rel).suffix.lower()
    if ext in (".png", ".jpg", ".jpeg", ".webp", ".gif", ".avif", ".bmp"):
        return "texture"
    if ext in (".ogg", ".mp3", ".wav", ".flac", ".m4a"):
        return "audio"
    if ext in (".mp4", ".webm", ".mov"):
        return "video"
    return "other"


def _norm(text: str) -> str:
    text = text.casefold()
    for ch in (" ", "_", "-", "·", "・", "　"):
        text = text.replace(ch, "")
    return text


def _parse_cond(text: str):
    m = COND_RE.match(text)
    if m:
        var = m.group(1)
        if var.startswith("global."):
            var = var[7:]
        return {"var": var, "op": m.group(2), "value": parse_value(m.group(3))}
    m = re.match(r"^\$?([A-Za-z_\u4e00-\u9fa5][\w\u4e00-\u9fa5.]*)$", text)
    if m:
        var = m.group(1)
        if var.startswith("global."):
            var = var[7:]
        return {"var": var, "op": "truthy", "value": True}
    return None
