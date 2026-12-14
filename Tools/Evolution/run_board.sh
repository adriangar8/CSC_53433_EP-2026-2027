#!/usr/bin/env bash
# run_board.sh - the board pipeline in one command, one Unity -batchmode launch per run (macOS, WSL; the Unity editor must be closed).
#   Tools/Evolution/run_board.sh [--only STAGE] [--seeds A-B] [--ticks N] [--long-ticks N] [--want M --max-seeds N]
#                                [--date YYYYMMDD] [--extend-deadline "YYYY-MM-DD HH:MM"] [--dry-run]
# Stages, in this order (--only runs one of them):
#   harvest  K05_BoardNeural r4_d100_c100 and r4_d100_c100_nomut, seeds A-B (default 1-10), --ticks (default 3000)
#   extend   every harvest run in which an army takes off (board_takeoff.py rule: pop >= 1.5 x floor to the end for >= 1000 ticks,
#            mean generation >= 5), of either arm, is rerun with the same seed at --long-ticks (default 10000)
#   trends   neural_trends.py on the extended runs (winner and loser armies); also board_takeoff.py on the harvest runs
#   garden   K06_BoardGarden.asset from the extended r4_d100_c100 runs (src- variants) and r4_d100_c100_nomut runs (nomut-src- variants,
#            World/noMutation true), only those in which an army takes off at the run's own end (board_takeoff.py rule, --takeoff);
#            $DIR/garden-sources.txt lists every candidate as included or excluded with the reason. Then the board garden scene,
#            then one launch per K06 variant (3 seeds each)
#   analyse  garden.py on the K06 runs > $DIR/garden-analysis.txt; board_probe.py --groups --plot on the same runs > $DIR/probe-groups.txt (T2c)
#   contact  (T6b, the last stage, after tournament) K08_Contact.asset: the tournament's armies and scene, but both armies start within
#            10 m or 25 m of the border on their own side (ContactStart/width), pairings a10000 v founders, a3000 v founders, a10000 v a3000
#            (_nomut sources: a10000 v founders), both assignments, seeds 1-5; K08_ContactControl.asset (founders v founders, seeds 1-30);
#            army files missing -> the tournament stage's export step; ends with tournament.py --stage contact > $DIR/contact-analysis.txt
#   tournament  (T6) for every garden source (the same
#            takeoff rule): export_army.py of the winner army at the run's end (a10000: --species winner --tick end) and, with that species,
#            at ticks 3000 (a3000) and, for r4_d100_c100, 1000 (a1000), to Logs/EvoSim/armies/<arm>-s<seed>-aN.json (an army with fewer than
#            20 soldiers is skipped and listed in $DIR/tournament-armies.txt); K07_Tournament.asset (40 soldiers per army, no births, seeds
#            1-5, 1100 ticks, both assignments of every pairing) and K07_TournamentControl.asset (founders vs founders, seeds 1-30) by
#            make_tournament_scenario.py --board; the tournament scene; one launch per variant (all its seeds); then tournament.py
#            on the manifest > $DIR/tournament-analysis.txt (plots in Logs/EvoSim/plots)
# Takeoff-aware: with --want M, after the harvest of seeds A-B more seeds (B+1, B+2 ...) are added, both arms each, until every
# arm has M harvest runs with a takeoff or --max-seeds N seeds (counted from A, default 30) have been run.
# --long-ticks L (default 10000): the extend horizon. The armies are named by their true tick: a1000, a3000, a10000, a30000, a100000, ...
#   up to a<L> (the run's end; r4_d100_c100 all of them, _nomut a3000, a10000 and a<L>), in $DIR/armies (per folder). With L = 10000 the
#   names and pairings are those of the first board rerun (T-008); with L > 10000 the tournament adds every age v founders, a<L> v a10000,
#   a<L> v a3000, a<L> v nobody (see make_tournament_scenario.py).
# --extend-deadline: an extend launch that would start after that time is skipped and listed in board.log (its seed is left out).
#   The extends of the two arms alternate seed by seed, so a deadline cuts both arms alike.
# Resumable: a run whose (stage, variant, seed, ticks) is in the manifest with failures 0 is skipped; failed launches are retried.
# Output: Logs/EvoSim/board-<date>/ (the START date, --date YYYYMMDD reuses a folder): manifest.csv, board.log, one Unity log per
# run, and the analysis texts. Run folders go to Logs/EvoSim/runs as usual. --dry-run prints the commands and runs nothing.
set -uo pipefail
. "$(dirname "$0")/unity_env.sh"
case " $* " in *" --dry-run "*) ;; *) [ -n "${BOARD_CAFFEINATED:-}" ] || exec env BOARD_CAFFEINATED=1 ${KEEPAWAKE[@]+"${KEEPAWAKE[@]}"} "$0" "$@" ;; esac

