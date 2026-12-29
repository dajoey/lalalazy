#!/usr/bin/env python3
"""Fail-closed Dalamud manifest-contract gate for lalalazy plugins.

Validates that a packaged plugin zip and standalone manifest agree with
pluginmaster.json on every field Dalamud's installer/updater compares:
  - InternalName (exact match)
  - RepoUrl (non-empty exact string match - PluginInstallerWindow pairs
    installed plugins to feed entries by InternalName == && RepoUrl ==,
    and grays out "Receive plugin testing versions" whenever they differ)
  - AssemblyVersion vs AssemblyVersion (production) or TestingAssemblyVersion (testing)
  - DalamudApiLevel vs DalamudApiLevel (production) or TestingDalamudApiLevel (testing),
    including presence of TestingDalamudApiLevel whenever testing is checked
  - IsTestingExclusive vs 0.0.0.0 consistency and testing-exclusive download links
  - Standalone <Plugin>.json vs in-zip <Plugin>.json parity, plus <Plugin>.dll presence
  - Download URL version/asset match against the advertised channel version

Usage:
  python tools/check-dalamud-manifest.py --plugin <PluginName> --channel <production|testing> [--remote]
  python tools/check-dalamud-manifest.py --audit-all [--remote]

Exit codes:
  0 = all checked targets satisfy the Dalamud manifest contract
  1 = one or more contract violations
  2 = invalid arguments or unreadable pluginmaster.json
"""
from __future__ import annotations

import argparse
import io
import json
import re
import sys
import urllib.error
import urllib.request
import zipfile
from dataclasses import dataclass, field
from pathlib import Path
from typing import Callable

RELEASE_URL_RE = re.compile(
    r"^https://github\.com/[^/]+/[^/]+/releases/download/([^/]+)/([^/]+)$"
)
RAW_URL_RE = re.compile(
    r"^https://raw\.githubusercontent\.com/[^/]+/[^/]+/[^/]+/plugins/([^/]+)/(latest|testing)/(latest|testing)\.zip$"
)
VERSION_RE = re.compile(r"^\d+(?:\.\d+){1,3}$")


@dataclass
class ChannelAuditResult:
    plugin: str
    channel: str
    version: str | None
    errors: list[str] = field(default_factory=list)


def _is_positive_int(val: object) -> bool:
    return isinstance(val, int) and not isinstance(val, bool) and val > 0


def _is_nonempty_str(val: object) -> bool:
    return isinstance(val, str) and bool(val.strip())


def _default_fetch(url: str) -> bytes:
    req = urllib.request.Request(url, headers={"User-Agent": "lalalazy-manifest-check/1.0"})
    with urllib.request.urlopen(req, timeout=30) as resp:
        return resp.read()


def _validate_download_url(
    url: object, field_name: str, plugin: str, expected_version: str, channel: str
) -> list[str]:
    errors: list[str] = []
    if not _is_nonempty_str(url):
        return [f"{field_name} is missing or empty"]
    assert isinstance(url, str)
    if url != url.strip():
        errors.append(f"{field_name} has leading/trailing whitespace: {url!r}")
    url_s = url.strip()

    expected_tag = f"{plugin}-v{expected_version}"
    expected_asset = f"{plugin}.zip" if channel == "production" else f"{plugin}-testing.zip"
    expected_raw_dir = "latest" if channel == "production" else "testing"

    m_rel = RELEASE_URL_RE.match(url_s)
    if m_rel:
        tag, asset = m_rel.group(1), m_rel.group(2)
        if tag != expected_tag:
            errors.append(
                f"{field_name} tag '{tag}' does not match expected '{expected_tag}' ({url_s})"
            )
        if asset != expected_asset:
            errors.append(
                f"{field_name} asset '{asset}' does not match expected '{expected_asset}' ({url_s})"
            )
        return errors

    m_raw = RAW_URL_RE.match(url_s)
    if m_raw:
        raw_plugin, raw_dir, raw_zip = m_raw.group(1), m_raw.group(2), m_raw.group(3)
        if raw_plugin != plugin or raw_dir != expected_raw_dir or raw_zip != expected_raw_dir:
            errors.append(
                f"{field_name} raw path does not match plugins/{plugin}/{expected_raw_dir}/{expected_raw_dir}.zip ({url_s})"
            )
        return errors

    errors.append(
        f"{field_name} has unrecognized download URL format (expected GitHub Release or raw plugins/ URL): {url_s}"
    )
    return errors


