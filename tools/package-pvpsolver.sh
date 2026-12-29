#!/usr/bin/env bash
# tools/package-pvpsolver.sh
#
# Builds PvPSolver and packages it for the lalalazy custom plugin repo.
# Produces a Dalamud-compatible plugin zip with the same file shape as the
# existing production build shape (PvPSolver.dll, ECommons.dll,
# PvPSolver.json — without .pdb/.xml/.deps.json to keep the zip small).
#
# Usage:
#   tools/package-pvpsolver.sh testing            # → plugins/PvPSolver/testing/testing.zip
#   tools/package-pvpsolver.sh production         # → plugins/PvPSolver/latest/latest.zip
#   tools/package-pvpsolver.sh testing 0.2.0.3    # override AssemblyVersion in the zip's manifest
#
# The script commits the two release-owned paths itself (testing.zip + PvPSolver.json, message
# "release: PvPSolver <ver> (<channel>) [packager]"), pushes HEAD:main and verifies
# origin/main == HEAD - unless PVP_PACKAGER_NO_PUSH=1 (commit, no push) or
# PVP_PACKAGER_NO_COMMIT=1 (the pre-2026-12-26 behaviour: leave both files for you to commit).
# Publish the release with the full SHA it prints:
#   . ./tools/PackageRelease.ps1
#   Publish-PluginRelease -PluginName PvPSolver -Version <ver> -Channel <channel> -ZipPath <zip> -TargetCommit <full 40-hex SHA>
# then in-game switch between production and testing via /xlplugins -> toggle "Test plugin builds" on PvP Solver.
#
# Prereqs: .NET 10 SDK on PATH, NuGet sources configured (nuget.org), python (pinned below).
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$REPO_ROOT/src/PvPSolver"
MASTER="$REPO_ROOT/pluginmaster.json"

# Pinned interpreter: a bare `python3` resolves to the WindowsApps execution-alias
# stub on DAJOEYROG (rc 49, "Python was not found"), which killed the manifest-patch
# and zip steps after a successful build. Same pin as verify-release.sh; override
# with PVP_PACKAGER_PY, python3 stays the fallback for non-Windows machines.
PYTHON="${PVP_PACKAGER_PY:-/c/Users/dajoey/AppData/Local/Programs/Python/Python312/python.exe}"
[ -x "$PYTHON" ] || PYTHON="$(command -v python3 || true)"
[ -n "${PYTHON:-}" ] || { echo "ERROR: no python available (set PVP_PACKAGER_PY)" >&2; exit 1; }

CHANNEL="${1:-}"
OVERRIDE_VERSION="${2:-}"

case "$CHANNEL" in
  testing)
    OUT_DIR="$REPO_ROOT/plugins/PvPSolver/testing"
    OUT_ZIP="$OUT_DIR/testing.zip"
    REL_DIR="plugins/PvPSolver/testing"
    REL_ZIP="$REL_DIR/testing.zip"
    VERSION_FIELD="TestingAssemblyVersion"
    ;;
  production)
    OUT_DIR="$REPO_ROOT/plugins/PvPSolver/latest"
    OUT_ZIP="$OUT_DIR/latest.zip"
    REL_DIR="plugins/PvPSolver/latest"
    REL_ZIP="$REL_DIR/latest.zip"
    VERSION_FIELD="AssemblyVersion"
    ;;
  *)
    echo "Usage: $0 {testing|production} [version-override]" >&2
    exit 1
    ;;
esac

if [ -n "$OVERRIDE_VERSION" ]; then
  VERSION="$OVERRIDE_VERSION"
else
  VERSION="$("$PYTHON" -c "
import json,sys
with open(sys.argv[1]) as f: m = json.load(f)
e = next(p for p in m if p['InternalName']=='PvPSolver')
print(e.get('${VERSION_FIELD}', e['AssemblyVersion']))" "$MASTER")"
fi