ONLY=""; SEEDS=1-10; TICKS=3000; LONG=10000; WANT=0; MAXSEEDS=30; BOARD_DATE=""; DRY=0; DEADLINE=""
while [ $# -gt 0 ]; do
    case $1 in
        --only) ONLY=$2; shift 2 ;;
        --seeds) SEEDS=$2; shift 2 ;;
        --ticks) TICKS=$2; shift 2 ;;
        --long-ticks) LONG=$2; shift 2 ;;
        --want) WANT=$2; shift 2 ;;
        --max-seeds) MAXSEEDS=$2; shift 2 ;;
        --date) BOARD_DATE=$2; shift 2 ;;
        --extend-deadline) DEADLINE=$2; shift 2 ;;
        --dry-run) DRY=1; shift ;;
        *) echo "unknown argument $1" >&2; exit 2 ;;
    esac
done
case $ONLY in ""|harvest|extend|trends|garden|analyse|tournament|contact) ;; *) echo "unknown stage $ONLY" >&2; exit 2 ;; esac
case $LONG in ""|*[!0-9]*) echo "--long-ticks wants a positive whole number of at most 9 digits, got \"$LONG\"" >&2; exit 2 ;; esac
LONG=${LONG#"${LONG%%[!0]*}"}   # strip leading zeros as text (010000 -> 10000: the army names a<LONG> take the plain number); no arithmetic, so no overflow
case ${#LONG} in [1-9]) ;; *) echo "--long-ticks wants a positive whole number of at most 9 digits" >&2; exit 2 ;; esac
case $DEADLINE in ""|[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]\ [0-9][0-9]:[0-9][0-9]) ;; *) echo "--extend-deadline wants \"YYYY-MM-DD HH:MM\", got \"$DEADLINE\"" >&2; exit 2 ;; esac
case $SEEDS in [0-9]*-[0-9]*) ;; *) echo "--seeds wants A-B" >&2; exit 2 ;; esac
SEED_A=${SEEDS%-*}; SEED_B=${SEEDS#*-}

cd "$(dirname "$0")/../.."
DIR=Logs/EvoSim/board-${BOARD_DATE:-$(date +%Y%m%d)}
MANIFEST=$DIR/manifest.csv
PIPE="python3 -I Tools/Evolution/board_pipeline.py"
ARMS="r4_d100_c100 r4_d100_c100_nomut"; FULL=r4_d100_c100; NOMUT=r4_d100_c100_nomut
BOARD_SCENE=Assets/Student/Scenes/KingdomsBoardGarden.unity
TOURNAMENT_SCENE=Assets/Student/Scenes/KingdomsTournament.unity
ARMIES=$DIR/armies; MIN_SOLDIERS=20; EXPORT="python3 -I Tools/Evolution/export_army.py"
[ $DRY -eq 1 ] || mkdir -p "$DIR"
say() { if [ $DRY -eq 1 ]; then echo "$*"; else echo "$(date +%H:%M:%S) $*" | tee -a "$DIR/board.log"; fi; }
want_stage() { [ -z "$ONLY" ] || [ "$ONLY" = "$1" ]; }

# launch STAGE VARIANT SEED TICKS ASSET: one Unity launch for one run (skipped when the manifest has it)
launch() {
    local stage=$1 variant=$2 seed=$3 ticks=$4 asset=$5
    local log=$DIR/$stage-$variant-s$seed-$ticks.log
    local cmd=(-batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset "$asset"
               -variant "$variant" -seed "$seed" -ticks "$ticks" -logFile "$log")
    if [ $DRY -eq 1 ]; then echo "$UNITY ${cmd[*]}"; return 0; fi
    if $PIPE done "$MANIFEST" --stage "$stage" --variant "$variant" --seed "$seed" --ticks "$ticks"; then
        say "skip $stage $variant s$seed $ticks ticks (in the manifest)"; return 0
    fi
    say "run $stage $variant s$seed, $ticks ticks"
    local t0=$SECONDS; unity "${cmd[@]}" < /dev/null; local code=$?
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
        deadline_s=""
        if [ -n "$DEADLINE" ]; then   # GNU date (WSL, Linux), else BSD date (macOS)
            deadline_s=$(date -d "$DEADLINE" +%s 2> /dev/null || date -j -f "%Y-%m-%d %H:%M" "$DEADLINE" +%s 2> /dev/null) \
                || { say "--extend-deadline wants \"YYYY-MM-DD HH:MM\", got \"$DEADLINE\""; exit 2; }
        fi
        # both arms' takeoff seeds in seed order, so a deadline cuts both arms alike
        for v in $ARMS; do $PIPE takeoffs "$MANIFEST" --variant "$v" --ticks "$TICKS" | while read -r seed _; do echo "$seed $v"; done; done | sort -n -s -k1,1 > "$DIR/extend-queue.txt"
        # the deadline is judged once per seed, when its first arm is reached: both arms of a seed are launched, or both left out,
        # even when the deadline passes during the first arm's launch
        prev_seed=""; late=0
        while read -r seed v; do
            if [ "$seed" != "$prev_seed" ]; then
                prev_seed=$seed; late=0
                [ -n "$deadline_s" ] && [ "$(date +%s)" -gt "$deadline_s" ] && late=1
            fi
            if [ $late -eq 1 ] && ! $PIPE done "$MANIFEST" --stage extend --variant "$v" --seed "$seed" --ticks "$LONG"; then
                say "DEADLINE $DEADLINE passed: extend $v s$seed not started (left out)"; continue
            fi
            launch extend "$v" "$seed" "$LONG" K05_BoardNeural
        done < "$DIR/extend-queue.txt"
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
                unity -batchmode -nographics -projectPath . -executeMethod KingdomsGardenScene.RunCommandLine -out "$BOARD_SCENE" -logFile "$DIR/garden-scene.log" < /dev/null
                if ! grep -q "KingdomsGardenScene validate: valid" "$DIR/garden-scene.log"; then
                    say "FAILED: the board garden scene did not build or validate, see $DIR/garden-scene.log"; exit 1
                fi
                for v in $pending; do
                    log=$DIR/garden-$v.log
                    say "run garden $v (seeds $gseeds)"
                    t0=$SECONDS
                    unity -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K06_BoardGarden -variant "$v" -logFile "$log" < /dev/null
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
    if [ $DRY -eq 1 ]; then
        say "python3 -I Tools/Evolution/garden.py \$(K06 run folders) > $DIR/garden-analysis.txt"
        say "python3 -I Tools/Evolution/board_probe.py --groups --plot \$(K06 run folders) > $DIR/probe-groups.txt"
    else
        g=$($PIPE folders "$MANIFEST" --stage garden)
        if [ -z "$g" ]; then say "no K06 run in the manifest: no analysis"; else
            python3 -I Tools/Evolution/garden.py $g > "$DIR/garden-analysis.txt" 2>&1; say "  garden.py: exit $?, $DIR/garden-analysis.txt"
            python3 -I Tools/Evolution/board_probe.py --groups --plot $g > "$DIR/probe-groups.txt" 2>&1; say "  board_probe.py --groups: exit $?, $DIR/probe-groups.txt"
        fi
    fi
fi
# ---------------------------------------------------------------- tournament and contact (T6, T6b)
# age_list full|nomut: the army ages (ticks) exported below the run's end, then a$LONG is the end itself. full: 1000 3000 10000 30000 100000
# 300000 1000000, nomut: 3000 10000, each only if < LONG. (LONG = 10000: full 1000 3000, nomut 3000, as in the first board rerun.)
age_list() {
    local c t out=""; case $1 in full) c="1000 3000 10000 30000 100000 300000 1000000" ;; *) c="3000 10000" ;; esac
    for t in $c; do [ "$t" -lt "$LONG" ] && out="$out $t"; done
    echo $out
}

