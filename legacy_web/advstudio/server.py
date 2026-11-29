"""Local HTTP server for ADV Studio (stdlib only)."""

from __future__ import annotations

import argparse
import json
import mimetypes
import os
import subprocess
import sys
import threading
import webbrowser
from email import policy
from email.parser import BytesParser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, unquote, urlparse

from . import ai, mcp, store

WEB_DIR = Path(__file__).resolve().parent / "web"
LOCK = threading.Lock()

MIME = {
    ".html": "text/html; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".js": "application/javascript; charset=utf-8",
    ".json": "application/json; charset=utf-8",
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".webp": "image/webp",
    ".gif": "image/gif",
    ".avif": "image/avif",
    ".ogg": "audio/ogg",
    ".mp3": "audio/mpeg",
    ".wav": "audio/wav",
    ".flac": "audio/flac",
    ".mp4": "video/mp4",
    ".webm": "video/webm",
    ".woff2": "font/woff2",
    ".ttf": "font/ttf",
}


class Handler(BaseHTTPRequestHandler):
    server_version = "ADVStudio/0.1"

    def log_message(self, fmt, *args):
        pass

    # ------------------------------------------------------------ helpers
    def _json(self, data, status=200):
        body = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _read_json(self) -> dict:
        length = int(self.headers.get("Content-Length") or 0)
        raw = self.rfile.read(length) if length else b"{}"
        try:
            data = json.loads(raw.decode("utf-8") or "{}")
        except ValueError as exc:
            raise ValueError("请求 JSON 格式错误") from exc
        return data if isinstance(data, dict) else {}

    def _file(self, path: Path, root: Path | None = None, download=False):
        if not path.is_file():
            self._json({"error": "文件不存在"}, 404)
            return
        if root is not None:
            try:
                path.resolve().relative_to(root.resolve())
            except ValueError:
                self._json({"error": "非法路径"}, 403)
                return
        data = path.read_bytes()
        ctype = MIME.get(path.suffix.lower()) or mimetypes.guess_type(str(path))[0] or "application/octet-stream"
        self.send_response(200)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-cache")
        self.end_headers()
        self.wfile.write(data)

    def _multipart(self):
        ctype = self.headers.get("Content-Type", "")
        if "boundary=" not in ctype:
            raise ValueError("不是 multipart 请求")
        boundary = ctype.split("boundary=", 1)[1].strip().strip('"')
        length = int(self.headers.get("Content-Length") or 0)
        body = self.rfile.read(length)
        header = f"Content-Type: multipart/form-data; boundary={boundary}\r\nMIME-Version: 1.0\r\n\r\n".encode()
        message = BytesParser(policy=policy.default).parsebytes(header + body)
        fields: dict[str, list] = {}
        for part in message.iter_parts():
            name = part.get_param("name", header="content-disposition")
            if not name:
                continue
            payload = part.get_payload(decode=True) or b""
            if part.get_filename():
                fields.setdefault(name, []).append((part.get_filename(), payload))
            else:
                fields.setdefault(name, []).append(payload.decode("utf-8", errors="replace"))
        return fields

    # ------------------------------------------------------------ GET
    def do_GET(self):
        try:
            parsed = urlparse(self.path)
            path = unquote(parsed.path)
            query = parse_qs(parsed.query)

            if path in ("/", "/index.html"):
                self._file(WEB_DIR / "index.html")
                return
            if path.startswith("/web/"):
                self._file(WEB_DIR / path[len("/web/"):], WEB_DIR)
                return
            if path == "/api/state":
                self._json(
                    {
                        "projects": store.list_projects(),
                        "settings": store.load_settings(),
                        "root": str(store.APP_ROOT),
                    }
                )
                return
            if path == "/api/project":
                slug = (query.get("slug") or [""])[0]
                project = store.load_project(slug)
                self._json(
                    {
                        "slug": project.slug,
                        "title": project.title,
                        "width": project.width,
                        "height": project.height,
                        "script": project.script,
                        "assets": store.list_assets(project),
                    }
                )
                return
            if path == "/api/asset":
                slug = (query.get("slug") or [""])[0]
                rel = (query.get("rel") or [""])[0]
                project = store.load_project(slug)
                self._file(project.assets_dir / rel, project.assets_dir)
                return
            if path.startswith("/preview/"):
                rest = path[len("/preview/"):]
                slug, _, sub = rest.partition("/")
                if not slug:
                    self._json({"error": "缺少项目"}, 404)
                    return
                project = store.load_project(slug)
                target = project.build_dir / (sub or "index.html")
                self._file(target, project.build_dir)
                return
            if path == "/favicon.ico":
                self.send_response(204)
                self.end_headers()
                return
            self._json({"error": "not found"}, 404)
        except FileNotFoundError as exc:
            self._json({"error": str(exc)}, 404)
        except Exception as exc:  # noqa: BLE001
            self._json({"error": str(exc)}, 500)

    # ------------------------------------------------------------ POST
    def do_POST(self):
        try:
            path = unquote(urlparse(self.path).path)
            if path == "/api/project/new":
                data = self._read_json()
                project = store.create_project(data.get("name") or "我的游戏", data.get("title"))
                self._json({"ok": True, "slug": project.slug, "title": project.title})
                return
            if path == "/api/project/save":
                data = self._read_json()
                project = store.load_project(data.get("slug", ""))
                store.save_project(
                    project,
                    script=data.get("script"),
                    title=data.get("title"),
                    width=data.get("width"),
                    height=data.get("height"),
                )
                self._json({"ok": True})
                return
            if path == "/api/import":
                fields = self._multipart()
                slug = (fields.get("slug") or [""])[0]
                kind = (fields.get("kind") or ["auto"])[0]
                paths = fields.get("paths") or []
                files = fields.get("files") or []
                project = store.load_project(slug)
                imported = []
                for index, (filename, payload) in enumerate(files):
                    rel = paths[index] if index < len(paths) else filename
                    result = store.import_asset(project, rel, payload, kind if kind != "auto" else None)
                    if result:
                        imported.append(result)
                self._json({"ok": True, "imported": imported, "assets": store.list_assets(project)})
                return
            if path == "/api/build":
                data = self._read_json()
                project = store.load_project(data.get("slug", ""))
                store.save_project(project, script=data.get("script"))
                report = store.build(project)
                self._json(report)
                return
            if path == "/api/export":
                data = self._read_json()
                project = store.load_project(data.get("slug", ""))
                result = store.export_game(project)
                self._json(result)
                return
            if path == "/api/ai/generate":
                data = self._read_json()
                project = store.load_project(data.get("slug", ""))
                settings = store.load_settings()
                try:
                    result = ai.generate_script(settings, store.relative_assets(project), data)
                except Exception as exc:  # noqa: BLE001
                    self._json({"ok": False, "error": str(exc)}, 400)
                    return
                self._json(result)
                return
            if path == "/api/settings":
                data = self._read_json()
                settings = store.load_settings()
                for key, value in data.items():
                    if isinstance(value, dict) and isinstance(settings.get(key), dict):
                        settings[key].update(value)
                    else:
                        settings[key] = value
                store.save_settings(settings)
                self._json({"ok": True, "settings": settings})
                return
            if path == "/api/mcp/tools":
                data = self._read_json()
                settings = store.load_settings()
                tools = mcp.list_tools(settings, data.get("server", ""))
                self._json({"ok": True, "tools": tools})
                return
            if path == "/api/mcp/call":
                data = self._read_json()
                settings = store.load_settings()
                result = mcp.call_tool(
                    settings,
                    data.get("server", ""),
                    data.get("tool", ""),
                    data.get("args") or {},
                )
                self._json({"ok": True, "result": result, "text": mcp.flatten_result(result)})
                return
            if path == "/api/reveal":
                data = self._read_json()
                target = Path(data.get("path", ""))
                if not str(target.resolve()).startswith(str(store.APP_ROOT.resolve())):
                    self._json({"error": "路径不在工作区内"}, 403)
                    return
                if target.exists():
                    os.startfile(str(target))  # noqa: S606
                self._json({"ok": True})
                return
            if path == "/api/quit":
                self._json({"ok": True})
                threading.Timer(0.25, lambda: os._exit(0)).start()
                return
            self._json({"error": "not found"}, 404)
        except FileNotFoundError as exc:
            self._json({"error": str(exc)}, 404)
        except ValueError as exc:
            self._json({"error": str(exc)}, 400)
        except Exception as exc:  # noqa: BLE001
            self._json({"error": str(exc)}, 500)