def _validate_zip_bytes(
    zip_bytes: bytes,
    source_label: str,
    plugin: str,
    expected_version: str,
    expected_api: int | None,
    expected_repo_url: str | None,
) -> tuple[dict | None, list[str]]:
    errors: list[str] = []
    try:
        zf = zipfile.ZipFile(io.BytesIO(zip_bytes))
    except zipfile.BadZipFile as exc:
        return None, [f"{source_label}: invalid zip archive ({exc})"]

    with zf:
        names = set(zf.namelist())
        manifest_member = f"{plugin}.json"
        dll_member = f"{plugin}.dll"

        if dll_member not in names:
            errors.append(f"{source_label}: missing required assembly '{dll_member}' at zip root")

        if manifest_member not in names:
            errors.append(f"{source_label}: missing required manifest '{manifest_member}' at zip root")
            return None, errors

        try:
            raw = zf.read(manifest_member).decode("utf-8-sig")
            manifest = json.loads(raw)
        except Exception as exc:
            errors.append(f"{source_label}: could not parse '{manifest_member}' as JSON ({exc})")
            return None, errors

    if not isinstance(manifest, dict):
        errors.append(f"{source_label}: '{manifest_member}' must be a JSON object")
        return None, errors

    internal_name = manifest.get("InternalName")
    if internal_name != plugin:
        errors.append(
            f"{source_label}: InternalName is {internal_name!r}, expected {plugin!r}"
        )

    asm_ver = manifest.get("AssemblyVersion")
    if asm_ver != expected_version:
        errors.append(
            f"{source_label}: AssemblyVersion is {asm_ver!r}, expected {expected_version!r}"
        )

    api_val = manifest.get("DalamudApiLevel")
    if not _is_positive_int(api_val):
        errors.append(
            f"{source_label}: DalamudApiLevel is missing or invalid ({api_val!r}), expected {expected_api!r}"
        )
    elif expected_api is not None and api_val != expected_api:
        errors.append(
            f"{source_label}: DalamudApiLevel is {api_val!r}, expected {expected_api!r}"
        )

    repo_url = manifest.get("RepoUrl")
    if not _is_nonempty_str(repo_url):
        errors.append(
            f"{source_label}: RepoUrl is missing/empty (expected {expected_repo_url!r})"
        )
    elif expected_repo_url is not None and repo_url != expected_repo_url:
        errors.append(
            f"{source_label}: RepoUrl is {repo_url!r}, expected pluginmaster.json value {expected_repo_url!r}"
        )

    return manifest, errors