# export_armies SOURCE...: the winner army of every source at the run's end (a$LONG) and, with that species, at the other ages of
# age_list. Idempotent: the files are rewritten (the same bytes).
export_armies() {
    mkdir -p "$ARMIES"; : > "$DIR/tournament-armies.txt"
    local f b n tag sp ages t
    for f in "$@"; do
        b=$(basename "$f"); n=${b#*-}; tag=${n%-*-*}
        rm -f "$ARMIES/$tag"-a*.json
        $EXPORT "$f" --species winner --tick end --min-soldiers $MIN_SOLDIERS --out "$ARMIES/$tag-a$LONG.json" >> "$DIR/tournament-armies.txt" 2>&1 \
            || { echo "$tag: no a$LONG army, source skipped" >> "$DIR/tournament-armies.txt"; continue; }
        sp=$(python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1]))["species"])' "$ARMIES/$tag-a$LONG.json")
        case $tag in *_nomut-*) ages=$(age_list nomut) ;; *) ages=$(age_list full) ;; esac
        for t in $ages; do
            $EXPORT "$f" --species "$sp" --tick "$t" --min-soldiers $MIN_SOLDIERS --out "$ARMIES/$tag-a$t.json" >> "$DIR/tournament-armies.txt" 2>&1 \
                || echo "$tag: no a$t army" >> "$DIR/tournament-armies.txt"
        done
    done
    say "armies: $(ls "$ARMIES" | grep -c -- '-a[0-9]*\.json') files, $(grep -c ': no a' "$DIR/tournament-armies.txt") skipped, see $DIR/tournament-armies.txt"
}

