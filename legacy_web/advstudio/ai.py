"""OpenAI-compatible chat client used for script drafting."""

from __future__ import annotations

import json
import urllib.error
import urllib.request

from .compiler import Compiler

SYSTEM_PROMPT = """你是一位专业的 Galgame / 视觉小说编剧，同时熟悉 ADV Studio 的剧本格式。

请只输出剧本正文，不要解释，不要 Markdown 代码块。

剧本语法（每行一条）：
@title 标题
@size 1920 1080
@cast 显示名 立绘素材名
#标签
@bg 背景素材 [fade=0.6]
@show 角色 [表情] [pos=left|center|right|"x,y"] [scale=0.9] [fade=0.3]
@hide 角色 [fade=0.3]
@move 角色 right [dur=0.3]
@bgm 音乐素材 [loop=true] [vol=0.6] [fade=1]
@se 音效素材 [vol=0.9]
@stopbgm [fade=0.6]
@wait 0.5
@click
@set 变量 = 值  /  @set 变量 += 1
@if 变量 >= 值
@elif 变量 >= 值
@else
@end
@jump #标签
@choice
- "选项文本" -> 标签
@end
@ending

对白写法：
角色名：台词
：旁白

规则：
- 每个 @if / @choice 必须有 @end。
- @choice 2~5 个选项，目标必须是已存在的标签。
- 只使用用户提供的素材名；不要编造素材。
- 用空行分隔场景，让节奏清晰。"""


def _endpoint(base_url: str) -> str:
    base = (base_url or "").strip().rstrip("/")
    if not base:
        base = "https://api.openai.com/v1"
    if base.endswith("/chat/completions"):
        return base
    return base + "/chat/completions"


def chat(settings: dict, messages: list[dict], timeout: float = 120.0) -> str:
    ai = settings.get("ai", {})
    base_url = ai.get("base_url", "")
    api_key = ai.get("api_key", "")
    model = ai.get("model", "")
    if not model:
        raise ValueError("请先在设置里填写模型名称")
    if not api_key and "localhost" not in base_url and "127.0.0.1" not in base_url:
        raise ValueError("请先在设置里填写 API Key（Ollama 等本地模型可留空）")

    payload = json.dumps(
        {
            "model": model,
            "messages": messages,
            "temperature": float(ai.get("temperature", 0.85)),
        },
        ensure_ascii=False,
    ).encode("utf-8")
    headers = {"Content-Type": "application/json"}
    if api_key:
        headers["Authorization"] = "Bearer " + api_key
    request = urllib.request.Request(_endpoint(base_url), data=payload, headers=headers, method="POST")
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            body = json.loads(response.read().decode("utf-8"))
    except urllib.error.HTTPError as exc:
        detail = exc.read().decode("utf-8", errors="replace")[:800]
        raise RuntimeError(f"模型接口返回 {exc.code}：{detail}") from exc
    except urllib.error.URLError as exc:
        raise RuntimeError(f"无法连接模型接口：{exc.reason}") from exc

    choices = body.get("choices") or []
    if not choices:
        raise RuntimeError("模型没有返回内容：" + json.dumps(body, ensure_ascii=False)[:500])
    message = choices[0].get("message") or {}
    content = message.get("content") or choices[0].get("text") or ""
    return str(content).strip()


def _strip_fence(text: str) -> str:
    text = text.strip()
    if text.startswith("```"):
        lines = text.splitlines()
        if lines and lines[0].startswith("```"):
            lines = lines[1:]
        if lines and lines[-1].strip() == "```":
            lines = lines[:-1]
        text = "\n".join(lines)
    return text.strip()


def generate_script(settings: dict, assets: list[str], payload: dict) -> dict:
    kinds = {"bg": [], "chara": [], "bgm": [], "se": []}
    for rel in assets:
        top = rel.split("/")[0]
        if top in kinds:
            kinds[top].append(rel.split("/", 1)[1].rsplit(".", 1)[0])
    outline = (payload.get("outline") or "").strip()
    characters = (payload.get("characters") or "").strip()
    tone = (payload.get("tone") or "温柔、细腻、有画面感").strip()
    chapters = payload.get("chapters") or "1"

    user = f"""请根据下面的设定写一章可玩的 ADV 剧本。

故事梗概 / 大纲：
{outline or "（作者没有填写，请自行设计一个 10 分钟左右的短篇）"}

角色设定：
{characters or "（请自行设计 2~3 个角色）"}

风格：{tone}
篇幅：约 {chapters} 章，1200~2000 字，包含至少 2 个选择分支和 2 个不同结局。

可用素材（只能使用这些名字）：
背景：{', '.join(kinds['bg']) or '（没有背景素材，可省略 @bg）'}
立绘：{', '.join(kinds['chara']) or '（没有立绘素材，可省略 @show）'}
音乐：{', '.join(kinds['bgm']) or '（没有音乐素材，可省略 @bgm）'}
音效：{', '.join(kinds['se']) or '（没有音效素材，可省略 @se）'}

请直接输出完整剧本。"""

    messages = [
        {"role": "system", "content": SYSTEM_PROMPT},
        {"role": "user", "content": user},
    ]
    raw = _strip_fence(chat(settings, messages))
    compiler = Compiler(raw, assets)
    result = compiler.compile()
    return {
        "script": raw,
        "issues": [i.as_dict() for i in result.issues],
        "ok": result.ok,
    }
