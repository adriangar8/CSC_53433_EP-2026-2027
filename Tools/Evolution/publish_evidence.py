#!/usr/bin/env python3
"""Copy the newest plot of each kind from Logs/EvoSim/plots to Docs/Kingdoms/img under stable names (no timestamps).

Usage, from anywhere: python3 -I Tools/Evolution/publish_evidence.py
Newest = latest modification time. A kind with no plot is reported and skipped. A target whose bytes are already the same is left
alone, so a second run changes nothing. Nothing else is copied.
"""
import filecmp
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / "Logs/EvoSim/plots"
DST = ROOT / "Docs/Kingdoms/img"
KINDS = [("garden-km-*.png", "board-garden-km.png"),
         ("tournament-curve-*.png", "board-tournament-curve.png"),
         ("tournament-survival-*.png", "board-tournament-survival.png"),
         ("contact-survival-*.png", "board-contact-survival.png"),
         ("contact-kills-*.png", "board-contact-kills.png"),
         ("probe-groups-*.png", "board-probe-groups.png"),
         ("first-meal-*.png", "board-first-meal.png")]


def main():
    DST.mkdir(parents=True, exist_ok=True)
    for pattern, name in KINDS:
        found = sorted(SRC.glob(pattern), key=lambda p: p.stat().st_mtime)
        if not found:
            print(f"missing  {pattern}: no plot in {SRC.relative_to(ROOT)}")
            continue
        src, dst = found[-1], DST / name
        if dst.exists() and filecmp.cmp(src, dst, shallow=False):
            print(f"same     {src.name} = {dst.relative_to(ROOT)}")
        else:
            shutil.copyfile(src, dst)
            print(f"copied   {src.name} -> {dst.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
