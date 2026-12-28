# Source this file: `. tools/env.sh` — puts the user-local toolchain on PATH.
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export GODOT="$HOME/.local/godot/Godot_mono.app/Contents/MacOS/Godot"