def validate_channel(
    repo_root: Path,
    master_entries: list[dict],
    plugin: str,
    channel: str,
    remote: bool = False,
    fetcher: Callable[[str], bytes] | None = None,
) -> list[str]:
    if channel not in ("production", "testing"):
        return [f"invalid channel {channel!r}; expected 'production' or 'testing'"]

    matches = [e for e in master_entries if isinstance(e, dict) and e.get("InternalName") == plugin]
    if not matches:
        return [f"pluginmaster.json has no entry with InternalName == {plugin!r}"]
    if len(matches) > 1:
        return [f"pluginmaster.json has {len(matches)} duplicate entries for {plugin!r}"]
    entry = matches[0]

    errors: list[str] = []

    # 1. IsTestingExclusive vs 0.0.0.0 consistency
    is_testing_excl = bool(entry.get("IsTestingExclusive", False))
    prod_ver = entry.get("AssemblyVersion")
    test_ver = entry.get("TestingAssemblyVersion")

    if is_testing_excl:
        if prod_ver != "0.0.0.0":
            errors.append(
                f"pluginmaster.json: IsTestingExclusive is true but AssemblyVersion is {prod_ver!r} (expected '0.0.0.0')"
            )
        if not _is_nonempty_str(test_ver) or test_ver == "0.0.0.0":
            errors.append(
                f"pluginmaster.json: IsTestingExclusive is true but TestingAssemblyVersion is {test_ver!r}"
            )
        if channel == "production":
            errors.append(
                f"pluginmaster.json: IsTestingExclusive is true; cannot validate/ship production channel"
            )
    else:
        if not _is_nonempty_str(prod_ver) or prod_ver == "0.0.0.0":
            errors.append(
                f"pluginmaster.json: AssemblyVersion is {prod_ver!r} while IsTestingExclusive is false (expected non-0.0.0.0 version or IsTestingExclusive=true)"
            )

    # 2. Feed RepoUrl
    feed_repo_url = entry.get("RepoUrl")
    if not _is_nonempty_str(feed_repo_url):
        errors.append("pluginmaster.json: RepoUrl is missing or empty")
        expected_repo_url = None
    else:
        assert isinstance(feed_repo_url, str)
        if feed_repo_url != feed_repo_url.strip() or not feed_repo_url.startswith(("https://", "http://")):
            errors.append(f"pluginmaster.json: RepoUrl is malformed: {feed_repo_url!r}")
        expected_repo_url = feed_repo_url

    # 3. Expected version and DalamudApiLevel for the target channel
    if channel == "production":
        expected_version = prod_ver if _is_nonempty_str(prod_ver) else ""
        if not expected_version or not VERSION_RE.match(expected_version):
            errors.append(f"pluginmaster.json: invalid AssemblyVersion {prod_ver!r}")
        raw_api = entry.get("DalamudApiLevel")
        if not _is_positive_int(raw_api):
            errors.append(f"pluginmaster.json: DalamudApiLevel is missing or invalid ({raw_api!r})")
            expected_api = None
        else:
            expected_api = raw_api
    else:
        expected_version = test_ver if _is_nonempty_str(test_ver) else ""
        if not expected_version or expected_version == "0.0.0.0" or not VERSION_RE.match(expected_version):
            errors.append(f"pluginmaster.json: invalid TestingAssemblyVersion {test_ver!r}")
        raw_tapi = entry.get("TestingDalamudApiLevel")
        if not _is_positive_int(raw_tapi):
            errors.append(
                f"pluginmaster.json: TestingDalamudApiLevel is missing or invalid ({raw_tapi!r}); Dalamud drops testing versions without it"
            )
            expected_api = None
        else:
            expected_api = raw_tapi

    # 4. Download URL contract
    if expected_version and VERSION_RE.match(expected_version):
        if channel == "production":
            inst = entry.get("DownloadLinkInstall")
            upd = entry.get("DownloadLinkUpdate")
            errors.extend(_validate_download_url(inst, "DownloadLinkInstall", plugin, expected_version, "production"))
            errors.extend(_validate_download_url(upd, "DownloadLinkUpdate", plugin, expected_version, "production"))
            if _is_nonempty_str(inst) and _is_nonempty_str(upd) and inst != upd:
                errors.append(f"DownloadLinkInstall ({inst}) != DownloadLinkUpdate ({upd})")
        else:
            tst = entry.get("DownloadLinkTesting")
            errors.extend(_validate_download_url(tst, "DownloadLinkTesting", plugin, expected_version, "testing"))
            if is_testing_excl:
                for field_name in ("DownloadLinkInstall", "DownloadLinkUpdate"):
                    val = entry.get(field_name)
                    if val != tst:
                        errors.append(
                            f"IsTestingExclusive is true so {field_name} ({val!r}) must equal DownloadLinkTesting ({tst!r})"
                        )

    # 5. Local zip and standalone manifest
    chan_dir = "latest" if channel == "production" else "testing"
    zip_name = f"{chan_dir}.zip"
    channel_path = repo_root / "plugins" / plugin / chan_dir
    zip_path = channel_path / zip_name
    standalone_path = channel_path / f"{plugin}.json"

    zip_manifest: dict | None = None
    if not zip_path.is_file():
        errors.append(f"missing local zip: {zip_path.relative_to(repo_root).as_posix()}")
    else:
        zip_manifest, z_errs = _validate_zip_bytes(
            zip_path.read_bytes(),
            zip_path.relative_to(repo_root).as_posix(),
            plugin,
            expected_version,
            expected_api,
            expected_repo_url,
        )
        errors.extend(z_errs)

    standalone_manifest: dict | None = None
    if not standalone_path.is_file():
        errors.append(
            f"missing standalone manifest: {standalone_path.relative_to(repo_root).as_posix()}"
        )
    else:
        try:
            standalone_manifest = json.loads(standalone_path.read_text(encoding="utf-8-sig"))
            if not isinstance(standalone_manifest, dict):
                errors.append(
                    f"standalone manifest {standalone_path.relative_to(repo_root).as_posix()} must be a JSON object"
                )
                standalone_manifest = None
        except Exception as exc:
            errors.append(
                f"could not parse standalone manifest {standalone_path.relative_to(repo_root).as_posix()} ({exc})"
            )

    if zip_manifest is not None and standalone_manifest is not None and zip_manifest != standalone_manifest:
        all_keys = sorted(set(zip_manifest.keys()) | set(standalone_manifest.keys()))
        diff_keys = [k for k in all_keys if zip_manifest.get(k) != standalone_manifest.get(k)]
        errors.append(
            f"standalone {plugin}.json drifts from in-zip {plugin}.json on keys: {', '.join(diff_keys)}"
        )

    # 6. Optional remote zip inspection
    if remote:
        target_url = (
            entry.get("DownloadLinkInstall")
            if channel == "production"
            else entry.get("DownloadLinkTesting")
        )
        if not _is_nonempty_str(target_url):
            errors.append(f"remote check: no download URL advertised for {channel}")
        else:
            assert isinstance(target_url, str)
            fetch_fn = fetcher or _default_fetch
            try:
                remote_bytes = fetch_fn(target_url)
            except (urllib.error.URLError, OSError, Exception) as exc:
                errors.append(f"remote check: failed to fetch {target_url} ({exc})")
            else:
                remote_manifest, r_errs = _validate_zip_bytes(
                    remote_bytes,
                    f"remote zip ({target_url})",
                    plugin,
                    expected_version,
                    expected_api,
                    expected_repo_url,
                )
                errors.extend(r_errs)
                if (
                    remote_manifest is not None
                    and zip_manifest is not None
                    and remote_manifest != zip_manifest
                ):
                    all_keys = sorted(set(remote_manifest.keys()) | set(zip_manifest.keys()))
                    diff_keys = [
                        k for k in all_keys if remote_manifest.get(k) != zip_manifest.get(k)
                    ]
                    errors.append(
                        f"remote zip manifest drifts from local zip manifest on keys: {', '.join(diff_keys)}"
                    )

    return errors


