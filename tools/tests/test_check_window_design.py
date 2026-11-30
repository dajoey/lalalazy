"""tools/check-window-design.py: every plugin window uses the suite design (it draws its own top bar,
so it sets NoTitleBar, or it is a chrome-less overlay with NoDecoration), and nothing uses the plain
LalaUiKit Layout.Shell window.

Run: python3 -m unittest tools/tests/test_check_window_design.py
"""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "check-window-design.py"

SUITE = """using Dalamud.Interface.Windowing;
internal sealed class MainWindow : Window
{
    public MainWindow() : base("Demo##main")
    {
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar;
    }
}
"""

OLD = """using Dalamud.Interface.Windowing;
internal sealed class HuntWindow : Window
{
    public HuntWindow() : base("Demo##main") { Size = new Vector2(680, 600); }
}
"""

OVERLAY = """internal sealed class Hud : Dalamud.Interface.Windowing.Window
{
    public Hud() : base("hud", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground) { }
}
"""

PLAIN_SHELL = SUITE.replace("    }\n}", "    }\n    public override void Draw() { using var s = Layout.Shell.Begin(\"x\", \"Demo\", ref _o, UiState.Idle, \"f\"); }\n}")


class WindowDesignGateTests(unittest.TestCase):
    def run_gate(self, files, *args):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for rel, text in files.items():
                p = root / rel
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text(text, encoding="utf-8")
            r = subprocess.run([sys.executable, str(TOOL), "--repo-root", str(root), *args],
                               capture_output=True, text=True)
            return r.returncode, r.stdout + r.stderr

    def test_suite_window_passes(self):
        code, out = self.run_gate({"src/Demo/MainWindow.cs": SUITE}, "--plugin", "Demo")
        self.assertEqual(code, 0, out)

    def test_native_title_window_fails_and_names_the_file(self):
        code, out = self.run_gate({"src/Demo/HuntWindow.cs": OLD}, "--plugin", "Demo")
        self.assertEqual(code, 1, out)
        self.assertIn("src/Demo/HuntWindow.cs", out)
        self.assertIn("HuntWindow", out)

    def test_chromeless_overlay_passes(self):
        code, out = self.run_gate({"src/Demo/Hud.cs": OVERLAY}, "--plugin", "Demo")
        self.assertEqual(code, 0, out)

    def test_plain_layout_shell_fails(self):
        code, out = self.run_gate({"src/Demo/MainWindow.cs": PLAIN_SHELL}, "--plugin", "Demo")
        self.assertEqual(code, 1, out)
        self.assertIn("Layout.Shell", out)

    def test_other_plugins_are_not_checked_with_plugin_flag(self):
        code, out = self.run_gate({"src/Demo/MainWindow.cs": SUITE, "src/Other/HuntWindow.cs": OLD}, "--plugin", "Demo")
        self.assertEqual(code, 0, out)

    def test_whole_repo_without_plugin_flag(self):
        code, out = self.run_gate({"src/Demo/MainWindow.cs": SUITE, "src/Other/HuntWindow.cs": OLD})
        self.assertEqual(code, 1, out)
        self.assertIn("src/Other/HuntWindow.cs", out)

    def test_shared_and_vendored_sources_are_skipped(self):
        code, out = self.run_gate({"src/Shared/LalaUiKit/Layout.cs": PLAIN_SHELL,
                                   "src/Demo/ECommons/ECommons/Win.cs": OLD,
                                   "src/Demo/bin/Release/Gen.cs": OLD})
        self.assertEqual(code, 0, out)

    def test_real_repo_is_clean(self):
        r = subprocess.run([sys.executable, str(TOOL), "--repo-root", str(ROOT)], capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)


if __name__ == "__main__":
    unittest.main()