# run_variants LIST STAGE: one launch per line "asset variant seeds ticks" of LIST that is not in the manifest (all its seeds), after
# one build of the tournament scene (K07 and K08 use the same scene)
run_variants() {
    local list=$1 stage=$2 pending=0 asset v seeds ticks log t0 code
    while read -r asset v seeds ticks; do
        $PIPE done "$MANIFEST" --stage "$stage" --variant "$v" --seed $seeds --ticks "$ticks" || pending=$((pending + 1))
    done < "$list"
    if [ $pending -eq 0 ]; then say "all $stage variants are in the manifest"; return 0; fi
    say "tournament scene ($pending $stage variants to run)"
    unity -batchmode -nographics -projectPath . -executeMethod KingdomsTournamentScene.RunCommandLine -out "$TOURNAMENT_SCENE" -logFile "$DIR/tournament-scene.log" < /dev/null
    if ! grep -q "KingdomsTournamentScene validate: valid" "$DIR/tournament-scene.log"; then
        say "FAILED: the tournament scene did not build or validate, see $DIR/tournament-scene.log"; exit 1
    fi
    while read -r asset v seeds ticks; do
        $PIPE done "$MANIFEST" --stage "$stage" --variant "$v" --seed $seeds --ticks "$ticks" && continue
        log=$DIR/$stage-$v.log
        say "run $stage $v (seeds $seeds, $ticks ticks)"
        t0=$SECONDS
        unity -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset "$asset" -variant "$v" -logFile "$log" < /dev/null
        code=$?
        $PIPE record "$MANIFEST" --stage "$stage" --log "$log" --launch-s $((SECONDS - t0)) --exit $code --variant "$v" --seed "$seeds" --ticks "$ticks" >> "$DIR/board.log"
    done < "$list"
}

sources() { for v in $FULL $NOMUT; do $PIPE folders "$MANIFEST" --stage extend --variant "$v" --ticks "$LONG" --takeoff --report /dev/null; done; }

