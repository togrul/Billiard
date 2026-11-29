#!/usr/bin/env bash
# Headless Unity driver. Never open the Unity Editor GUI — use this.
#
#   ./tools/unity.sh open      first import / compile only (slow the first time)
#   ./tools/unity.sh setup     player settings (ids, portrait, IL2CPP, input system)
#   ./tools/unity.sh scene     Main.unity, materials and textures from code
#   ./tools/unity.sh shots     render the table to logs/shots/*.png (needs a display: runs with graphics)
#   ./tools/unity.sh test      EditMode tests  (results: logs/test-results-EditMode.xml)
#   ./tools/unity.sh android   builds/android/kiy.apk
#   ./tools/unity.sh ios       builds/ios (Xcode project); KIY_IOS_SIMULATOR=1 → builds/ios-sim
#   ./tools/unity.sh art       every store item's in-game look → logs/art/unity (PlayMode ArtShots; make art-check)
#   ./tools/unity.sh all       open + setup + scene + test
#   ./tools/unity.sh errors    print compile errors from the last logs
#
# Unity path: $UNITY_PATH, else the version in client/ProjectSettings/ProjectVersion.txt, else newest 6000.* in Unity Hub.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/client"
LOGS="$ROOT/logs"
mkdir -p "$LOGS"

find_unity() {
  if [[ -n "${UNITY_PATH:-}" ]]; then echo "$UNITY_PATH"; return; fi
  local hubs=("/Applications/Unity/Hub/Editor" "$HOME/Applications/Unity/Hub/Editor" "$HOME/Unity/Hub/Editor")
  local ver=""
  [[ -f "$PROJECT/ProjectSettings/ProjectVersion.txt" ]] && ver="$(awk '/m_EditorVersion:/{print $2}' "$PROJECT/ProjectSettings/ProjectVersion.txt")"
  for hub in "${hubs[@]}"; do
    [[ -d "$hub" ]] || continue
    local dir=""
    if [[ -n "$ver" && -d "$hub/$ver" ]]; then dir="$hub/$ver"; else dir="$(ls -d "$hub"/6000.* 2>/dev/null | sort -V | tail -1 || true)"; fi
    [[ -n "$dir" ]] || continue
    for bin in "$dir/Unity.app/Contents/MacOS/Unity" "$dir/Editor/Unity"; do
      [[ -x "$bin" ]] && { echo "$bin"; return; }
    done
  done
  echo "ERROR: Unity 6 not found. Install Unity 6 via Unity Hub or set UNITY_PATH." >&2
  exit 2
}

UNITY="$(find_unity)"

show_errors() {
  local log="$1"
  echo "---- errors from $log ----"
  grep -E "error CS[0-9]+|\[AVTOS\] FAIL|Exception|Scripts have compiler errors|executeMethod .* could not be found" "$log" | sort -u | tail -40 || true
}

unity_run() {  # $1 = log name, rest = unity args
  local name="$1"; shift
  local log="$LOGS/unity-$name.log"
  echo "▶ unity $name  (log: logs/unity-$name.log)"
  if ! "$UNITY" -batchmode -nographics -projectPath "$PROJECT" -logFile "$log" "$@"; then
    show_errors "$log"; exit 1
  fi
  grep -E "\[AVTOS\]" "$log" | tail -8 || true
}

method() { unity_run "$1" -quit -executeMethod "Kiy.EditorTools.CLI.$1"; }

# A build opens the project on its own platform: editor code behind #if UNITY_ANDROID / UNITY_IOS
# (DeepLinkManifest, IosPush) only compiles when the editor starts on that target, not when the build switches to it.
build() { unity_run "$1" -quit -buildTarget "$2" -executeMethod "Kiy.EditorTools.CLI.$1"; }

# Same as method, but with a graphics device so cameras can render.
method_gfx() {
  local log="$LOGS/unity-$1.log"
  echo "▶ unity $1 with graphics  (log: logs/unity-$1.log)"
  if ! "$UNITY" -batchmode -projectPath "$PROJECT" -logFile "$log" -quit -executeMethod "Kiy.EditorTools.CLI.$1"; then
    show_errors "$log"; exit 1
  fi
  grep -E "\[KIY\]" "$log" | tail -8 || true
}

