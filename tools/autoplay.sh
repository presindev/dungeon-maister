#!/bin/sh
# Runs the game through an autoplay script on a scratch save database (never the player's saves).
#   tools/autoplay.sh <script> [scripted|live]     env: DM_OUT (screenshot folder), DM_DEV_DB, DM_RES (default 1600x900)
. "$(dirname "$0")/env.sh"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SCRIPT="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"; MODE="${2:-scripted}"
DB="${DM_DEV_DB:-$ROOT/var/dev/autoplay-$(basename "$SCRIPT" .txt).sqlite}"
mkdir -p "$(dirname "$DB")"
[ "${DM_KEEP_DB:-0}" = "1" ] || rm -f "$DB" "$DB-wal" "$DB-shm"
[ "$MODE" = "scripted" ] && export DM_MODEL=scripted
DM_SAVE_DB="$DB" DM_SETTINGS="$ROOT/var/dev/settings.cfg" DM_AUTOPLAY="$SCRIPT" "$GODOT" --path "$ROOT/game" --resolution "${DM_RES:-1600x900}" 2>&1