if want_stage tournament; then
    say "== tournament: armies of the garden sources, K07 variants, runs, tournament.py"
    if [ $DRY -eq 1 ]; then
        say "$PIPE folders $MANIFEST --stage extend --variant $FULL --ticks $LONG --takeoff --report /dev/null   (and $NOMUT): the sources"
        say "[per source <arm>-s<seed> in $ARMIES/<arm>-s<seed>-aN.json:]"
        say "$EXPORT <source> --species winner --tick end --min-soldiers $MIN_SOLDIERS --out $ARMIES/<tag>-a$LONG.json   (its species = winner)"
        say "$EXPORT <source> --species <winner> --tick <t> --min-soldiers $MIN_SOLDIERS --out $ARMIES/<tag>-a<t>.json   (t in: $FULL: $(age_list full), $NOMUT: $(age_list nomut))"
        say "python3 -I Tools/Evolution/make_tournament_scenario.py --board --long-ticks $LONG --armies $ARMIES --list $DIR/tournament-variants.txt \$(the sources)"
        say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsTournamentScene.RunCommandLine -out $TOURNAMENT_SCENE -logFile $DIR/tournament-scene.log"
        say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K07_Tournament -variant <variant> -logFile $DIR/tournament-<variant>.log   (once per line of tournament-variants.txt, all its seeds; also K07_TournamentControl, seeds 1-30)"
        say "python3 -I Tools/Evolution/tournament.py $MANIFEST > $DIR/tournament-analysis.txt"
    else
        src=$(sources)
        if [ -z "$src" ]; then say "no extended run with a takeoff in the manifest: no tournament"; else
            export_armies $src
            python3 -I Tools/Evolution/make_tournament_scenario.py --board --long-ticks "$LONG" --armies "$ARMIES" --list "$DIR/tournament-variants.txt" $src | tee -a "$DIR/board.log"
            run_variants "$DIR/tournament-variants.txt" tournament
            python3 -I Tools/Evolution/tournament.py "$MANIFEST" > "$DIR/tournament-analysis.txt" 2>&1; say "  tournament.py: exit $?, $DIR/tournament-analysis.txt"
        fi
    fi
fi

if want_stage contact; then
    say "== contact: the T6 armies with both armies starting within 10 and 25 m of the border (K08, ContactStart/width)"
    if [ $DRY -eq 1 ]; then
        say "[the sources as in the tournament stage; if an army file of $ARMIES is missing: the same export_army.py commands as there]"
        say "python3 -I Tools/Evolution/make_tournament_scenario.py --contact --long-ticks $LONG --armies $ARMIES --list $DIR/contact-variants.txt \$(the sources)"
        say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsTournamentScene.RunCommandLine -out $TOURNAMENT_SCENE -logFile $DIR/tournament-scene.log"
        say "$UNITY -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K08_Contact -variant <variant> -logFile $DIR/contact-<variant>.log   (once per line of contact-variants.txt, all its seeds; also K08_ContactControl, seeds 1-30)"
        say "python3 -I Tools/Evolution/tournament.py $MANIFEST --stage contact > $DIR/contact-analysis.txt"
        say "python3 -I Tools/Evolution/first_meal.py $MANIFEST --out $DIR/first-meal.txt --plot   (T8, offline, from the death rows)"
    else
        src=$(sources)
        if [ -z "$src" ]; then say "no extended run with a takeoff in the manifest: no contact tournament"; else
            missing=0
            for f in $src; do
                b=$(basename "$f"); n=${b#*-}; tag=${n%-*-*}
                [ -f "$ARMIES/$tag-a$LONG.json" ] && [ -f "$ARMIES/$tag-a3000.json" ] || missing=1
            done
            if [ $missing -eq 1 ]; then say "army files missing: exporting them as the tournament stage does"; export_armies $src; fi
            python3 -I Tools/Evolution/make_tournament_scenario.py --contact --long-ticks "$LONG" --armies "$ARMIES" --list "$DIR/contact-variants.txt" $src | tee -a "$DIR/board.log"
            run_variants "$DIR/contact-variants.txt" contact
            python3 -I Tools/Evolution/tournament.py "$MANIFEST" --stage contact > "$DIR/contact-analysis.txt" 2>&1; say "  contact analysis: exit $?, $DIR/contact-analysis.txt"
            python3 -I Tools/Evolution/first_meal.py "$MANIFEST" --out "$DIR/first-meal.txt" --plot > /dev/null 2>&1; say "  first_meal.py: exit $?, $DIR/first-meal.txt"
        fi
    fi
fi
say "board end"