def find_edge() -> Path | None:
    candidates = [
        Path(os.environ.get("PROGRAMFILES(X86)", r"C:\Program Files (x86)")) / "Microsoft/Edge/Application/msedge.exe",
        Path(os.environ.get("PROGRAMFILES", r"C:\Program Files")) / "Microsoft/Edge/Application/msedge.exe",
        Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft/Edge/Application/msedge.exe",
    ]
    for path in candidates:
        if path.is_file():
            return path
    return None


def open_window(url: str) -> None:
    edge = find_edge()
    if edge:
        try:
            subprocess.Popen(
                [str(edge), f"--app={url}", "--window-size=1500,960", "--no-first-run"],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            return
        except OSError:
            pass
    webbrowser.open(url)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="advstudio", description="ADV Studio 本地服务")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=0)
    parser.add_argument("--no-window", action="store_true", help="不自动打开应用窗口")
    args = parser.parse_args(argv)

    store.ensure_dirs()
    httpd = ThreadingHTTPServer((args.host, args.port), Handler)
    httpd.daemon_threads = True
    url = f"http://{args.host}:{httpd.server_port}/"
    print(f"ADV Studio: {url}", flush=True)
    if not args.no_window:
        threading.Timer(0.4, lambda: open_window(url)).start()
    try:
        httpd.serve_forever()
    except KeyboardInterrupt:
        pass
    return 0


if __name__ == "__main__":
    sys.exit(main())
