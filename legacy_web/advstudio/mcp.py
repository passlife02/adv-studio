"""Minimal MCP (Model Context Protocol) stdio client."""

from __future__ import annotations

import json
import os
import queue
import subprocess
import sys
import threading
import time


class McpError(RuntimeError):
    pass


class StdioClient:
    def __init__(self, config: dict):
        command = config.get("command") or "python"
        if command in ("python", "python3") and sys.executable:
            command = sys.executable
        args = config.get("args") or []
        env = os.environ.copy()
        for key, value in (config.get("env") or {}).items():
            env[str(key)] = str(value)
        cwd = config.get("cwd") or None
        try:
            self.proc = subprocess.Popen(
                [command, *args],
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                encoding="utf-8",
                errors="replace",
                bufsize=1,
                cwd=cwd,
                env=env,
            )
        except OSError as exc:
            raise McpError(f"无法启动 MCP 服务：{exc}") from exc
        self._queue: queue.Queue = queue.Queue()
        self._id = 0
        self._reader = threading.Thread(target=self._read_loop, daemon=True)
        self._reader.start()

    def _read_loop(self) -> None:
        assert self.proc.stdout is not None
        for line in self.proc.stdout:
            line = line.strip()
            if not line:
                continue
            try:
                self._queue.put(json.loads(line))
            except ValueError:
                continue

    def _send(self, message: dict) -> None:
        if not self.proc.stdin:
            raise McpError("MCP 进程已关闭")
        self.proc.stdin.write(json.dumps(message, ensure_ascii=False) + "\n")
        self.proc.stdin.flush()

    def _request(self, method: str, params: dict | None = None, timeout: float = 30.0):
        self._id += 1
        request_id = self._id
        self._send({"jsonrpc": "2.0", "id": request_id, "method": method, "params": params or {}})
        deadline = time.time() + timeout
        while True:
            remain = deadline - time.time()
            if remain <= 0:
                raise McpError(f"MCP 请求超时：{method}")
            try:
                message = self._queue.get(timeout=remain)
            except queue.Empty:
                raise McpError(f"MCP 请求超时：{method}")
            if message.get("id") != request_id:
                continue
            if "error" in message:
                error = message["error"]
                raise McpError(error.get("message") if isinstance(error, dict) else str(error))
            return message.get("result")

    def initialize(self) -> dict:
        result = self._request(
            "initialize",
            {
                "protocolVersion": "2024-11-05",
                "capabilities": {},
                "clientInfo": {"name": "ADV Studio", "version": "0.1.0"},
            },
        )
        self._send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        return result

    def list_tools(self) -> list[dict]:
        result = self._request("tools/list")
        return list(result.get("tools", []))

    def call_tool(self, name: str, arguments: dict, timeout: float = 90.0) -> dict:
        return self._request("tools/call", {"name": name, "arguments": arguments}, timeout)

    def close(self) -> None:
        try:
            if self.proc.stdin:
                self.proc.stdin.close()
        except OSError:
            pass
        try:
            self.proc.terminate()
            self.proc.wait(timeout=2)
        except (OSError, subprocess.TimeoutExpired):
            try:
                self.proc.kill()
            except OSError:
                pass


def server_config(settings: dict, name: str) -> dict:
    for server in settings.get("mcp", {}).get("servers", []):
        if server.get("name") == name:
            return server
    raise McpError(f"没有名为 {name} 的 MCP 服务")


def list_tools(settings: dict, name: str) -> list[dict]:
    client = StdioClient(server_config(settings, name))
    try:
        client.initialize()
        return client.list_tools()
    finally:
        client.close()


def call_tool(settings: dict, name: str, tool: str, arguments: dict) -> dict:
    client = StdioClient(server_config(settings, name))
    try:
        client.initialize()
        return client.call_tool(tool, arguments)
    finally:
        client.close()


def flatten_result(result: dict) -> str:
    content = result.get("content") or []
    texts = []
    for item in content:
        if isinstance(item, dict) and item.get("type") == "text":
            texts.append(str(item.get("text", "")))
    if texts:
        return "\n".join(texts)
    return json.dumps(result, ensure_ascii=False, indent=2)
