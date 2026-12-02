#!/usr/bin/env bash
# run_board.sh - the board pipeline in one command, one Unity -batchmode launch per run (macOS; the Unity editor must be closed).
#   Tools/Evolution/run_board.sh [--only STAGE] [--seeds A-B] [--ticks N] [--long-ticks N] [--want M --max-seeds N]
#                                [--date YYYYMMDD] [--dry-run]
# Stages, in this order (--only runs one of them):
#   harvest  K05_BoardNeural r4_d100_c100 and r4_d100_c100_nomut, seeds A-B (default 1-10), --ticks (default 3000)
#   extend   every harvest run in which an army takes off (board_takeoff.py rule: pop >= 1.5 x floor to the end for >= 1000 ticks,
#            mean generation >= 5), of either arm, is rerun with the same seed at --long-ticks (default 10000)
#   trends   neural_trends.py on the extended runs (winner and loser armies); also board_takeoff.py on the harvest runs
#   garden   K06_BoardGarden.asset from the extended r4_d100_c100 runs (src- variants) and r4_d100_c100_nomut runs (nomut-src- variants,
#            World/noMutation true), only those in which an army takes off at the run's own end (board_takeoff.py rule, --takeoff);
#            $DIR/garden-sources.txt lists every candidate as included or excluded with the reason. Then the board garden scene,
#            then one launch per K06 variant (3 seeds each)
#   analyse  garden.py on the K06 runs
# Takeoff-aware: with --want M, after the harvest of seeds A-B more seeds (B+1, B+2 ...) are added, both arms each, until every
# arm has M harvest runs with a takeoff or --max-seeds N seeds (counted from A, default 30) have been run.
# Resumable: a run whose (stage, variant, seed, ticks) is in the manifest with failures 0 is skipped; failed launches are retried.
# Output: Logs/EvoSim/board-<date>/ (the START date, --date YYYYMMDD reuses a folder): manifest.csv, board.log, one Unity log per
# run, and the analysis texts. Run folders go to Logs/EvoSim/runs as usual. --dry-run prints the commands and runs nothing.
set -uo pipefail
case " $* " in *" --dry-run "*) ;; *) [ -n "${BOARD_CAFFEINATED:-}" ] || exec env BOARD_CAFFEINATED=1 caffeinate -dims "$0" "$@" ;; esac

ONLY=""; SEEDS=1-10; TICKS=3000; LONG=10000; WANT=0; MAXSEEDS=30; BOARD_DATE=""; DRY=0
while [ $# -gt 0 ]; do
    case $1 in
        --only) ONLY=$2; shift 2 ;;
        --seeds) SEEDS=$2; shift 2 ;;
        --ticks) TICKS=$2; shift 2 ;;
        --long-ticks) LONG=$2; shift 2 ;;
        --want) WANT=$2; shift 2 ;;
        --max-seeds) MAXSEEDS=$2; shift 2 ;;
        --date) BOARD_DATE=$2; shift 2 ;;
        --dry-run) DRY=1; shift ;;
        *) echo "unknown argument $1" >&2; exit 2 ;;
    esac
done
case $ONLY in ""|harvest|extend|trends|garden|analyse) ;; *) echo "unknown stage $ONLY" >&2; exit 2 ;; esac
case $SEEDS in [0-9]*-[0-9]*) ;; *) echo "--seeds wants A-B" >&2; exit 2 ;; esac
SEED_A=${SEEDS%-*}; SEED_B=${SEEDS#*-}

cd "$(dirname "$0")/../.."
UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.3.9f1/Unity.app/Contents/MacOS/Unity}
DIR=Logs/EvoSim/board-${BOARD_DATE:-$(date +%Y%m%d)}
MANIFEST=$DIR/manifest.csv
PIPE="python3 -I Tools/Evolution/board_pipeline.py"
ARMS="r4_d100_c100 r4_d100_c100_nomut"; FULL=r4_d100_c100; NOMUT=r4_d100_c100_nomut
BOARD_SCENE=Assets/Student/Scenes/KingdomsBoardGarden.unity
[ $DRY -eq 1 ] || mkdir -p "$DIR"
say() { if [ $DRY -eq 1 ]; then echo "$*"; else echo "$(date +%H:%M:%S) $*" | tee -a "$DIR/board.log"; fi; }
want_stage() { [ -z "$ONLY" ] || [ "$ONLY" = "$1" ]; }

