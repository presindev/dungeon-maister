#!/bin/sh
# Play the game yourself, with sound: tools/play.sh
cd "$(dirname "$0")/.." && . tools/env.sh && DM_SOUND=1 exec tools/godot --path game "$@"
