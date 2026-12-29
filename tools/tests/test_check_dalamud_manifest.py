#!/usr/bin/env python3
"""Unit and packager-integration tests for tools/check-dalamud-manifest.py.

Covers every Dalamud installer/updater manifest mismatch that breaks install,
update, or "Receive plugin testing versions" channel pairing:
  - missing RepoUrl in zip
  - mismatched RepoUrl (e.g., repo root vs pluginmaster.json .../tree/main/src/<Plugin>)
  - missing or mismatched InternalName
  - AssemblyVersion mismatch vs AssemblyVersion / TestingAssemblyVersion
  - missing or mismatched DalamudApiLevel vs DalamudApiLevel / TestingDalamudApiLevel
  - IsTestingExclusive vs 0.0.0.0 inconsistency
  - standalone <Plugin>.json vs in-zip <Plugin>.json drift (or missing zip entries)
  - download URL version/asset mismatch
  - --audit-all roster scanning (skips non-src external entries like ARControlPRTest2)
  - --remote zip verification via injectable fetcher
  - tools/package-pvpsolver.sh RepoUrl stamping + fail-closed gate before git commit
"""
import importlib.util
import io
import json
import os
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
SCRIPT_PATH = REPO_ROOT / "tools" / "check-dalamud-manifest.py"
PVP_PACKAGER = REPO_ROOT / "tools" / "package-pvpsolver.sh"
GIT_BASH = Path(r"C:\Program Files\Git\bin\bash.exe")


def load_module():
    if not SCRIPT_PATH.exists():
        raise FileNotFoundError(f"Missing gate script: {SCRIPT_PATH}")
    spec = importlib.util.spec_from_file_location("check_dalamud_manifest", SCRIPT_PATH)
    mod = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = mod
    spec.loader.exec_module(mod)
    return mod


def make_zip_bytes(plugin: str, manifest: dict | None, include_dll: bool = True) -> bytes:
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as zf:
        if include_dll:
            zf.writestr(f"{plugin}.dll", b"stub dll bytes")
        if manifest is not None:
            zf.writestr(f"{plugin}.json", json.dumps(manifest, indent=2).encode("utf-8"))
    return buf.getvalue()


def make_entry(
    plugin: str = "DemoPlugin",
    prod_ver: str = "1.0.0.0",
    test_ver: str | None = "1.0.0.1",
    api: int | None = 15,
    test_api: int | None = 15,
    testing_exclusive: bool = False,
    repo_url: str | None = None,
    use_raw_urls: bool = False,
) -> dict:
    if repo_url is None:
        repo_url = f"https://github.com/dajoey/lalalazy/tree/main/src/{plugin}"
    if use_raw_urls:
        prod_url = f"https://raw.githubusercontent.com/dajoey/lalalazy/main/plugins/{plugin}/latest/latest.zip"
        test_url = f"https://raw.githubusercontent.com/dajoey/lalalazy/main/plugins/{plugin}/testing/testing.zip"
    else:
        prod_url = f"https://github.com/dajoey/lalalazy/releases/download/{plugin}-v{prod_ver}/{plugin}.zip"
        test_url = (
            f"https://github.com/dajoey/lalalazy/releases/download/{plugin}-v{test_ver}/{plugin}-testing.zip"
            if test_ver
            else prod_url
        )
    entry = {
        "Author": "dajoey",
        "Name": plugin,
        "Punchline": "demo",
        "Description": "demo",
        "InternalName": plugin,
        "AssemblyVersion": prod_ver,
        "RepoUrl": repo_url,
        "ApplicableVersion": "any",
        "DalamudApiLevel": api,
        "IsHide": False,
        "IsTestingExclusive": testing_exclusive,
        "DownloadLinkInstall": test_url if testing_exclusive else prod_url,
        "DownloadLinkUpdate": test_url if testing_exclusive else prod_url,
        "DownloadLinkTesting": test_url,
    }
    if test_ver is not None:
        entry["TestingAssemblyVersion"] = test_ver
    if test_api is not None:
        entry["TestingDalamudApiLevel"] = test_api
    return entry


def make_manifest(
    plugin: str = "DemoPlugin",
    version: str = "1.0.0.0",
    api: int | None = 15,
    repo_url: str | None = None,
    include_repo_url: bool = True,
    include_internal_name: bool = True,
    include_api: bool = True,
) -> dict:
    m = {
        "Author": "dajoey",
        "Name": plugin,
        "AssemblyVersion": version,
        "Punchline": "demo",
        "Description": "demo",
        "ApplicableVersion": "any",
    }
    if include_internal_name:
        m["InternalName"] = plugin
    if include_api:
        m["DalamudApiLevel"] = api
    if include_repo_url:
        m["RepoUrl"] = (
            repo_url
            if repo_url is not None
            else f"https://github.com/dajoey/lalalazy/tree/main/src/{plugin}"
        )
    return m