if [ -z "$VERSION" ]; then
  echo "ERROR: could not resolve version (no $VERSION_FIELD or AssemblyVersion in pluginmaster.json)" >&2
  exit 1
fi

echo "==> Channel:  $CHANNEL"
echo "==> Version:  $VERSION"
echo "==> Output:   $OUT_ZIP"
echo

rm -rf \
  "$SRC/PvPSolver.Basic/obj" \
  "$SRC/PvPSolver/obj" \
  "$SRC/PvPSolver.SourceGenerators/obj"

echo "==> Building..."
(cd "$SRC" && dotnet build --configuration Release --nologo --verbosity minimal)

# Stage payload from build outputs
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

# Locate built manifest
BUILT_MANIFEST=""
for cand in "$SRC/bin/Release/PvPSolver/PvPSolver.json" "$SRC/PvPSolver/bin/Release/PvPSolver.json"; do
  if [ -f "$cand" ]; then BUILT_MANIFEST="$cand"; break; fi
done
if [ -z "$BUILT_MANIFEST" ]; then
  echo "ERROR: built PvPSolver.json not found" >&2
  exit 1
fi
cp "$BUILT_MANIFEST" "$STAGE/PvPSolver.json"

# Locate built DLLs
for dll in PvPSolver.dll ECommons.dll; do
  src_dll=""
  for cand in \
      "$SRC/bin/Release/$dll" \
      "$SRC/PvPSolver/bin/Release/$dll" \
      "$SRC/PvPSolver.Basic/bin/x64/Release/net10.0-windows10.0.26100.0/$dll"; do
    if [ -f "$cand" ]; then src_dll="$cand"; break; fi
  done
  if [ -z "$src_dll" ]; then
    echo "ERROR: could not locate built $dll" >&2
    exit 1
  fi
  cp "$src_dll" "$STAGE/$dll"
done

# Patch AssemblyVersion in the staged manifest and carry the fresh Changelog
# from the pluginmaster PvPSolver entry (same read the version step does).
# The build-template manifest's Changelog is frozen at template-era text;
# pluginmaster.json is the source of truth for release notes, and every
# historically shipped zip embedded the pluginmaster changelog.
"$PYTHON" - "$STAGE/PvPSolver.json" "$VERSION" "$MASTER" <<'PY'
import json, sys
path, version, master = sys.argv[1], sys.argv[2], sys.argv[3]
with open(master, encoding='utf-8-sig') as f:
    entries = json.load(f)
entry = next(e for e in entries if e.get('InternalName') == 'PvPSolver')
changelog = entry.get('Changelog')
if not changelog:
    raise SystemExit('ERROR: pluginmaster PvPSolver entry has no Changelog; refusing to embed stale template text')
repo_url = (entry.get('RepoUrl') or '').strip()
if not repo_url:
    raise SystemExit('ERROR: pluginmaster PvPSolver entry has no RepoUrl; refusing to ship broken manifest')
with open(path, encoding='utf-8-sig') as f:
    data = json.load(f)
data['AssemblyVersion'] = version
data['Changelog'] = changelog
data['RepoUrl'] = repo_url
with open(path, 'w', encoding='utf-8') as f:
    json.dump(data, f, indent=2)
PY

mkdir -p "$OUT_DIR"
rm -f "$OUT_ZIP"

# Zip via Python (Git Bash on Windows has no `zip`)
"$PYTHON" - "$OUT_ZIP" "$STAGE" <<'PY'
import os, sys, zipfile
out, stage = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as zf:
    for name in ['PvPSolver.dll', 'ECommons.dll', 'PvPSolver.json']:
        zf.write(os.path.join(stage, name), arcname=name)
PY

cp "$STAGE/PvPSolver.json" "$OUT_DIR/PvPSolver.json"

# Hard Dalamud manifest-contract gate (fail-closed): validate the freshly packaged
# zip + standalone manifest against pluginmaster.json before committing or pushing.
MANIFEST_GATE="$REPO_ROOT/tools/check-dalamud-manifest.py"
if [ ! -f "$MANIFEST_GATE" ]; then
  echo "ERROR: Dalamud manifest gate missing: $MANIFEST_GATE" >&2
  exit 1
