#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
if [ -x "$PWD/var/toolchains/dotnet/dotnet" ]; then
  DM_DOTNET="$PWD/var/toolchains/dotnet/dotnet"
else
  DM_DOTNET="$(command -v dotnet)"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_CLI_HOME="$PWD/var/toolchains/dotnet-home"
export MSBUILDDISABLENODEREUSE=1
"$DM_DOTNET" restore tests/migration/CSharp/MigrationChecks.csproj --disable-parallel -p:BuildInParallel=false -m:1
"$DM_DOTNET" run --no-restore --project tests/migration/CSharp/MigrationChecks.csproj -p:BuildInParallel=false -p:UseSharedCompilation=false -m:1