def load_pluginmaster(repo_root: Path) -> list[dict]:
    master_path = repo_root / "pluginmaster.json"
    if not master_path.is_file():
        raise FileNotFoundError(f"pluginmaster.json not found at {master_path}")
    data = json.loads(master_path.read_text(encoding="utf-8-sig"))
    if not isinstance(data, list):
        raise ValueError("pluginmaster.json top-level JSON must be a list")
    return data


def audit_all(
    repo_root: Path,
    remote: bool = False,
    fetcher: Callable[[str], bytes] | None = None,
) -> tuple[list[ChannelAuditResult], list[str]]:
    entries = load_pluginmaster(repo_root)
    src_dir = repo_root / "src"
    results: list[ChannelAuditResult] = []
    skipped: list[str] = []

    for entry in entries:
        if not isinstance(entry, dict):
            continue
        plugin = entry.get("InternalName")
        if not _is_nonempty_str(plugin):
            continue
        assert isinstance(plugin, str)
        if not (src_dir / plugin).is_dir():
            skipped.append(plugin)
            continue

        is_testing_excl = bool(entry.get("IsTestingExclusive", False))
        prod_ver = entry.get("AssemblyVersion")
        test_ver = entry.get("TestingAssemblyVersion")

        # Audit production unless cleanly testing-exclusive (IsTestingExclusive=true & 0.0.0.0)
        if not (is_testing_excl and prod_ver == "0.0.0.0"):
            errs = validate_channel(
                repo_root, entries, plugin, "production", remote=remote, fetcher=fetcher
            )
            results.append(ChannelAuditResult(plugin, "production", prod_ver, errs))

        # Audit testing whenever TestingAssemblyVersion is set or IsTestingExclusive is true
        if _is_nonempty_str(test_ver) or is_testing_excl:
            errs = validate_channel(
                repo_root, entries, plugin, "testing", remote=remote, fetcher=fetcher
            )
            results.append(ChannelAuditResult(plugin, "testing", test_ver, errs))

    return results, skipped


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Validate Dalamud plugin zip/manifest contract against pluginmaster.json."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parent.parent,
        help="Path to lalalazy repository root (defaults to parent of tools/).",
    )
    parser.add_argument("--plugin", help="Plugin InternalName to validate.")
    parser.add_argument(
        "--channel",
        choices=("production", "testing"),
        help="Channel to validate with --plugin.",
    )
    parser.add_argument(
        "--audit-all",
        action="store_true",
        help="Audit every roster plugin under src/ across production and testing channels.",
    )
    parser.add_argument(
        "--remote",
        action="store_true",
        help="Also fetch and validate the live zip bytes advertised in pluginmaster.json.",
    )
    args = parser.parse_args(argv)

    if args.audit_all and (args.plugin or args.channel):
        sys.stderr.write("ERROR: --audit-all cannot be combined with --plugin/--channel.\n")
        return 2
    if not args.audit_all and not (args.plugin and args.channel):
        sys.stderr.write("ERROR: specify either --audit-all or both --plugin and --channel.\n")
        return 2

    repo_root = args.repo_root.resolve()
    try:
        entries = load_pluginmaster(repo_root)
    except Exception as exc:
        sys.stderr.write(f"ERROR: failed to read pluginmaster.json: {exc}\n")
        return 2

    if args.audit_all:
        results, skipped = audit_all(repo_root, remote=args.remote)
        passed = [r for r in results if not r.errors]
        failed = [r for r in results if r.errors]
        for r in results:
            ver_s = r.version or "<missing>"
            if not r.errors:
                print(f"PASS  {r.plugin:<22s} {r.channel:<10s} {ver_s}")
            else:
                print(f"FAIL  {r.plugin:<22s} {r.channel:<10s} {ver_s}")
                for e in r.errors:
                    print(f"        - {e}")
        if skipped:
            print(f"SKIP  external (not under src/): {', '.join(skipped)}")
        roster_count = len({r.plugin for r in results})
        mode = "local+remote" if args.remote else "local"
        print(
            f"Summary ({mode}): {len(results)} channel targets across {roster_count} roster plugins - "
            f"{len(passed)} PASS, {len(failed)} FAIL."
        )
        return 0 if not failed else 1

    errs = validate_channel(repo_root, entries, args.plugin, args.channel, remote=args.remote)
    if not errs:
        mode = " (local+remote)" if args.remote else ""
        print(f"OK: {args.plugin} ({args.channel}){mode} satisfies the Dalamud manifest contract.")
        return 0

    print(f"FAIL: {args.plugin} ({args.channel}) violated the Dalamud manifest contract:")
    for e in errs:
        print(f"  - {e}")
    return 1


if __name__ == "__main__":
    sys.exit(main())
