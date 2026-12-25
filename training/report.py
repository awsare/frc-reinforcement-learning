"""Plays every saved generation, and the scripted robots, through the same matches to compare them fairly.

    python training/report.py solo                                   one robot alone, 8 matches each
    python training/report.py 3v3 --matches 3v3x4                    against three scripted robots, 4 matches each
    python training/report.py solo --steps 5e6 1e7 --matches 1v0x40  a closer look at two generations
    python training/report.py 3v3 --matches 3v3x8 --against 3v3:2e6  against an earlier generation of a run

Close the Unity editor first. Copies the generations into Unity, writes generations.csv into the run's
results folder and prints the averages. Run training/graph.py afterwards to add them to the graphs. With
--steps or --against the results go into a file of their own, so they do not replace the ones in the graphs.
"""
import argparse
import csv
import os
import subprocess
import sys
from pathlib import Path

from generations import ROOT, copy, pick

UNITY = Path("C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe")
if sys.platform == "darwin":
    UNITY = Path("/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity")


def read(path):
    """Every match by player, in the order played."""
    rows = {}
    with open(path, newline="", encoding="utf-8") as file:
        for row in csv.DictReader(file):
            game = {k: float(v) for k, v in row.items() if k not in ("player", "seed")}
            game["won"] = 1 if game["points"] > game["opponent"] else 0.5 if game["points"] == game["opponent"] else 0
            rows.setdefault(row["player"], []).append(game)
    return rows


def averages(path):
    """Average result per player, in the order played."""
    return {p: {k: sum(r[k] for r in games) / len(games) for k in games[0]} for p, games in read(path).items()}


def show(path, contested):
    """Prints the averages. The +- is how far the average points could be off by chance (one standard error)."""
    print(f"{'':24}{'points':>8}{'+-':>6}{'cargo':>8}{'hang':>7}{'fouls':>7}{'shots':>7}{'scored':>8}" + (f"{'opponent':>10}{'won':>9}" if contested else ""))
    for player, games in read(path).items():
        n = len(games)
        a = {k: sum(g[k] for g in games) / n for k in games[0]}
        spread = (sum((g["points"] - a["points"]) ** 2 for g in games) / max(1, n - 1) / n) ** 0.5
        name = player if player == "scripted" else "{} {:,}".format(player.rsplit("_", 1)[0], int(player.rsplit("_", 1)[1]))
        line = f"{name:24}{a['points']:8.1f}{spread:6.1f}{a['cargo']:8.1f}{a['hang']:7.1f}{a['fouls']:7.1f}{a['shots']:7.1f}{a['hits'] / max(1, a['shots']):8.0%}"
        if contested:
            line += f"{a['opponent']:10.1f}{a['won'] * n:6g}/{n}"
        print(line)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", help="the --run-id used for training")
    parser.add_argument("--matches", default="1v0x8", help="robots v opponents x matches each")
    parser.add_argument("--most", type=int, default=20, help="play at most this many generations, spread evenly")
    parser.add_argument("--steps", type=float, nargs="+", help="play only the generations saved nearest to these steps")
    parser.add_argument("--against", help="opponents from a saved generation, as run:steps, instead of the scripted robots")
    parser.add_argument("--results", type=Path, default=ROOT / "results")
    parser.add_argument("--project", type=Path, default=ROOT / "unity")
    parser.add_argument("--unity", type=Path, default=UNITY)
    o = parser.parse_args()

    if (o.project / "Temp" / "UnityLockfile").exists():
        try:
            (o.project / "Temp" / "UnityLockfile").open("r+").close()
        except OSError:
            raise SystemExit("The project is open in Unity. Close it first.")
    players, opponent = pick(o.run, o.results, o.most, o.steps), {}
    if o.against:
        run, _, steps = o.against.partition(":")
        opponent = pick(run, o.results, wanted=[float(steps or 1e18)])
    copy({**players, **opponent}, o.project / "Assets" / "Resources" / "Generations")

    folder = (o.results / o.run).resolve()
    name = "generations" + (f"_{o.matches}" if o.steps or o.against else "") + (f"_against_{next(iter(opponent))}" if opponent else "")
    out, log = folder / f"{name}.csv", folder / "report.log"
    out.unlink(missing_ok=True)
    subprocess.run([str(o.unity), "-batchmode", "-nographics", "-projectPath", str(o.project.resolve()), "-runTests",
                    "-testPlatform", "PlayMode", "-testFilter", "FrcRl.Tests.GenerationReport", "-testResults",
                    str(folder / "report.xml"), "-logFile", str(log)],
                   env={**os.environ, "FRC_REPORT": str(out), "FRC_REPORT_MATCHES": o.matches,
                        "FRC_REPORT_PLAYERS": ",".join(players), "FRC_REPORT_OPPONENT": next(iter(opponent), "")})
    if not out.exists():
        raise SystemExit(f"Unity did not finish the report. See {log}")
    show(out, contested="v0" not in o.matches)
    print(f"every match is in {out}")
