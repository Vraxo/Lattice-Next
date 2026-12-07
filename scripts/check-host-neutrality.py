from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
PRODUCT_ROOTS = (
    ROOT / "src" / "Lattice.Core",
    ROOT / "src" / "Lattice.Runtime",
    ROOT / "src" / "Lattice.Server",
    ROOT / "tools",
    ROOT / "docs",
)
PRODUCT_FILES = (ROOT / "README.md", ROOT / "AGENTS.md", ROOT / ".agents" / "todo.md")
SOURCE_SUFFIXES = {".cs", ".csproj", ".props", ".targets", ".json", ".py", ".js", ".mjs", ".md"}
FORBIDDEN = re.compile(
    r"\bPi\b|\bPI\b|pi-coding-agent|@earendil-works|integrations[/\\]pi|~[/\\]\.pi"
)


def check_file(path: Path, violations: list[str]) -> None:
    try:
        content = path.read_text(encoding="utf-8")
    except UnicodeDecodeError:
        return

    for line_number, line in enumerate(content.splitlines(), start=1):
        if FORBIDDEN.search(line):
            relative = path.relative_to(ROOT)
            violations.append(f"{relative}:{line_number}: {line.strip()}")


def main() -> int:
    violations = []
    for path in PRODUCT_FILES:
        if path.is_file():
            check_file(path, violations)

    for root in PRODUCT_ROOTS:
        if not root.exists():
            continue
        for path in root.rglob("*"):
            if path.is_file() and path.suffix.lower() in SOURCE_SUFFIXES:
                check_file(path, violations)

    if violations:
        print("Host-specific references found in Lattice product source, generic tools, or maintained docs:")
        print("\n".join(violations))
        return 1

    print("Host-neutrality check passed: product source, generic tools, and maintained docs contain no named host references.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
