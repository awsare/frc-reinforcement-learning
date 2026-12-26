"""Plays every saved generation, and the scripted robots, through the same matches to compare them fairly.

    python training/report.py solo                                   one robot alone, 8 matches each
    python training/report.py 3v3 --matches 3v3x4                    against three scripted robots, 4 matches each
    python training/report.py solo --steps 5e6 1e7 --matches 1v0x40  a closer look at two generations
    python training/report.py 3v3 --matches 3v3x8 --against 3v3:2e6  against an earlier generation of a run

Close the Unity editor first. Copies the generations into Unity, writes generations.csv into the run's
results folder and prints the averages. Run training/graph.py afterwards to add them to the graphs. With
--steps, --against or --best the results go into a file of their own, so they do not replace the ones in the graphs.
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
    """Prints the averages. The +- is how far the average points could be off by chance (one standard error).
    Fouls and hangar are points given away: hangar contact gives the opponents a 15 point hang. Scored is the share of
    shots with the robot's own cargo that scored, and cleared the opponents' balls it threw away. Older files do not
    tell those apart: there scored is out of all shots."""
    print(f"{'':24}{'points':>8}{'+-':>6}{'cargo':>8}{'hang':>7}{'fouls':>7}{'hangar':>8}{'shots':>7}{'scored':>8}{'cleared':>9}" + (f"{'opponent':>10}{'won':>9}" if contested else ""))
    for player, games in read(path).items():
        n = len(games)
        a = {k: sum(g[k] for g in games) / n for k in games[0]}
        spread = (sum((g["points"] - a["points"]) ** 2 for g in games) / max(1, n - 1) / n) ** 0.5
        name = player if player == "scripted" else "{} {:,}".format(player.rsplit("_", 1)[0], int(player.rsplit("_", 1)[1]))
        shots, hits = (a["own_shots"], a["own_hits"]) if "own_shots" in a else (a["shots"], a["hits"])
        cleared = f"{a['shots'] - shots:9.1f}" if "own_shots" in a else f"{'-':>9}"
        line = f"{name:24}{a['points']:8.1f}{spread:6.1f}{a['cargo']:8.1f}{a['hang']:7.1f}{a['fouls']:7.1f}{a.get('hangar', 0):8.1f}{shots:7.1f}{hits / max(1, shots):8.0%}{cleared}"
        if contested:
            line += f"{a['opponent']:10.1f}{a['won'] * n:6g}/{n}"
        print(line)


HOW = "low mid high traversal awarded contact away holding taken gifted pins pads chasing pushing passing lurking".split()


def show_how(path):
    """Prints how the blue robots played: averages per match, for the whole alliance."""
    print("\nHow they played, per match: robots on each rung and hangs awarded for fouls against them; robot-seconds"
          "\ntouching opponents, in the opponents' half, and holding opponents' cargo; opponents' cargo picked up, and"
          "\nscored for them; foul points given away for pinning and launch pad contact. Contacts in the opponents' hangar while driving"
          "\nat a loose ball, at an opponent, or neither; and robot-seconds spent in that hangar in the endgame")
    print(f"{'':24}" + "".join(f"{h:>10}" for h in HOW))
    for player, a in averages(path).items():
        name = player if player == "scripted" else "{} {:,}".format(player.rsplit("_", 1)[0], int(player.rsplit("_", 1)[1]))
        print(f"{name:24}" + "".join(f"{a[h]:10.2f}" for h in HOW))


ENDINGS = "elsewhere idle gaveup unfinished low mid high traversal awarded".split()


def show_hanging(path):
    """Prints how the last 30 seconds went, as a share of all the player's robots."""
    print("\nHow the endgame went for each robot: never in its own hangar, there but never lined up, lined up but gave up,"
          "\nran out of time on the way to the first rung, or the rung reached (or awarded). Then the average seconds left"
          "\nwhen robots first lined up, and first left the floor")
    print(f"{'':24}" + "".join(f"{h:>11}" for h in ENDINGS + ["lined up", "left floor"]))
    for player, a in averages(path).items():
        name = player if player == "scripted" else "{} {:,}".format(player.rsplit("_", 1)[0], int(player.rsplit("_", 1)[1]))
        robots = sum(a[h] for h in ENDINGS)
        print(f"{name:24}" + "".join(f"{a[h] / robots:11.0%}" for h in ENDINGS)
              + f"{a['linedup_left'] / max(0.001, a['linedup']):11.1f}{a['climbed_left'] / max(0.001, a['climbed']):11.1f}")


