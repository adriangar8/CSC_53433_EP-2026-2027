"""Exports one army of a run as a JSON file of networks (task T5, the tournament's building block).

Usage: python3 Tools/Evolution/export_army.py RUN_FOLDER --species red|blue|winner --tick N|end --out FILE
Defaults: --species winner, --tick end. Standard library only. Put the output in Logs/EvoSim/armies/ (not committed).

The file: {"source", "species", "tick", "mean_gen", "soldiers": [{"id", "gen", "values": [floats]}]}, soldiers in id order.
It holds the soldiers of the army that are alive at the tick and have generation >= 1 (born in the run: no founder, no
immigrant), rebuilt from events.jsonl (founder, immigrant, birth and death rows) and the weights of vectors.jsonl (the
soldier's allele id is genome[0] of its row).

Alive at tick N: its founder / immigrant / birth row has t <= N and it has no death row with t <= N. A death row's t is the tick
in which it died, and stats.csv's row N is written after that tick, so a soldier that dies in tick N is not alive at N.
"end": alive at the end of the run, i.e. no death row at all (the same soldiers as final_population.json); "tick" in the file is
then the run's tick count (summary.json).
--species winner: the army with the higher mean generation over ALL its soldiers alive at the tick (founders and immigrants
count as 0, as in stats.csv and in GardenNeuralGenomeGene); red on a tie. "mean_gen" in the file is the mean generation of the
soldiers written (generation >= 1).
--min-soldiers N: with fewer than N such soldiers nothing is written, the exit code is 3 (1 when there is none at all).
"""

import argparse
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ARMIES = ("red", "blue")


def alive_soldiers(run, tick):
    """{species: [(id, gen, allele id)]} of the soldiers alive at the tick (None: at the end of the run)."""
    born, died = {}, {}
    for line in open(run / "events.jsonl", encoding="utf-8"):
        e = json.loads(line)
        kind = e["kind"]
        if kind in ("founder", "immigrant", "birth"):
            if tick is None or e["t"] <= tick:
                born[e["id"]] = (e["species"], e.get("gen", 0), e["genome"][0])
        elif kind == "death":
            if tick is None or e["t"] <= tick:
                died[e["id"]] = True
    out = {sp: [] for sp in ARMIES}
    for sid in sorted(born):
        if sid not in died:
            sp, gen, allele = born[sid]
            out.setdefault(sp, []).append((sid, gen, allele))
    return out


def read_vectors(run, wanted):
    """{allele id: values} for the wanted ids; only those lines are parsed."""
    found = {}
    key = '"id": "'
    for line in open(run / "vectors.jsonl", encoding="utf-8"):
        a = line.find(key) + len(key)
        b = line.find('"', a) if a >= len(key) else -1
        if b > a and line[a:b] in wanted:
            found[line[a:b]] = json.loads(line)["values"]
    return found


def mean(values):
    return sum(values) / len(values) if values else 0.0


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("run", help="run folder (events.jsonl, vectors.jsonl, summary.json)")
    ap.add_argument("--species", default="winner", choices=("red", "blue", "winner"))
    ap.add_argument("--tick", default="end", help="a tick number, or end (default)")
    ap.add_argument("--min-soldiers", type=int, default=1, help="write nothing and exit 3 when the army has fewer soldiers (default 1)")
    ap.add_argument("--out", required=True, help="output JSON file, e.g. Logs/EvoSim/armies/late.json")
    args = ap.parse_args()

    run = Path(args.run).resolve()
    tick = None if args.tick == "end" else int(args.tick)
    alive = alive_soldiers(run, tick)
    species = args.species
    if species == "winner":
        means = {sp: mean([g for _, g, _ in alive[sp]]) for sp in ARMIES}
        species = "blue" if means["blue"] > means["red"] else "red"
    soldiers = [s for s in alive[species] if s[1] >= 1]
    if len(soldiers) < max(1, args.min_soldiers):
        print(f"{run}: skipped, {len(soldiers)} {species} soldiers born in the run alive at tick {args.tick} (need {max(1, args.min_soldiers)})")
        sys.exit(3 if soldiers else 1)
    vectors = read_vectors(run, {a for _, _, a in soldiers})
    missing = [a for _, _, a in soldiers if a not in vectors]
    if missing:
        sys.exit(f"{run}: no weights in vectors.jsonl for {len(missing)} allele ids, e.g. {missing[0]}")
    end_tick = tick if tick is not None else json.load(open(run / "summary.json"))["ticks"]
    try:
        source = str(run.relative_to(ROOT))
    except ValueError:
        source = str(run)
    doc = {"source": source, "species": species, "tick": end_tick, "mean_gen": round(mean([g for _, g, _ in soldiers]), 3),
           "soldiers": [{"id": i, "gen": g, "values": vectors[a]} for i, g, a in soldiers]}
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(doc, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{out}: {len(soldiers)} {species} soldiers at tick {args.tick} of {source}, mean gen {doc['mean_gen']}, "
          f"{len(doc['soldiers'][0]['values'])} weights each")


if __name__ == "__main__":
    main()
