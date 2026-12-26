#!/usr/bin/env bash
# tools/qa-kit.sh - build + run test harnesses, and FAIL when a build fails.
#
# Why (2026-12-26, t_d2608dd4): every nightly run hand-rolled a "QA kit" under C:/temp that
# looped over the harnesses like this:
#     dotnet build tests/<H> -c Release ... ; echo "build_rc=$?" >> summary.txt
#     dotnet run --no-build tests/<H> ... ; echo "run_rc=$?"  >> summary.txt
# and exited 0 no matter what those lines said. On 2026-12-17 and 2026-12-21 the
# LazyWTMath.HookTeardownHarness build failed (CS0012: FFXIVClientStructs unresolved) and the
# kit went on to run the STALE binary from an earlier build with --no-build, so summary.txt
# said run_rc=0 and the run was reported green with a harness that had not compiled.
# This kit is the fixed shape:
#   * a build that exits non-zero OR logs `error CS` / `error MSB` is FAIL(build), and that
#     harness is NOT run (never --no-build against a stale binary);
#   * a run that exits non-zero OR prints a line starting with FAIL is FAIL(run);
#   * the kit exits 1 when any check failed. summary.txt and qa.done are written either way,
#     and every summary line ends in RESULT=PASS / FAIL(build) / FAIL(run).
#
# Usage:
#   tools/qa-kit.sh [-o OUT_DIR] <harness>...      harness = a project folder under tests/
#   e.g. QA_KIT_LIB=C:/Users/dajoey/.dalamud-refs/15.0.5.0 \
#        tools/qa-kit.sh -o C:/temp/t_x/qa LazyWTMath.Harness LazyWTMath.HookTeardownHarness LazyWTMath.UiHarness
#
# Env:
#   QA_KIT_LIB=<dir>        pass -p:DalamudLibPath=<dir>/ (the trailing slash is guaranteed) to
#                           every build and run, and DALAMUD_HOME=<dir> to every run. Use the
#                           DalamudPinVersion payload for the LazyWTMath / LazyHub harnesses
#                           (nightly RUNBOOK section 5). Unset: the projects' own defaults
#                           apply (DalamudPin.props, DALAMUD_HOME, the XIVLauncher dev folder).
#   QA_KIT_BUILD_ONLY=1     build, do not run.
#   QA_KIT_NO_HEARTBEAT=1   do not call nightly-gates.sh heartbeat between harnesses. It is
#                           called when C:/Scripts/nightly-upstream-merge/nightly-gates.sh
#                           exists; a missing run state or a foreign owner tag makes that a
#                           quiet no-op.
set -u

GATES=/c/Scripts/nightly-upstream-merge/nightly-gates.sh
OUT=/c/temp/qa-kit
usage() { sed -n '2,36p' "$0"; }
while getopts "o:h" opt; do
  case "$opt" in
    o) OUT="$OPTARG" ;;
    *) usage; exit 2 ;;
  esac
done
shift $((OPTIND - 1))
[ $# -gt 0 ] || { echo "qa-kit: no harness named" >&2; usage >&2; exit 2; }

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO_ROOT" || exit 1
mkdir -p "$OUT"
SUMMARY="$OUT/summary.txt"
rm -f "$OUT/qa.done"

LIBARGS=()
RUNENV=()
LIBNOTE="project defaults"
if [ -n "${QA_KIT_LIB:-}" ]; then
  [ -d "$QA_KIT_LIB" ] || { echo "qa-kit: QA_KIT_LIB=$QA_KIT_LIB is not a folder" >&2; exit 2; }
  LIB="${QA_KIT_LIB%/}/"
  LIBARGS=(-p:DalamudLibPath="$LIB")
  RUNENV=("DALAMUD_HOME=$LIB")
  LIBNOTE="$LIB"
fi

heartbeat() {
  [ "${QA_KIT_NO_HEARTBEAT:-0}" = "1" ] && return 0
  [ -f "$GATES" ] || return 0
  bash "$GATES" heartbeat >/dev/null 2>&1 || true
}

errors_in() { grep -a -c -E 'error (CS|MSB)[0-9]+' "$1" 2>/dev/null || true; }
error_line() { grep -a -E '^[[:space:]]+[0-9]+ Error\(s\)' "$1" | tr -d '\r' | tr -s ' ' | tr '\n' ' '; }

{
  echo "qa-kit start $(date -u +%FT%TZ) head=$(git rev-parse --short HEAD 2>/dev/null) branch=$(git rev-parse --abbrev-ref HEAD 2>/dev/null) lib=$LIBNOTE"
} > "$SUMMARY"
echo "qa-kit: repo $(pwd) @ $(git rev-parse --short HEAD 2>/dev/null), Dalamud payload: $LIBNOTE, logs in $OUT"

overall=0
for H in "$@"; do
  if [ ! -d "tests/$H" ]; then
    echo "$H RESULT=FAIL(no project folder tests/$H)" >> "$SUMMARY"
    echo "FAIL(no project) $H"
    overall=1
    continue
  fi
  hb="$OUT/hb-$H.log"
  hr="$OUT/hr-$H.log"
  rm -f "$hr"
  heartbeat
  dotnet build "tests/$H" -c Release ${LIBARGS[@]+"${LIBARGS[@]}"} > "$hb" 2>&1
  brc=$?
  ecs="$(errors_in "$hb")"
  errs="$(error_line "$hb")"
  if [ "$brc" -ne 0 ] || [ "$ecs" -gt 0 ]; then
    echo "$H build_rc=$brc $errs RESULT=FAIL(build) - not run (a stale binary would answer for it)" >> "$SUMMARY"
    echo "FAIL(build) $H build_rc=$brc $errs"
    grep -a -m 3 -E 'error (CS|MSB)[0-9]+' "$hb" | tr -d '\r' | cut -c1-220
    overall=1
    continue
  fi
  if [ "${QA_KIT_BUILD_ONLY:-0}" = "1" ]; then
    echo "$H build_rc=$brc $errs RESULT=PASS(build only)" >> "$SUMMARY"
    echo "PASS(build only) $H"
    continue
  fi
  env ${RUNENV[@]+"${RUNENV[@]}"} dotnet run --project "tests/$H" -c Release --no-build ${LIBARGS[@]+"${LIBARGS[@]}"} > "$hr" 2>&1
  rrc=$?
  faillines="$(grep -a -c -E '^FAIL' "$hr" 2>/dev/null || true)"
  verdict="$(grep -a -v '^PASS' "$hr" | tr -d '\r' | grep -a -E '^(OK|FAILED|FAIL|SUMMARY|[0-9]+ (pass|fail|checked))' | tail -4 | tr '\n' ';')"
  if [ "$rrc" -ne 0 ] || [ "$faillines" -gt 0 ]; then
    echo "$H run_rc=$rrc failLines=$faillines | $verdict RESULT=FAIL(run)" >> "$SUMMARY"
    echo "FAIL(run) $H run_rc=$rrc | $verdict"
    overall=1
  else
    echo "$H run_rc=$rrc | $verdict RESULT=PASS" >> "$SUMMARY"
    echo "PASS $H run_rc=$rrc | $verdict"
  fi
done

if [ "$overall" -eq 0 ]; then result=PASS; else result=FAIL; fi
echo "qa-kit finish $(date -u +%FT%TZ) RESULT=$result" >> "$SUMMARY"
touch "$OUT/qa.done"
echo "---- $SUMMARY ----"
cat "$SUMMARY"
exit "$overall"
