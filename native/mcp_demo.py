"""Tiny MCP stdio server used by ADV Studio as a demo / test fixture."""

from __future__ import annotations

import json
import sys

TOOLS = [
    {
        "name": "echo",
        "description": "原样返回输入文本，用于测试 MCP 连接",
        "inputSchema": {
            "type": "object",
            "properties": {"text": {"type": "string"}},
            "required": ["text"],
        },
    },
    {
        "name": "word_count",
        "description": "统计一段文本的字数（中文按字符）",
        "inputSchema": {
            "type": "object",
            "properties": {"text": {"type": "string"}},
            "required": ["text"],
        },
    },
    {
        "name": "outline_helper",
        "description": "根据一句梗概生成三幕式 Galgame 大纲",
        "inputSchema": {
            "type": "object",
            "properties": {"premise": {"type": "string"}},
            "required": ["premise"],
        },
    },
]


def text_result(text: str) -> dict:
    return {"content": [{"type": "text", "text": text}]}


def handle(request: dict) -> dict | None:
    method = request.get("method")
    request_id = request.get("id")
    if request_id is None:
        return None  # notification
    if method == "initialize":
        result = {
            "protocolVersion": "2024-11-05",
            "capabilities": {"tools": {"listChanged": False}},
            "serverInfo": {"name": "advstudio-demo", "version": "0.1.0"},
        }
    elif method == "tools/list":
        result = {"tools": TOOLS}
    elif method == "tools/call":
        params = request.get("params") or {}
        name = params.get("name")
        args = params.get("arguments") or {}
        if name == "echo":
            result = text_result(str(args.get("text", "")))
        elif name == "word_count":
            text = str(args.get("text", ""))
            result = text_result(f"{len(text)} 字（含标点）")
        elif name == "outline_helper":
            premise = str(args.get("premise", "")).strip() or "一个雨夜的重逢"
            result = text_result(
                f"梗概：{premise}\n\n"
                "第一幕 · 相遇\n- 日常场景，主角与另一位角色第一次产生交集。\n"
                "第二幕 · 靠近\n- 通过一个共同目标拉近距离，埋下分歧。\n"
                "第三幕 · 选择\n- 玩家在两条路线中做选择，走向不同结局。"
            )
        else:
            return {
                "jsonrpc": "2.0",
                "id": request_id,
                "error": {"code": -32601, "message": f"未知工具：{name}"},
            }
    elif method == "ping":
        result = {}
    else:
        return {
            "jsonrpc": "2.0",
            "id": request_id,
            "error": {"code": -32601, "message": f"未知方法：{method}"},
        }
    return {"jsonrpc": "2.0", "id": request_id, "result": result}


def main() -> None:
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            request = json.loads(line)
        except ValueError:
            continue
        response = handle(request)
        if response is not None:
            sys.stdout.write(json.dumps(response, ensure_ascii=False) + "\n")
            sys.stdout.flush()


if __name__ == "__main__":
    main()
