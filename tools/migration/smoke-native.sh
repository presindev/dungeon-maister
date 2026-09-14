#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
case "$(uname -s)" in
  Darwin) DM_DEFAULT_PLAYER="$PWD/var/builds/mac/Dungeon mAIster.app/Contents/MacOS/Dungeon mAIster" ;;
  Linux) DM_DEFAULT_PLAYER="$PWD/var/builds/linux/Dungeon mAIster.x86_64" ;;
  *) echo 'Use smoke-windows.ps1 on Windows.' >&2; exit 2 ;;
esac
DM_PLAYER="${DM_PLAYER_PATH:-$DM_DEFAULT_PLAYER}"
if [ ! -x "$DM_PLAYER" ]; then echo "Missing executable: $DM_PLAYER" >&2; exit 1; fi
DM_QA_ROOT=$(mktemp -d "${TMPDIR:-/tmp}/dm-native-smoke.XXXXXX")
mkdir "$DM_QA_ROOT/saves"
echo "Isolated smoke output: $DM_QA_ROOT"
DM_UNITY_SAVE_DIR="$DM_QA_ROOT/saves" "$DM_PLAYER" --dm-smoke "$DM_QA_ROOT" -logFile "$DM_QA_ROOT/player.log"
python3 - "$DM_QA_ROOT/result.json" <<'PY'
import json, sys
from pathlib import Path
result = json.loads(Path(sys.argv[1]).read_text())
if not result.get('passed'):
    raise SystemExit(result.get('error') or 'Runtime smoke failed')
print('PASS: native runtime smoke on Unity ' + result['unity'])
PY
