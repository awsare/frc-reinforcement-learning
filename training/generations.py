"""Copies the generations saved by a training run into Unity, so the Match scene can play them.

    python training/generations.py solo                       all of them
    python training/generations.py solo --most 20             20 spread evenly from first to last
    python training/generations.py solo --steps 2e6 5e6       the ones saved nearest to these steps
    python training/generations.py --history                  20 from all the runs the best robots came from, in order
"""
import argparse
import re
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Each run started from the one before it: run, how many of its steps the next one was built on, and which to show
HISTORY = [
    ("solo", 10_000_000, [0.25e6, 1e6, 2.25e6, 4e6, 6e6, 10e6]),
    ("3v3_scripted2", 6_000_000, [1e6, 2.5e6, 4e6, 6e6]),
    ("3v3_3", 5_000_000, [2.5e6, 5e6]),
    ("3v3_5", 18_000_000, [2.5e6, 5e6, 7e6, 9e6, 12e6, 15e6, 16.5e6, 18e6]),
]


def pick(run, results=ROOT / "results", most=None, wanted=None):
    """The chosen generations of a run, as {name in Unity: saved file}."""
    found = {}
    for path in (results / run / "Robot").glob("Robot-*.onnx"):
        match = re.fullmatch(r"Robot-(\d+)", path.stem)
        if match:
            found[int(match[1])] = path
    steps = sorted(found)
    if len(steps) > 1 and steps[-1] - steps[-2] < 0.01 * steps[-1]:
        del steps[-2]  # training also saves when it ends, often just after a regular save
    if not steps:
        raise SystemExit(f"no generations in {results / run / 'Robot'}")
    if wanted:
        steps = sorted({min(steps, key=lambda s: abs(s - w)) for w in wanted})
    elif most and len(steps) > most:
        last = len(steps) - 1
        steps = [steps[round(i * last / max(1, most - 1))] for i in range(most)]
    return {f"{run}_{step:010d}": found[step] for step in steps}


def history(results=ROOT / "results"):
    """A spread from every run in HISTORY, named by all the steps trained up to then."""
    found, before = {}, 0
    for run, used, wanted in HISTORY:
        for name, path in pick(run, results, wanted=wanted).items():
            found[f"all_{before + int(name.rsplit('_', 1)[1]):010d}"] = path
        before += used
    return found


def copy(picked, to):
    to.mkdir(parents=True, exist_ok=True)
    for name, path in picked.items():
        shutil.copyfile(path, to / f"{name}.onnx")
    print(f"copied {len(picked)} generations, {min(picked)} to {max(picked)}, into {to}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", nargs="?", help="the --run-id used for training")
    parser.add_argument("--most", type=int, help="copy at most this many")
    parser.add_argument("--steps", type=float, nargs="+", help="copy the ones saved nearest to these steps")
    parser.add_argument("--history", action="store_true", help="copy a spread from every run the best robots came from")
    parser.add_argument("--results", type=Path, default=ROOT / "results")
    parser.add_argument("--to", type=Path, default=ROOT / "unity" / "Assets" / "Resources" / "Generations")
    o = parser.parse_args()
    if bool(o.run) == o.history:
        parser.error("name a run, or use --history")
    copy(history(o.results) if o.history else pick(o.run, o.results, o.most, o.steps), o.to)
