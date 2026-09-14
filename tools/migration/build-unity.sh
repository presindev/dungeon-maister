#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
case "${1:-}" in
  mac) DM_BUILD_METHOD=BuildGame.Mac ;;
  web) DM_BUILD_METHOD=BuildGame.Web ;;
  windows) DM_BUILD_METHOD=BuildGame.Windows ;;
  linux) DM_BUILD_METHOD=BuildGame.Linux ;;
  verify) DM_BUILD_METHOD=UnityVerification.Run ;;
  *) echo "Usage: $0 mac|web|windows|linux|verify" >&2; exit 2 ;;
esac
DM_EDITOR="${DM_UNITY_EDITOR:-$PWD/var/toolchains/unity-6000.3.22f1/Unity/Unity.app/Contents/MacOS/Unity}"
if [ ! -x "$DM_EDITOR" ]; then
  echo "Unity editor unavailable. Set DM_UNITY_EDITOR to the installed executable." >&2
  exit 1
fi
mkdir -p var/toolchains
# Local vendor tools must not inherit the prototype's root ESM package scope.
# Unity's WebGL preprocessing scripts are CommonJS. Do not patch vendor code.
if [ ! -e var/toolchains/package.json ]; then
  printf '%s\n' '{"private":true,"type":"commonjs"}' > var/toolchains/package.json
fi
exec "$DM_EDITOR" -batchmode -nographics -quit -projectPath "$PWD/apps/unity" \
  -executeMethod "$DM_BUILD_METHOD" -logFile "$PWD/var/unity-$1.log"