run_tests() {
  local results="$LOGS/test-results-EditMode.xml" log="$LOGS/unity-test-EditMode.log"
  rm -f "$results"
  echo "▶ unity tests EditMode  (log: logs/unity-test-EditMode.log)"
  set +e
  "$UNITY" -batchmode -nographics -projectPath "$PROJECT" -runTests -testPlatform EditMode -testResults "$results" -logFile "$log"
  local code=$?
  set -e
  if [[ ! -f "$results" ]]; then echo "No test results — compile error?"; show_errors "$log"; exit 1; fi
  python3 - "$results" <<'PY'
import sys, xml.etree.ElementTree as ET
r = ET.parse(sys.argv[1]).getroot()
print(f"EditMode: total={r.get('total')} passed={r.get('passed')} failed={r.get('failed')} skipped={r.get('skipped')}")
for tc in r.iter('test-case'):
    if tc.get('result') == 'Failed':
        msg = tc.find('./failure/message')
        print(f"  ✗ {tc.get('fullname')}: {(msg.text or '').strip()[:300] if msg is not None else ''}")
PY
  exit $code
}

# PlayMode tests need a graphics device (they render UI into textures)
run_playmode() {
  local results="$LOGS/test-results-PlayMode.xml" log="$LOGS/unity-test-PlayMode.log"
  rm -f "$results"
  echo "▶ unity tests PlayMode  (log: logs/unity-test-PlayMode.log)"
  set +e
  "$UNITY" -batchmode -projectPath "$PROJECT" -runTests -testPlatform PlayMode -testResults "$results" -logFile "$log"
  local code=$?
  set -e
  if [[ ! -f "$results" ]]; then echo "No test results — compile error?"; show_errors "$log"; exit 1; fi
  python3 - "$results" <<'PY'
import sys, xml.etree.ElementTree as ET
r = ET.parse(sys.argv[1]).getroot()
print(f"PlayMode: total={r.get('total')} passed={r.get('passed')} failed={r.get('failed')}")
for tc in r.iter('test-case'):
    if tc.get('result') == 'Failed':
        msg = tc.find('./failure/message')
        print(f"  ✗ {tc.get('fullname')}: {(msg.text or '').strip()[:400] if msg is not None else ''}")
PY
  return $code
}

# The in-game look of every store item (Tests/PlayMode/ArtShots.cs) for tools/design/art_check.py
run_art() {
  local results="$LOGS/test-results-Art.xml" log="$LOGS/unity-art.log"
  rm -f "$results"
  echo "▶ unity art shots  (log: logs/unity-art.log)"
  set +e
  KIY_ART_SHOTS=1 "$UNITY" -batchmode -projectPath "$PROJECT" -runTests -testPlatform PlayMode -testFilter Kiy.Tests.ArtShots -testResults "$results" -logFile "$log"
  local code=$?
  set -e
  if [[ ! -f "$results" ]]; then echo "No test results — compile error?"; show_errors "$log"; exit 1; fi
  grep -E "\[KIY\] art" "$log" | tail -1 || true
  if [[ $code -ne 0 ]]; then show_errors "$log"; fi
  return $code
}

case "${1:-}" in
  playmode) run_playmode ;;
  art)     run_art ;;
  open)    unity_run open -quit ;;
  setup)   method Setup ;;
  scene)   method BuildScene ;;
  shots)   method_gfx Shots ;;
  test)    run_tests ;;
  android) build BuildAndroid Android ;;
  ios)     build BuildIOS iOS ;;
  android-release) build BuildAndroidRelease Android ;;
  ios-release)     build BuildIOSRelease iOS ;;
  all)     unity_run open -quit; method Setup; method BuildScene; run_tests ;;
  errors)  for f in "$LOGS"/unity-*.log; do show_errors "$f"; done ;;
  *) sed -n '2,14p' "$0"; exit 1 ;;
esac