fi
echo "==> Running Dalamud manifest-contract gate..."
"$PYTHON" "$MANIFEST_GATE" --repo-root "$REPO_ROOT" --plugin PvPSolver --channel "$CHANNEL"

# ---------------------------------------------------------------------------
# Release commit (2026-12-26, pinned finding p_04cfb4e3 / card t_b732df2c).
# Until now this script left the zip + manifest uncommitted ("after running, commit +
# push") while Publish-PluginRelease tags whatever -TargetCommit names. Package-Plugin.ps1
# commits its own output and publishes with the pushed SHA; this path did not, and a
# release published before the hand commit was tagged on a commit that carries no zip
# (PvPSolver 0.1.2.46). So: commit ONLY the two release-owned paths (a pathspec commit
# leaves anything else staged untouched), push HEAD:main, and prove origin/main == HEAD
# before the SHA is handed to the publisher.
# ---------------------------------------------------------------------------
if [ "${PVP_PACKAGER_NO_COMMIT:-0}" = "1" ]; then
  echo "==> PVP_PACKAGER_NO_COMMIT=1: $REL_ZIP and $REL_DIR/PvPSolver.json are left uncommitted."
else
  git -C "$REPO_ROOT" add -- "$REL_ZIP" "$REL_DIR/PvPSolver.json"
  if [ -n "$(git -C "$REPO_ROOT" status --porcelain -- "$REL_ZIP" "$REL_DIR/PvPSolver.json")" ]; then
    git -C "$REPO_ROOT" commit -q -m "release: PvPSolver $VERSION ($CHANNEL) [packager]" -- "$REL_ZIP" "$REL_DIR/PvPSolver.json" \
      || { echo "ERROR: the release commit failed (git's message is above - a fresh checkout without user.name/user.email fails here). Fix it, then re-run with PVP_PACKAGER_NO_COMMIT=1 and commit by hand." >&2; exit 1; }
    echo "==> Release commit: $(git -C "$REPO_ROOT" rev-parse --short HEAD)  ($REL_ZIP, $REL_DIR/PvPSolver.json)"
  else
    echo "==> Nothing to commit: HEAD $(git -C "$REPO_ROOT" rev-parse --short HEAD) already carries identical $REL_ZIP / PvPSolver.json."
  fi
  HEAD_SHA="$(git -C "$REPO_ROOT" rev-parse HEAD)"
  if [ "${PVP_PACKAGER_NO_PUSH:-0}" = "1" ]; then
    echo "==> PVP_PACKAGER_NO_PUSH=1: NOT pushed. Do not publish until 'git push origin HEAD:main' lands;"
    echo "    -TargetCommit must then be: $HEAD_SHA"
  else
    git -C "$REPO_ROOT" push -q origin HEAD:main || { echo "ERROR: push of HEAD:main failed (git's message is above). Release commit $HEAD_SHA is local only - do not publish until it is on origin/main." >&2; exit 1; }
    REMOTE_SHA="$(git -C "$REPO_ROOT" ls-remote origin refs/heads/main | cut -f1)"
    if [ "$REMOTE_SHA" != "$HEAD_SHA" ]; then
      echo "ERROR: origin/main is $REMOTE_SHA but the release commit is $HEAD_SHA - refusing to name a target commit. Push the release commit, then re-run." >&2
      exit 1
    fi
    echo "==> origin/main == HEAD: $HEAD_SHA"
    echo "==> Publish with -TargetCommit $HEAD_SHA"
  fi
fi

echo
echo "==> Done."
ls -la "$OUT_DIR"
echo
echo "==> Inside zip:"
"$PYTHON" -c "
import zipfile, sys
with zipfile.ZipFile(sys.argv[1]) as z:
    for i in z.infolist(): print(f'{i.file_size:>10}  {i.filename}')" "$OUT_ZIP"