def show_teamwork(path):
    """Prints how well partners keep out of each other's way."""
    print("\nTeamwork, per match: robot-seconds touching a partner, seconds in which two or more robots drive at the same"
          "\nball, robot-seconds stuck against a partner for more than a second, and average meters between partners")
    print(f"{'':24}{'touching':>10}{'same ball':>11}{'stuck':>8}{'apart':>8}")
    for player, a in averages(path).items():
        name = player if player == "scripted" else "{} {:,}".format(player.rsplit("_", 1)[0], int(player.rsplit("_", 1)[1]))
        print(f"{name:24}{a['partner']:10.1f}{a['same']:11.1f}{a['stuck']:8.1f}{a['apart']:8.2f}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", help="the --run-id used for training")
    parser.add_argument("--matches", default="1v0x8", help="robots v opponents x matches each")
    parser.add_argument("--most", type=int, default=20, help="play at most this many generations, spread evenly")
    parser.add_argument("--steps", type=float, nargs="+", help="play only the generations saved nearest to these steps")
    parser.add_argument("--against", help="opponents from a saved generation, as run:steps, instead of the scripted robots")
    parser.add_argument("--seed", type=int, default=1, help="number of the first match layout. Use new ones for final scores, not those used to pick a generation")
    parser.add_argument("--skip-scripts", action="store_true", help="leave out the scripted robots, if they already played these matches")
    parser.add_argument("--share", action="store_true", help="robots leave loose balls alone that a partner is closer to")
    parser.add_argument("--share-both", action="store_true", help="the same for the opponents too, as in the game")
    parser.add_argument("--hang-in-time", action="store_true", help="the scripted climb takes over when a robot has to leave to hang in time")
    parser.add_argument("--shot-check", type=float, default=0, help="robots hold shots that would come down more than this many meters off")
    parser.add_argument("--best", action="store_true", help="robots always take the action they rate best, instead of choosing with some chance as in training")
    parser.add_argument("--defender", help="the last robot is a defense robot, as run:steps")
    parser.add_argument("--red-defender", help="the same for the opponents")
    parser.add_argument("--avoid-pins", action="store_true", help="defense robots back off just before they would be called for pinning, as in the game")
    parser.add_argument("--teacher", type=float, default=0, help="the last robot plays the scripted defense while a loaded opponent is within this many meters")
    parser.add_argument("--examples", type=Path, help="with --teacher, a folder to record that robot in, for copy_defender.py")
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
    def one(name):
        run, _, steps = (name or "").partition(":")
        return pick(run, o.results, wanted=[float(steps or 1e18)]) if name else {}
    defender, red_defender = one(o.defender), one(o.red_defender)
    copy({**players, **opponent, **defender, **red_defender}, o.project / "Assets" / "Resources" / "Generations")

    if o.examples:
        o.examples.mkdir(parents=True, exist_ok=True)
    folder = (o.results / o.run).resolve()
    name = "generations" + (f"_{o.matches}" if o.steps or o.against or o.best or o.share or o.share_both or o.hang_in_time or o.shot_check or defender or red_defender or o.teacher or o.seed != 1 else "") + "".join(f"_{step / 1e6:g}M" for step in o.steps or []) + (f"_seed{o.seed}" if o.seed != 1 else "") + (f"_against_{next(iter(opponent))}" if opponent else "") + ("_best" if o.best else "") + ("_shareboth" if o.share_both else "_share" if o.share else "") + ("_hang" if o.hang_in_time else "") + (f"_check{o.shot_check:g}" if o.shot_check else "") + ("_nopins" if o.avoid_pins else "") + (f"_teacher{o.teacher:g}" if o.teacher else "") + "".join(f"_defended_by_{d}" for d in defender) + "".join(f"_against_defender_{d}" for d in red_defender)
    out, log = folder / f"{name}.csv", folder / "report.log"
    out.unlink(missing_ok=True)
    subprocess.run([str(o.unity), "-batchmode", "-nographics", "-projectPath", str(o.project.resolve()), "-runTests",
                    "-testPlatform", "PlayMode", "-testFilter", "FrcRl.Tests.GenerationReport", "-testResults",
                    str(folder / "report.xml"), "-logFile", str(log)],
                   env={**os.environ, "FRC_REPORT": str(out), "FRC_REPORT_MATCHES": o.matches,
                        "FRC_REPORT_AVOID_PINS": "1" if o.avoid_pins else "", "FRC_REPORT_TEACHER": str(o.teacher), "FRC_REPORT_EXAMPLES": str(o.examples.resolve()) if o.examples else "", "FRC_REPORT_DEFENDER": next(iter(defender), ""), "FRC_REPORT_RED_DEFENDER": next(iter(red_defender), ""), "FRC_REPORT_PLAYERS": ",".join(players), "FRC_REPORT_OPPONENT": next(iter(opponent), ""), "FRC_REPORT_BEST": "1" if o.best else "", "FRC_REPORT_SEED": str(o.seed), "FRC_REPORT_SHOT_CHECK": str(o.shot_check), "FRC_REPORT_HANG": "1" if o.hang_in_time else "", "FRC_REPORT_SHARE": "both" if o.share_both else "1" if o.share else "", "FRC_REPORT_SKIP_SCRIPTS": "1" if o.skip_scripts else ""})
    if not out.exists():
        raise SystemExit(f"Unity did not finish the report. See {log}")
    show(out, contested="v0" not in o.matches)
    if "v0" not in o.matches:
        show_how(out)
        show_hanging(out)
        if not o.matches.startswith("1v"):
            show_teamwork(out)
    print(f"every match is in {out}")
