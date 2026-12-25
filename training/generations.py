"""Copies the generations saved by a training run into Unity, so the Match scene can play them.

    python training/generations.py solo             all of them
    python training/generations.py solo --most 20   20 spread evenly from first to last
"""
import argparse
import re
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", help="the --run-id used for training")
    parser.add_argument("--most", type=int, help="copy at most this many")
    parser.add_argument("--results", type=Path, default=ROOT / "results")
    parser.add_argument("--to", type=Path, default=ROOT / "unity" / "Assets" / "Resources" / "Generations")
    o = parser.parse_args()

    found = {}
    for path in (o.results / o.run / "Robot").glob("Robot-*.onnx"):
        match = re.fullmatch(r"Robot-(\d+)", path.stem)
        if match:
            found[int(match[1])] = path
    steps = sorted(found)
    if len(steps) > 1 and steps[-1] - steps[-2] < 0.01 * steps[-1]:
        del steps[-2]  # training also saves when it ends, often just after a regular save
    if not steps:
        raise SystemExit(f"no generations in {o.results / o.run / 'Robot'}")
    if o.most and len(steps) > o.most:
        last = len(steps) - 1
        steps = [steps[round(i * last / max(1, o.most - 1))] for i in range(o.most)]
    o.to.mkdir(parents=True, exist_ok=True)
    for step in steps:
        shutil.copyfile(found[step], o.to / f"{o.run}_{step:010d}.onnx")
    print(f"copied {len(steps)} generations, {steps[0]:,} to {steps[-1]:,} steps, into {o.to}")
