from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
PRODUCT_ROOTS = (
    ROOT / "src" / "Lattice.Core",
    ROOT / "src" / "Lattice.Runtime",
    ROOT / "src" / "Lattice.Server",
    ROOT / "tools",
)
SOURCE_SUFFIXES = {".cs", ".csproj", ".props", ".targets", ".json", ".py", ".js", ".mjs", ".md"}
FORBIDDEN = re.compile(
    r"\\bpi\\b|pi-coding-agent|@earendil-works|integrations[/\\]pi|~[/\\]\\.pi",
    re.IGNORECASE,
)

def main() -> int:
    violations = []
    for root in PRODUCT_ROOTS:
        if not root.exists():
            continue
        for path in root.rglob("*"):
            if not path.is_file() or path.suffix.lower() not in SOURCE_SUFFIXES:
                continue
            try:
                content = path.read_text(encoding="utf-8")
            except UnicodeDecodeError:
                continue
            for line_number, line in enumerate(content.splitlines(), start=1):
                if FORBIDDEN.search(line):
                    relative = path.relative_to(ROOT)
                    violations.append(f"{relative}:{line_number}: {line.strip()}")

    if violations:
        print("Host-specific references found in Lattice product code or generic tools:")
        print("\\n".join(violations))
        return 1

    print("Host-neutrality check passed: product code and generic tool manifests contain no Pi-specific references.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
