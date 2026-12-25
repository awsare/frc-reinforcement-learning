"""Plays every saved generation, and the scripted robots, through the same matches to compare them fairly.

    python training/report.py solo                      one robot alone, 8 matches each
    python training/report.py 3v3 --matches 3v3x4       against three scripted robots, 4 matches each

Close the Unity editor first. Copies the generations into Unity, writes generations.csv into the run's
results folder and prints the averages. Run training/graph.py afterwards to add them to the graphs.
"""
import argparse
import csv
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
UNITY = Path("C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe")
if sys.platform == "darwin":
    UNITY = Path("/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity")


def averages(path):
    """Average result per player, in the order played."""
    rows = {}
    with open(path, newline="", encoding="utf-8") as file:
        for row in csv.DictReader(file):
            rows.setdefault(row.pop("player"), []).append({k: float(v) for k, v in row.items() if k != "seed"})
    return {p: {k: sum(r[k] for r in games) / len(games) for k in games[0]} for p, games in rows.items()}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", help="the --run-id used for training")
    parser.add_argument("--matches", default="1v0x8", help="robots v scripted opponents x matches each")
    parser.add_argument("--most", type=int, default=20, help="play at most this many generations, spread evenly")
    parser.add_argument("--results", type=Path, default=ROOT / "results")
    parser.add_argument("--project", type=Path, default=ROOT / "unity")
    parser.add_argument("--unity", type=Path, default=UNITY)
    o = parser.parse_args()

    if (o.project / "Temp" / "UnityLockfile").exists():
        try:
            (o.project / "Temp" / "UnityLockfile").open("r+").close()
        except OSError:
            raise SystemExit("The project is open in Unity. Close it first.")
    models = o.project / "Assets" / "Resources" / "Generations"
    others = [p.name for p in models.glob("*.onnx") if not p.name.startswith(o.run + "_")] if models.exists() else []
    if others:
        raise SystemExit(f"{models} also holds other runs, such as {others[0]}. Move them out first.")
    subprocess.run([sys.executable, str(ROOT / "training" / "generations.py"), o.run, "--most", str(o.most),
                    "--results", str(o.results), "--to", str(models)], check=True)

    folder = (o.results / o.run).resolve()
    out, log = folder / "generations.csv", folder / "report.log"
    out.unlink(missing_ok=True)
    subprocess.run([str(o.unity), "-batchmode", "-nographics", "-projectPath", str(o.project.resolve()), "-runTests",
                    "-testPlatform", "PlayMode", "-testFilter", "FrcRl.Tests.GenerationReport", "-testResults",
                    str(folder / "report.xml"), "-logFile", str(log)], env={**os.environ, "FRC_REPORT": str(out), "FRC_REPORT_MATCHES": o.matches})
    if not out.exists():
        raise SystemExit(f"Unity did not finish the report. See {log}")
    print(f"{'':26}{'points':>8}{'cargo':>8}{'hang':>8}{'shots':>8}{'scored':>8}{'opponent':>10}")
    for player, a in averages(out).items():
        name = player if player == "scripted" else f"{int(player.rsplit('_', 1)[1]):,} steps"
        print(f"{name:26}{a['points']:8.1f}{a['cargo']:8.1f}{a['hang']:8.1f}{a['shots']:8.1f}{a['hits']:8.1f}{a['opponent']:10.1f}")