# launch STAGE VARIANT SEED TICKS ASSET: one Unity launch for one run (skipped when the manifest has it)
launch() {
    local stage=$1 variant=$2 seed=$3 ticks=$4 asset=$5
    local log=$DIR/$stage-$variant-s$seed-$ticks.log
    local cmd=("$UNITY" -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset "$asset"
               -variant "$variant" -seed "$seed" -ticks "$ticks" -logFile "$log")
    if [ $DRY -eq 1 ]; then echo "${cmd[*]}"; return 0; fi
    if $PIPE done "$MANIFEST" --stage "$stage" --variant "$variant" --seed "$seed" --ticks "$ticks"; then
        say "skip $stage $variant s$seed $ticks ticks (in the manifest)"; return 0
    fi
    say "run $stage $variant s$seed, $ticks ticks"
    local t0=$SECONDS; "${cmd[@]}" < /dev/null; local code=$?
    $PIPE record "$MANIFEST" --stage "$stage" --log "$log" --launch-s $((SECONDS - t0)) --exit $code \
        --variant "$variant" --seed "$seed" --ticks "$ticks" | tee -a "$DIR/board.log"
}

# ---------------------------------------------------------------- harvest
takeoff_count() { $PIPE takeoffs "$MANIFEST" --variant "$1" --ticks "$TICKS" --count 2> /dev/null || echo 0; }

if want_stage harvest; then
    say "== harvest: $ARMS, seeds $SEED_A-$SEED_B, $TICKS ticks"
    seed=$SEED_A
    while :; do
        for v in $ARMS; do launch harvest "$v" "$seed" "$TICKS" K05_BoardNeural; done
        if [ $seed -ge $SEED_B ] && [ "$WANT" -gt 0 ]; then
            if [ $DRY -eq 1 ]; then
                say "[after seed $SEED_B: add seeds while an arm has < $WANT takeoff runs, up to $MAXSEEDS seeds from $SEED_A]"; break
            fi
            enough=1
            for v in $ARMS; do
                n=$(takeoff_count "$v"); say "takeoff runs of $v: $n of $WANT (seeds $SEED_A-$seed)"
                [ "$n" -ge "$WANT" ] || enough=0
            done
            [ $enough -eq 0 ] && [ $((seed - SEED_A + 1)) -lt "$MAXSEEDS" ] || break
        elif [ $seed -ge $SEED_B ]; then break; fi
        seed=$((seed + 1))
    done
fi

# ---------------------------------------------------------------- extend
if want_stage extend; then
    say "== extend: harvest runs with a takeoff, rerun at $LONG ticks"
    if [ $DRY -eq 1 ]; then
        for v in $ARMS; do say "[for each seed of $v with a takeoff in the $TICKS-tick harvest runs:]"; launch extend "$v" "<seed>" "$LONG" K05_BoardNeural; done
    else
        for v in $ARMS; do
            $PIPE takeoffs "$MANIFEST" --variant "$v" --ticks "$TICKS" | while read -r seed _; do
                launch extend "$v" "$seed" "$LONG" K05_BoardNeural
            done
        done
    fi
fi

# ---------------------------------------------------------------- trends
if want_stage trends; then
    say "== trends: neural_trends.py on the extended runs"
    cmd_t="python3 -I Tools/Evolution/neural_trends.py"
    if [ $DRY -eq 1 ]; then
        say "$cmd_t \$(extended run folders) --role winner > $DIR/trends-winner.txt   (and --role loser)"
        say "python3 -I Tools/Evolution/board_takeoff.py \$(harvest run folders) > $DIR/takeoff.txt"
    else
        ext=$($PIPE folders "$MANIFEST" --stage extend --ticks "$LONG")
        harv=$($PIPE folders "$MANIFEST" --stage harvest --ticks "$TICKS")
        if [ -n "$ext" ]; then
            for role in winner loser; do $cmd_t $ext --role "$role" > "$DIR/trends-$role.txt" 2>&1; say "  trends $role: exit $?, $DIR/trends-$role.txt"; done
        else say "no extended run in the manifest: no trends"; fi
        if [ -n "$harv" ]; then python3 -I Tools/Evolution/board_takeoff.py $harv > "$DIR/takeoff.txt" 2>&1; say "  takeoff report: exit $?, $DIR/takeoff.txt"; fi
    fi
