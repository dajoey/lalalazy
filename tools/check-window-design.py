#!/usr/bin/env python3
"""Window design gate: every plugin window uses the suite design.

The suite design (CLAUDE.md "Plugin window design") is a drawn shell: the window draws its own top bar
(brand chip, status pill, close box), page header, cards and footer, so it opens with
ImGuiWindowFlags.NoTitleBar. A chrome-less overlay or HUD (NoDecoration) draws no shell and passes.
A window with Dalamud's native title bar, or any use of the plain LalaUiKit Layout.Shell window, fails.

Usage:
  python tools/check-window-design.py --plugin <PluginName>   # src/<PluginName> only (the packager runs this)
  python tools/check-window-design.py                         # every plugin under src/
Exit 0 = clean, 1 = a window breaks the design (each one is listed), 2 = bad arguments.
"""
import argparse
import re
import sys
from pathlib import Path

# Windows that keep a native title bar on purpose. Each entry needs a reason; adding one is a design
# decision for the owner, not a way to get a release through.
ALLOWED = {
    "src/PvPSolver/PvPSolver/UI/EasterEggWindow.cs":
        "upstream RotationSolver tic-tac-toe easter egg; conversion to the suite shell is a filed task",
}

SKIP_DIRS = {"bin", "obj", "ECommons", "KamiToolKit", "Shared"}

WINDOW_CLASS = re.compile(r"class\s+(\w+)\s*(?:\([^)]*\))?\s*:\s*(?:[\w.]+\.)?Window\b")
PLAIN_SHELL = re.compile(r"\bLayout\.Shell\.Begin\s*\(")


def source_files(src_root: Path, plugin: str | None):
    roots = [src_root / plugin] if plugin else [p for p in sorted(src_root.iterdir()) if p.is_dir() and p.name != "Shared"]
    for root in roots:
        if not root.is_dir():
            continue
        for f in sorted(root.rglob("*.cs")):
            if SKIP_DIRS.intersection(f.relative_to(src_root).parts):
                continue
            yield f


def check(repo_root: Path, plugin: str | None) -> list[str]:
    problems = []
    for f in source_files(repo_root / "src", plugin):
        rel = f.relative_to(repo_root).as_posix()
        text = f.read_text(encoding="utf-8-sig", errors="replace")
        code = "\n".join(line for line in text.splitlines() if not line.lstrip().startswith("//"))
        if PLAIN_SHELL.search(code):
            problems.append(f"{rel}: uses the plain LalaUiKit Layout.Shell window; draw the suite shell instead.")
        for m in WINDOW_CLASS.finditer(code):
            if rel in ALLOWED:
                continue
            if "NoTitleBar" in code or "NoDecoration" in code:
                continue
            problems.append(f"{rel}: window {m.group(1)} keeps Dalamud's native title bar; the suite shell sets "
                            f"ImGuiWindowFlags.NoTitleBar and draws its own top bar.")
    return problems


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--plugin", help="check only src/<plugin>")
    ap.add_argument("--repo-root", default=str(Path(__file__).resolve().parents[1]))
    a = ap.parse_args()
    repo_root = Path(a.repo_root)
    if not (repo_root / "src").is_dir():
        print(f"window design gate: no src/ under {repo_root}", file=sys.stderr)
        return 2
    problems = check(repo_root, a.plugin)
    scope = f"src/{a.plugin}" if a.plugin else "src/"
    if problems:
        print(f"window design gate: FAILED ({scope}) - the plugin window design is fixed (CLAUDE.md \"Plugin window design\"):")
        for p in problems:
            print("  " + p)
        return 1
    print(f"window design gate: OK ({scope})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