def write_channel_artifacts(
    repo: Path,
    plugin: str,
    channel: str,
    zip_manifest: dict | None,
    standalone_manifest: dict | None = None,
    write_standalone: bool = True,
    include_dll: bool = True,
) -> bytes:
    chan_dir = "latest" if channel == "production" else "testing"
    out = repo / "plugins" / plugin / chan_dir
    out.mkdir(parents=True, exist_ok=True)
    zbytes = make_zip_bytes(plugin, zip_manifest, include_dll=include_dll)
    (out / f"{chan_dir}.zip").write_bytes(zbytes)
    if write_standalone:
        sm = zip_manifest if standalone_manifest is None else standalone_manifest
        (out / f"{plugin}.json").write_text(json.dumps(sm, indent=2), encoding="utf-8")
    return zbytes


def build_repo(
    tmp: Path,
    entries: list[dict],
    src_plugins: list[str] | None = None,
) -> Path:
    (tmp / "pluginmaster.json").write_text(json.dumps(entries, indent=2), encoding="utf-8")
    for p in src_plugins or []:
        (tmp / "src" / p).mkdir(parents=True, exist_ok=True)
    return tmp


class CheckDalamudManifestTests(unittest.TestCase):
    def setUp(self):
        self.mod = load_module()
        self.td = tempfile.TemporaryDirectory(prefix="lala-manifest-test-")
        self.root = Path(self.td.name)

    def tearDown(self):
        self.td.cleanup()

    def test_valid_production_and_testing_release_urls_pass(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(self.root, "DemoPlugin", "production", make_manifest("DemoPlugin", "1.0.0.0"))
        write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.1"))

        prod_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "production")
        test_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertEqual(prod_errs, [])
        self.assertEqual(test_errs, [])

    def test_valid_raw_download_urls_pass(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1", use_raw_urls=True)
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(self.root, "DemoPlugin", "production", make_manifest("DemoPlugin", "1.0.0.0"))
        write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.1"))

        self.assertEqual(self.mod.validate_channel(self.root, [entry], "DemoPlugin", "production"), [])
        self.assertEqual(self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing"), [])

    def test_missing_repo_url_in_zip_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        bad = make_manifest("DemoPlugin", "1.0.0.1", include_repo_url=False)
        write_channel_artifacts(self.root, "DemoPlugin", "testing", bad)

        errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("RepoUrl" in e for e in errs), f"Expected RepoUrl error, got: {errs}")

    def test_mismatched_repo_url_repo_root_vs_pluginmaster_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        bad = make_manifest("DemoPlugin", "1.0.0.1", repo_url="https://github.com/dajoey/lalalazy")
        write_channel_artifacts(self.root, "DemoPlugin", "testing", bad)

        errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("RepoUrl" in e and "lalalazy/tree/main/src/DemoPlugin" in e for e in errs), errs)

    def test_mismatched_internal_name_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        bad = make_manifest("DemoPlugin", "1.0.0.1")
        bad["InternalName"] = "OtherName"
        write_channel_artifacts(self.root, "DemoPlugin", "testing", bad)

        errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("InternalName" in e for e in errs), errs)

    def test_assembly_version_mismatch_production_and_testing_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.5")
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(self.root, "DemoPlugin", "production", make_manifest("DemoPlugin", "1.0.0.9"))
        write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.4"))

        p_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "production")
        t_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("AssemblyVersion" in e for e in p_errs), p_errs)
        self.assertTrue(any("AssemblyVersion" in e for e in t_errs), t_errs)

    def test_dalamud_api_level_missing_or_mismatched_fails(self):
        # Production: in-zip API differs from feed
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1", api=15, test_api=15)
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(self.root, "DemoPlugin", "production", make_manifest("DemoPlugin", "1.0.0.0", api=14))
        p_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "production")
        self.assertTrue(any("DalamudApiLevel" in e for e in p_errs), p_errs)

        # Testing: in-zip API missing
        write_channel_artifacts(
            self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.1", include_api=False)
        )
        t_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("DalamudApiLevel" in e for e in t_errs), t_errs)

        # Feed missing TestingDalamudApiLevel
        entry_no_tapi = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1", api=15, test_api=None)
        write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.1", api=15))
        t_errs2 = self.mod.validate_channel(self.root, [entry_no_tapi], "DemoPlugin", "testing")
        self.assertTrue(any("TestingDalamudApiLevel" in e for e in t_errs2), t_errs2)

    def test_is_testing_exclusive_and_zero_version_inconsistencies_fail(self):
        # Valid testing-exclusive passes on testing
        good = make_entry("OnlyTest", prod_ver="0.0.0.0", test_ver="0.1.0.3", testing_exclusive=True)
        build_repo(self.root, [good], ["OnlyTest"])
        write_channel_artifacts(self.root, "OnlyTest", "testing", make_manifest("OnlyTest", "0.1.0.3"))
        self.assertEqual(self.mod.validate_channel(self.root, [good], "OnlyTest", "testing"), [])

        # IsTestingExclusive=true with non-0.0.0.0 AssemblyVersion fails
        bad1 = make_entry("OnlyTest", prod_ver="0.1.0.0", test_ver="0.1.0.3", testing_exclusive=True)
        errs1 = self.mod.validate_channel(self.root, [bad1], "OnlyTest", "testing")
        self.assertTrue(any("IsTestingExclusive" in e and "0.0.0.0" in e for e in errs1), errs1)

        # IsTestingExclusive=false with AssemblyVersion=0.0.0.0 fails
        bad2 = make_entry("OnlyTest", prod_ver="0.0.0.0", test_ver="0.1.0.3", testing_exclusive=False)
        errs2 = self.mod.validate_channel(self.root, [bad2], "OnlyTest", "testing")
        self.assertTrue(any("IsTestingExclusive" in e and "0.0.0.0" in e for e in errs2), errs2)

        # IsTestingExclusive=true with DownloadLinkInstall != DownloadLinkTesting fails
        bad3 = make_entry("OnlyTest", prod_ver="0.0.0.0", test_ver="0.1.0.3", testing_exclusive=True)
        bad3["DownloadLinkInstall"] = "https://github.com/dajoey/lalalazy/releases/download/OnlyTest-v0.0.0.0/OnlyTest.zip"
        errs3 = self.mod.validate_channel(self.root, [bad3], "OnlyTest", "testing")
        self.assertTrue(any("DownloadLinkInstall" in e for e in errs3), errs3)

        # Production channel requested on IsTestingExclusive=true fails
        errs4 = self.mod.validate_channel(self.root, [good], "OnlyTest", "production")
        self.assertTrue(any("IsTestingExclusive" in e for e in errs4), errs4)

    def test_standalone_vs_in_zip_manifest_drift_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        in_zip = make_manifest("DemoPlugin", "1.0.0.1")
        standalone = dict(in_zip)
        standalone["RepoUrl"] = "https://github.com/dajoey/lalalazy"
        write_channel_artifacts(self.root, "DemoPlugin", "testing", in_zip, standalone_manifest=standalone)

        errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("standalone" in e.lower() and "RepoUrl" in e for e in errs), errs)

    def test_missing_dll_or_standalone_fails(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(
            self.root,
            "DemoPlugin",
            "testing",
            make_manifest("DemoPlugin", "1.0.0.1"),
            write_standalone=False,
            include_dll=False,
        )
        errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "testing")
        self.assertTrue(any("DemoPlugin.dll" in e for e in errs), errs)
        self.assertTrue(any("standalone" in e.lower() or "DemoPlugin.json" in e for e in errs), errs)

    def test_download_url_version_and_asset_mismatch_fails(self):
        # Production tag version disagrees with AssemblyVersion
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.2", test_ver="1.0.0.3")
        entry["DownloadLinkInstall"] = "https://github.com/dajoey/lalalazy/releases/download/DemoPlugin-v1.0.0.1/DemoPlugin.zip"
        entry["DownloadLinkUpdate"] = entry["DownloadLinkInstall"]
        build_repo(self.root, [entry], ["DemoPlugin"])
        write_channel_artifacts(self.root, "DemoPlugin", "production", make_manifest("DemoPlugin", "1.0.0.2"))
        p_errs = self.mod.validate_channel(self.root, [entry], "DemoPlugin", "production")
        self.assertTrue(any("DownloadLinkInstall" in e for e in p_errs), p_errs)

        # Testing URL points at production asset name instead of -testing.zip
        entry2 = make_entry("DemoPlugin", prod_ver="1.0.0.2", test_ver="1.0.0.3")
        entry2["DownloadLinkTesting"] = "https://github.com/dajoey/lalalazy/releases/download/DemoPlugin-v1.0.0.3/DemoPlugin.zip"
        write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.3"))
        t_errs = self.mod.validate_channel(self.root, [entry2], "DemoPlugin", "testing")
        self.assertTrue(any("DownloadLinkTesting" in e for e in t_errs), t_errs)

    def test_audit_all_checks_roster_and_skips_external(self):
        good = make_entry("GoodPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        excl = make_entry("ExclPlugin", prod_ver="0.0.0.0", test_ver="0.2.0.0", testing_exclusive=True)
        bad = make_entry("BadPlugin", prod_ver="2.0.0.0", test_ver="2.0.0.1")
        external = make_entry("ARControlPRTest2", prod_ver="0.0.0.0", test_ver="8.6.0", testing_exclusive=True)
        entries = [good, excl, bad, external]
        build_repo(self.root, entries, ["GoodPlugin", "ExclPlugin", "BadPlugin"])

        write_channel_artifacts(self.root, "GoodPlugin", "production", make_manifest("GoodPlugin", "1.0.0.0"))
        write_channel_artifacts(self.root, "GoodPlugin", "testing", make_manifest("GoodPlugin", "1.0.0.1"))
        write_channel_artifacts(self.root, "ExclPlugin", "testing", make_manifest("ExclPlugin", "0.2.0.0"))
        write_channel_artifacts(self.root, "BadPlugin", "production", make_manifest("BadPlugin", "2.0.0.0"))
        write_channel_artifacts(
            self.root, "BadPlugin", "testing", make_manifest("BadPlugin", "2.0.0.1", include_repo_url=False)
        )

        results, skipped = self.mod.audit_all(self.root)
        self.assertEqual(skipped, ["ARControlPRTest2"])
        by_key = {(r.plugin, r.channel): r for r in results}
        self.assertEqual(by_key[("GoodPlugin", "production")].errors, [])
        self.assertEqual(by_key[("GoodPlugin", "testing")].errors, [])
        self.assertEqual(by_key[("ExclPlugin", "testing")].errors, [])
        self.assertNotIn(("ExclPlugin", "production"), by_key)
        self.assertEqual(by_key[("BadPlugin", "production")].errors, [])
        self.assertTrue(len(by_key[("BadPlugin", "testing")].errors) > 0)

        # CLI returns exit 1 because BadPlugin testing failed
        proc = subprocess.run(
            [sys.executable, str(SCRIPT_PATH), "--repo-root", str(self.root), "--audit-all"],
            capture_output=True,
            text=True,
        )
        self.assertEqual(proc.returncode, 1)
        self.assertIn("PASS  GoodPlugin", proc.stdout)
        self.assertIn("FAIL  BadPlugin", proc.stdout)

    def test_remote_zip_validation_pass_and_fail(self):
        entry = make_entry("DemoPlugin", prod_ver="1.0.0.0", test_ver="1.0.0.1")
        build_repo(self.root, [entry], ["DemoPlugin"])
        good_bytes = write_channel_artifacts(self.root, "DemoPlugin", "testing", make_manifest("DemoPlugin", "1.0.0.1"))

        errs_ok = self.mod.validate_channel(
            self.root, [entry], "DemoPlugin", "testing", remote=True, fetcher=lambda _url: good_bytes
        )
        self.assertEqual(errs_ok, [])

        bad_remote = make_zip_bytes("DemoPlugin", make_manifest("DemoPlugin", "1.0.0.1", include_repo_url=False))
        errs_bad = self.mod.validate_channel(
            self.root, [entry], "DemoPlugin", "testing", remote=True, fetcher=lambda _url: bad_remote
        )
        self.assertTrue(any("remote" in e.lower() and "RepoUrl" in e for e in errs_bad), errs_bad)

    @unittest.skipUnless(GIT_BASH.exists(), "Git Bash not available")
    def test_package_pvpsolver_stamps_repo_url_and_gates_before_commit(self):
        def make_pvp_scratch(entry_override=None, built_internal_name="PvPSolver"):
            sdir = Path(tempfile.mkdtemp(prefix="lala-pvp-test-"))
            self.addCleanup(lambda: shutil.rmtree(sdir, ignore_errors=True))
            (sdir / "tools").mkdir(parents=True)
            (sdir / "src" / "PvPSolver" / "PvPSolver").mkdir(parents=True)
            (sdir / "src" / "PvPSolver" / "PvPSolver.Basic").mkdir(parents=True)
            (sdir / "src" / "PvPSolver" / "PvPSolver.SourceGenerators").mkdir(parents=True)
            (sdir / "stub").mkdir(parents=True)

            shutil.copy2(PVP_PACKAGER, sdir / "tools" / "package-pvpsolver.sh")
            shutil.copy2(SCRIPT_PATH, sdir / "tools" / "check-dalamud-manifest.py")

            entry = make_entry(
                "PvPSolver",
                prod_ver="0.1.2.18",
                test_ver="0.1.2.47",
                api=15,
                test_api=15,
            )
            entry["Changelog"] = "v0.1.2.47 (2026-12-26) [testing]\n- Test release."
            if entry_override:
                entry.update(entry_override)
            (sdir / "pluginmaster.json").write_text(json.dumps([entry], indent=2), encoding="utf-8")
            (sdir / ".gitignore").write_text("stub/\nsrc/PvPSolver/bin/\n", encoding="utf-8")

            built_manifest = {
                "Author": "dajoey",
                "Name": "PvP Solver",
                "InternalName": built_internal_name,
                "AssemblyVersion": "0.1.2.47",
                "DalamudApiLevel": 15,
                "Changelog": "stale template changelog",
            }
            (sdir / "stub" / "built.json").write_text(json.dumps(built_manifest, indent=2), encoding="utf-8")

            # Bash stub for `dotnet` on PATH (works directly inside Git Bash)
            dotnet_stub = sdir / "stub" / "dotnet"
            dotnet_stub.write_text(
                "#!/usr/bin/env bash\n"
                "set -e\n"
                "mkdir -p bin/Release/PvPSolver\n"
                f"cp '{(sdir / 'stub' / 'built.json').as_posix()}' bin/Release/PvPSolver/PvPSolver.json\n"
                "printf 'dll' > bin/Release/PvPSolver.dll\n"
                "printf 'ecommons' > bin/Release/ECommons.dll\n",
                encoding="utf-8",
                newline="\n",
            )
            os.chmod(dotnet_stub, os.stat(dotnet_stub).st_mode | stat.S_IEXEC)

            subprocess.run(["git", "-C", str(sdir), "init", "-q", "-b", "main"], check=True)
            subprocess.run(["git", "-C", str(sdir), "config", "user.name", "Test"], check=True)
            subprocess.run(["git", "-C", str(sdir), "config", "user.email", "t@example.invalid"], check=True)
            subprocess.run(["git", "-C", str(sdir), "config", "core.autocrlf", "false"], check=True)
            subprocess.run(["git", "-C", str(sdir), "add", ".gitignore", "pluginmaster.json"], check=True)
            subprocess.run(["git", "-C", str(sdir), "commit", "-q", "-m", "init"], check=True)
            return sdir, entry

        def run_pvp(sdir: Path):
            stub_posix = "/" + sdir.drive[0].lower() + sdir.as_posix()[2:] + "/stub"
            script_posix = "/" + sdir.drive[0].lower() + sdir.as_posix()[2:] + "/tools/package-pvpsolver.sh"
            env = dict(os.environ)
            env["PVP_PACKAGER_NO_PUSH"] = "1"
            env["PVP_PACKAGER_PY"] = sys.executable
            cmd = f'export PATH="{stub_posix}:$PATH"; "{script_posix}" testing'
            return subprocess.run([str(GIT_BASH), "-lc", cmd], capture_output=True, text=True, env=env)

        # Case 1: valid build stamps RepoUrl, passes gate, commits
        sdir, entry = make_pvp_scratch()
        res = run_pvp(sdir)
        self.assertEqual(res.returncode, 0, f"stdout:\n{res.stdout}\nstderr:\n{res.stderr}")
        standalone = json.loads((sdir / "plugins" / "PvPSolver" / "testing" / "PvPSolver.json").read_text("utf-8-sig"))
        self.assertEqual(standalone.get("RepoUrl"), entry["RepoUrl"])
        with zipfile.ZipFile(sdir / "plugins" / "PvPSolver" / "testing" / "testing.zip") as zf:
            in_zip = json.loads(zf.read("PvPSolver.json").decode("utf-8-sig"))
        self.assertEqual(in_zip.get("RepoUrl"), entry["RepoUrl"])
        count = subprocess.run(["git", "-C", str(sdir), "rev-list", "--count", "HEAD"], capture_output=True, text=True, check=True).stdout.strip()
        self.assertEqual(count, "2")

        # Case 2: broken contract (wrong InternalName in built manifest) aborts BEFORE git commit
        sdir2, _ = make_pvp_scratch(built_internal_name="WrongPlugin")
        res2 = run_pvp(sdir2)
        self.assertNotEqual(res2.returncode, 0, f"Expected failure, got rc=0:\n{res2.stdout}")
        count2 = subprocess.run(["git", "-C", str(sdir2), "rev-list", "--count", "HEAD"], capture_output=True, text=True, check=True).stdout.strip()
        self.assertEqual(count2, "1", "Broken manifest must abort before git commit")


if __name__ == "__main__":
    unittest.main()