fi

# ---------------------------------------------------------------- garden
if want_stage garden; then
    say "== garden: K06_BoardGarden from the extended $FULL and $NOMUT runs with a takeoff"
    if [ $DRY -eq 1 ]; then
        say "$PIPE folders $MANIFEST --stage extend --variant $FULL --ticks $LONG --takeoff --report $DIR/garden-sources.txt   (and $NOMUT)"
        say "python3 -I Tools/Evolution/make_garden_scenario.py --board \$(those run folders)"
        say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsGardenScene.RunCommandLine -out $BOARD_SCENE -logFile $DIR/garden-scene.log"
        for s in "<variant>"; do
            say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K06_BoardGarden -variant $s -logFile $DIR/garden-$s.log   (once per K06 variant, 3 seeds each)"
        done
    else
        : > "$DIR/garden-sources.txt"
        src=$(for v in $FULL $NOMUT; do $PIPE folders "$MANIFEST" --stage extend --variant "$v" --ticks "$LONG" --takeoff --report "$DIR/garden-sources.txt"; done)
        say "garden sources: $(grep -c '^included' "$DIR/garden-sources.txt") included, $(grep -c '^excluded' "$DIR/garden-sources.txt") excluded, see $DIR/garden-sources.txt"
        if [ -z "$src" ]; then say "no extended run with a takeoff in the manifest: no garden"; else
            python3 -I Tools/Evolution/make_garden_scenario.py --board $src | tee -a "$DIR/board.log"
            variants=$(grep -E "^  - name: " Assets/Student/Scenarios/K06_BoardGarden.asset | sed 's/^  - name: //')
            gseeds=$(python3 -I - <<'PY'
import re, struct
t = open("Assets/Student/Scenarios/K06_BoardGarden.asset").read()
h = re.search(r"^  seeds: ([0-9a-f]*)", t, re.M).group(1)
print(*struct.unpack("<%di" % (len(h) // 8), bytes.fromhex(h)))
PY
)
            pending=""
            for v in $variants; do $PIPE done "$MANIFEST" --stage garden --variant "$v" --seed $gseeds || pending="$pending $v"; done
            if [ -z "$pending" ]; then say "all K06 variants are in the manifest"; else
                say "board garden scene"
                "$UNITY" -batchmode -nographics -projectPath . -executeMethod KingdomsGardenScene.RunCommandLine -out "$BOARD_SCENE" -logFile "$DIR/garden-scene.log" < /dev/null
                if ! grep -q "KingdomsGardenScene validate: valid" "$DIR/garden-scene.log"; then
                    say "FAILED: the board garden scene did not build or validate, see $DIR/garden-scene.log"; exit 1
                fi
                for v in $pending; do
                    log=$DIR/garden-$v.log
                    say "run garden $v (seeds $gseeds)"
                    t0=$SECONDS
                    "$UNITY" -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K06_BoardGarden -variant "$v" -logFile "$log" < /dev/null
                    code=$?
                    $PIPE record "$MANIFEST" --stage garden --log "$log" --launch-s $((SECONDS - t0)) --exit $code --variant "$v" --seed "$gseeds" --ticks 3000 | tee -a "$DIR/board.log"
                done
            fi
        fi
    fi
fi

# ---------------------------------------------------------------- analyse
if want_stage analyse; then
    say "== analyse: garden.py on the K06 runs"
    if [ $DRY -eq 1 ]; then say "python3 -I Tools/Evolution/garden.py \$(K06 run folders) > $DIR/garden-analysis.txt"; else
        g=$($PIPE folders "$MANIFEST" --stage garden)
        if [ -z "$g" ]; then say "no K06 run in the manifest: no analysis"; else
            python3 -I Tools/Evolution/garden.py $g > "$DIR/garden-analysis.txt" 2>&1; say "  garden.py: exit $?, $DIR/garden-analysis.txt"
        fi
    fi
fi
say "board end"
