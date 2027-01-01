#!/bin/zsh
# Plays one simulated live session (owner's Claude subscription, about 10 minutes) on a scratch database and has it judged.
#   tools/judge-session.sh <1|2|3|adventure.json> <persona> <turns> "<hero>" [scenario]
#   e.g. tools/judge-session.sh 3 spanish 34 "Nuño Arce, a dwarf monk who used to ring bells"
# It stops by itself when the stand-in model takes over or DM_WEEK_CAP (0.35) of the week's allowance is used (exit code 3).
# SEED=<text> plays the same draws again; DM_TABLE=1 lets the DM keep one conversation (docs/research/dm-latency.md).
# Showcase adventure, persona and scenario ids: docs/showcase/, evals/sim/personas.json. Results: var/dev/judge/<time>/ (run.log, audit.md, l.sqlite).
cd "$(dirname "$0")/.." || exit 1
. tools/env.sh </dev/null
[ $# -ge 4 ] || { sed -n 2,5p tools/judge-session.sh; exit 1; }
T=$(date +%s); R=$PWD/var/dev/judge/$T; mkdir -p "$R"; echo "$R"
dotnet build engine/src/Dm.Cli/Dm.Cli.csproj -o "$R/cli" -v q 2>&1 | grep " error " && exit 1
D="$R/cli/Dm.Cli.dll"; ID=sim-$T
case "$1" in [1-3]) B=docs/showcase/adventure-wow-00$1.json;; *) B=$1;; esac
dotnet "$D" new --bible "$B" --seed "${SEED:-judge-$T}" --id $ID --db "$R/l.sqlite" --hero "$4" </dev/null 2>&1 | tail -1 | cut -c1-200
dotnet "$D" simulate $ID --persona "$2" ${5:+--scenario} ${5:+"$5"} --turns "$3" --db "$R/l.sqlite" --out "$R/l.md" --stats "$R/l.json" </dev/null > "$R/run.log" 2>&1
[ $? -eq 3 ] && { grep -a "STOPPED\|week used" "$R/run.log"; echo "Not judged."; exit 3; }
dotnet "$D" audit $ID --judge --db "$R/l.sqlite" --out "$R/audit.md" </dev/null > "$R/audit.log" 2>&1
sed -n '/^## Model-graded/,$p' "$R/audit.md" | cut -c1-600; tail -12 "$R/run.log"
