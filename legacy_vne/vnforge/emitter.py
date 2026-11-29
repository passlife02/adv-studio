"""Emit VoidNovelEngine .vns script from the parsed story."""

from __future__ import annotations

from pathlib import Path

from .assets import Asset, AssetLibrary
from .diagnostics import Diagnostics
from .script import Choice, Cmd, Jump, Label, Node, Say, Story
from .util import image_size

POSITION_ALIASES = {
    "left": "left",
    "l": "left",
    "左": "left",
    "center": "center",
    "centre": "center",
    "middle": "center",
    "mid": "center",
    "中": "center",
    "right": "right",
    "r": "right",
    "右": "right",
}


def q(text: str) -> str:
    return '"' + str(text).replace('"', '\\"').replace("\r", " ").replace("\n", " ") + '"'


def fnum(value: float) -> str:
    return f"{float(value):g}"


class Emitter:
    def __init__(self, story: Story, lib: AssetLibrary, diag: Diagnostics):
        self.story = story
        self.lib = lib
        self.diag = diag
        self.out: list[str] = []
        self.shown: dict[str, str] = {}
        self.vars: dict[str, str] = {}
        self.bgm_token = False
        self.style_done = False
        self.label_seen: set[str] = set()
        self._start_needed = "start" not in story.labels

    # ---------------------------------------------------------------- helpers
    def _emit(self, line: str = "") -> None:
        self.out.append(line)

    def _resolve(self, asset_type: str, query: str, line: int, label: str) -> Asset | None:
        asset = self.lib.resolve(asset_type, query, self.diag, line)
        if asset is None:
            return None
        return asset

    def _texture_ref(self, asset: Asset) -> str:
        return f'&texture({q(asset.key)})'

    def _audio_ref(self, asset: Asset) -> str:
        return f'&audio({q(asset.key)})'

    def _video_ref(self, asset: Asset) -> str:
        return f'&video({q(asset.key)})'

    def _style_ref(self, asset: Asset) -> str:
        return f'&style({q("style/" + asset.rel)})'

    def _cast_lookup(self, name: str) -> tuple[str, str, float | None]:
        entry = self.story.cast.get(name)
        if entry:
            return entry.display, entry.asset, entry.scale
        return name, name, None

    def _check_kwargs(self, cmd: Cmd, allowed: set[str]) -> None:
        for key in cmd.kwargs:
            if key not in allowed:
                self.diag.error(
                    f"@{cmd.name} 不支持参数 {key}（可用：{', '.join(sorted(allowed)) or '无'}）",
                    cmd.line,
                )

    def _float(self, cmd: Cmd, key: str, default: float) -> float:
        raw = cmd.kwargs.get(key)
        if raw is None:
            return default
        try:
            return float(raw)
        except ValueError:
            self.diag.error(f"@{cmd.name} 参数 {key} 需要数字，收到 {raw!r}", cmd.line)
            return default

    def _bool(self, cmd: Cmd, key: str, default: bool) -> bool:
        raw = cmd.kwargs.get(key)
        if raw is None:
            return default
        return str(raw).strip().lower() not in ("false", "0", "no", "off", "否")

    def _sprite_var(self, display: str) -> str:
        if display not in self.vars:
            self.vars[display] = f"chara_{len(self.vars) + 1}"
        return self.vars[display]

    def _sprite_position(self, asset: Asset, scale: float, pos: str) -> tuple[int, int]:
        size = image_size(asset.path) or (800, 1000)
        sw, sh = size[0] * scale, size[1] * scale
        width, height = self.story.width, self.story.height
        pos = pos.strip()
        key = POSITION_ALIASES.get(pos.casefold(), None)
        if key is None and pos.startswith("(") and pos.endswith(")"):
            try:
                x_str, y_str = pos[1:-1].split(",")
                return int(float(x_str)), int(float(y_str))
            except ValueError:
                pass
        if key is None and "," in pos:
            try:
                x_str, y_str = pos.split(",", 1)
                return int(float(x_str)), int(float(y_str))
            except ValueError:
                pass
        if key is None:
            self.diag.warn(f"未知的立绘位置 {pos!r}，按 center 处理")
            key = "center"

        margin = int(width * 0.03)
        y = int(height - sh + height * 0.02)
        if y < 0:
            y = int(height * 0.02)
        if key == "left":
            x = margin
        elif key == "right":
            x = width - int(sw) - margin
        else:
            x = (width - int(sw)) // 2
        return int(x), y

    # ---------------------------------------------------------------- emit
    def emit(self) -> str:
        story = self.story
        self._emit(f'@@outline({q(story.outline or story.title)})')
        self._emit("")

        if self._start_needed:
            self._emit("#start")
            self._emit_style(None)

        for node in story.nodes:
            if isinstance(node, Label):
                self._emit("")
                self._emit(f"#{node.name}")
                self.label_seen.add(node.name)
                if node.name == "start":
                    self._emit_style(node)
            elif isinstance(node, Say):
                self._emit_say(node)
            elif isinstance(node, Choice):
                self._emit_choice(node)
            elif isinstance(node, Jump):
                self._emit(f"@jump(#{node.target.lstrip('#')})")
                self._emit("")
            elif isinstance(node, Cmd):
                self._emit_cmd(node)

        self._emit("")
        return "\n".join(self.out) + "\n"

    def _emit_style(self, _node) -> None:
        if self.style_done or not self.story.style:
            return
        asset = self.lib.resolve("style", self.story.style, None)
        if not asset:
            self.diag.warn(
                f"找不到样式资源 {self.story.style!r}，已跳过 @set_style；"
                "游戏仍可运行，但对话框会使用引擎默认表现"
            )
            self.style_done = True
            return
        self._emit(f"@set_style({self._style_ref(asset)})")
        self.style_done = True

    def _emit_say(self, node: Say) -> None:
        self._emit(f"@show_dialog_box({q(node.role)}, {q(node.text)}, wait: true)")

    def _emit_choice(self, node: Choice) -> None:
        self._emit("@choice()")
        for option in node.options:
            self._emit(f"    - {q(option.text)} -> #{option.target.lstrip('#')}")
        self._emit("@end")

    def _emit_cmd(self, cmd: Cmd) -> None:
        name = cmd.name.lower()
        if name == "delay":
            name = "wait"
        handler = getattr(self, f"_cmd_{name}", None)
        if handler is None:
            self.diag.error(f"未知命令：@{name}", cmd.line)
            return
        handler(cmd)

    # ---------------------------------------------------------------- commands
    def _need(self, cmd: Cmd, count: int = 1):
        if len(cmd.args) < count:
            self.diag.error(f"@{cmd.name} 至少需要 {count} 个参数", cmd.line)
            return False
        return True

    def _cmd_bg(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"fade", "fade_time", "wait", "shader"})
        if not self._need(cmd):
            return
        asset = self._resolve("texture", cmd.args[0], cmd.line, "bg")
        if not asset:
            return
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.35))
        wait = self._bool(cmd, "wait", False)
        shader = cmd.kwargs.get("shader")
        extra = ""
        if shader:
            shader_asset = self._resolve("shader", shader, cmd.line, "bg")
            if shader_asset:
                extra = f', shader: &shader({q("shader/" + shader_asset.rel)})'
        self._emit(
            f"@switch_background({self._texture_ref(asset)}, fade_time: {fnum(fade)}, wait: {str(wait).lower()}{extra})"
        )

    def _cmd_bgm(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"loop", "vol", "volume", "fade", "fade_time"})
        if not self._need(cmd):
            return
        asset = self._resolve("audio", cmd.args[0], cmd.line, "bgm")
        if not asset:
            return
        loop = self._bool(cmd, "loop", True)
        vol = self._float(cmd, "vol", self._float(cmd, "volume", 0.6))
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.8))
        self._emit(
            f"@play_audio({self._audio_ref(asset)}, loop: {str(loop).lower()}, volume: {fnum(vol)}, "
            f"fade_time: {fnum(fade)}) -> token:$bgm_token"
        )
        self.bgm_token = True

    def _cmd_se(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"vol", "volume", "fade", "fade_time"})
        if not self._need(cmd):
            return
        asset = self._resolve("audio", cmd.args[0], cmd.line, "se")
        if not asset:
            return
        vol = self._float(cmd, "vol", self._float(cmd, "volume", 0.9))
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.0))
        self._emit(
            f"@play_audio({self._audio_ref(asset)}, loop: false, volume: {fnum(vol)}, fade_time: {fnum(fade)})"
        )

    def _cmd_stopbgm(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"fade", "fade_time"})
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.6))
        if self.bgm_token:
            self._emit(f"@stop_audio($bgm_token, fade_time: {fnum(fade)})")
        else:
            self.diag.warn("@stopbgm 之前没有播放过 BGM，改为停止全部音频", cmd.line)
            self._emit(f"@stop_all_audio({fnum(fade)})")

    def _cmd_stopall(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"fade", "fade_time"})
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.6))
        self._emit(f"@stop_all_audio({fnum(fade)})")
        self.bgm_token = False

    def _cmd_wait(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        seconds = 0.5
        if cmd.args:
            try:
                seconds = float(cmd.args[0])
            except ValueError:
                self.diag.error(f"@wait 需要数字秒数，收到 {cmd.args[0]!r}", cmd.line)
        self._emit(f"@delay({fnum(seconds)})")

    def _cmd_click(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        self._emit("@wait_interaction(true)")

    def _cmd_video(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"vol", "volume"})
        if not self._need(cmd):
            return
        asset = self._resolve("video", cmd.args[0], cmd.line, "video")
        if not asset:
            return
        vol = self._float(cmd, "vol", self._float(cmd, "volume", 1.0))
        self._emit(f"@play_video({self._video_ref(asset)}, volume: {fnum(vol)})")

    def _cmd_show(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"expr", "pos", "position", "scale", "fade", "fade_time", "wait"})
        if not self._need(cmd):
            return
        display = cmd.args[0]
        expression = None
        if len(cmd.args) > 1:
            expression = cmd.args[1]
        expression = cmd.kwargs.get("expr", expression)
        display_name, asset_name, cast_scale = self._cast_lookup(display)
        asset = self.lib.resolve_character(display_name, asset_name, expression, self.diag, cmd.line)
        if not asset:
            return
        scale = self._float(cmd, "scale", cast_scale if cast_scale is not None else 0.0)
        if scale <= 0:
            size = image_size(asset.path) or (800, 1000)
            scale = min(1.0, self.story.height * 0.96 / size[1]) if size[1] else 1.0
        pos = cmd.kwargs.get("pos", cmd.kwargs.get("position", "center"))
        x, y = self._sprite_position(asset, scale, pos)
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.3))
        var = self._sprite_var(display_name)
        if display_name in self.shown:
            self.diag.warn(f"角色「{display_name}」重复登场，会叠加一张立绘；如需换装请先 @hide", cmd.line)
        self.shown[display_name] = var
        self._emit(
            f"@add_foreground({self._texture_ref(asset)}, scale: {fnum(scale)}, position: ({x}, {y}), "
            f"fade_time: {fnum(fade)}, wait: false) -> foreground:${var}"
        )

    def _cmd_hide(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"fade", "fade_time", "wait"})
        if not self._need(cmd):
            return
        display = cmd.args[0]
        var = self.shown.pop(display, None) or self.vars.get(display)
        if not var:
            self.diag.warn(f"@hide 找不到已登场的角色「{display}」", cmd.line)
            return
        fade = self._float(cmd, "fade", self._float(cmd, "fade_time", 0.3))
        self._emit(f"@remove_foreground(${var}, fade_time: {fnum(fade)}, wait: false)")

    def _cmd_move(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"dur", "duration", "to", "wait"})
        if not self._need(cmd, 2):
            return
        display = cmd.args[0]
        var = self.vars.get(display)
        if not var:
            self.diag.error(f"@move 的角色「{display}」还没有用 @show 登场", cmd.line)
            return
        asset = None
        display_name, asset_name, _ = self._cast_lookup(display)
        asset = self.lib.resolve_character(display_name, asset_name, None, self.diag, cmd.line)
        pos = cmd.kwargs.get("to", cmd.args[1])
        scale = 1.0
        if display in self.shown:
            # 用首次登场时的缩放估算位置
            for line in reversed(self.out):
                if f"foreground:${var}" in line and "scale:" in line:
                    try:
                        scale = float(line.split("scale:")[1].split(",")[0])
                    except ValueError:
                        scale = 1.0
                    break
        x, y = self._sprite_position(asset, scale, pos) if asset else (0, 0)
        dur = self._float(cmd, "dur", self._float(cmd, "duration", 0.3))
        wait = self._bool(cmd, "wait", False)
        self._emit(f"@move_foreground(${var}, ({x}, {y}), {fnum(dur)}, wait: {str(wait).lower()})")

    def _cmd_jump(self, cmd: Cmd) -> None:
        if not self._need(cmd):
            return
        self._emit(f"@jump(#{cmd.args[0].lstrip('#')})")
        self._emit("")

    def _cmd_scene(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        if not self._need(cmd):
            return
        target = cmd.args[0].replace("\\", "/")
        if not target.lower().endswith((".vns", ".flow")):
            target = f"flow/{target}".replace("//", "/")
            if not Path(target).suffix:
                target += ".vns"
        self._emit(f'@scene({q(target)})')

    def _cmd_style(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        name = cmd.args[0] if cmd.args else self.story.style
        asset = self._resolve("style", name, cmd.line, "style")
        if asset:
            self._emit(f"@set_style({self._style_ref(asset)})")
            self.style_done = True

    def _cmd_clearstyle(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        self._emit("@clear_style()")

    def _cmd_ending(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, set())
        self._emit("@stop_all_audio(0.6)")
        self._emit("@clear_style()")
        self._emit("")

    def _cmd_subtitle(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"text", "char_interval", "bottom", "wait", "size"})
        if not self._need(cmd):
            return
        text = cmd.args[0]
        self._emit(f'@show_subtitle({q(text)}, char_interval: {fnum(self._float(cmd, "char_interval", 0.03))})')

    def _cmd_letterbox(self, cmd: Cmd) -> None:
        self._check_kwargs(cmd, {"height", "fade", "on", "off", "wait"})
        on = self._bool(cmd, "on", True)
        height = self._float(cmd, "height", 120)
        fade = self._float(cmd, "fade", 0.5)
        if on:
            self._emit(f"@show_letterboxing({fnum(height)}, {fnum(fade)}, false)")
        else:
            self._emit(f"@hide_letterboxing({fnum(fade)}, false)")
