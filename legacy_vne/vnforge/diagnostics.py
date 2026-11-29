"""Diagnostics collection."""

from __future__ import annotations

from dataclasses import dataclass, field


@dataclass
class Diagnostic:
    level: str
    message: str
    line: int | None = None
    file: str | None = None

    def render(self) -> str:
        where = ""
        if self.file:
            where += self.file
        if self.line:
            where += (":" if where else "line ") + str(self.line)
        prefix = f"[{where}] " if where else ""
        icon = {"error": "✗", "warning": "!", "info": "·"}.get(self.level, "·")
        return f"  {icon} {prefix}{self.message}"


@dataclass
class Diagnostics:
    items: list[Diagnostic] = field(default_factory=list)
    file: str | None = None

    def error(self, message: str, line: int | None = None) -> None:
        self.items.append(Diagnostic("error", message, line, self.file))

    def warn(self, message: str, line: int | None = None) -> None:
        self.items.append(Diagnostic("warning", message, line, self.file))

    def info(self, message: str, line: int | None = None) -> None:
        self.items.append(Diagnostic("info", message, line, self.file))

    @property
    def errors(self) -> list[Diagnostic]:
        return [d for d in self.items if d.level == "error"]

    @property
    def warnings(self) -> list[Diagnostic]:
        return [d for d in self.items if d.level == "warning"]

    @property
    def has_errors(self) -> bool:
        return bool(self.errors)

    def render(self) -> str:
        return "\n".join(d.render() for d in self.items)
