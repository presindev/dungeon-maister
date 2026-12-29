# Source this file: `. tools/env.sh` — puts the user-local toolchain on PATH.
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
# Automated runs go through the wrapper: silent (dummy audio driver), one instance at a time, 30 fps.
# To play with sound use tools/play.sh.
export GODOT="$(cd "$(dirname "${BASH_SOURCE[0]:-${(%):-%x}}")" && pwd)/godot"
export GODOT_REAL="$HOME/.local/godot/Godot_mono.app/Contents/MacOS/Godot"
export DM_SILENT=1
