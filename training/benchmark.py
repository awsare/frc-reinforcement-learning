"""Measures how fast this computer can simulate and train.

    python training/benchmark.py sim   --fields 1 4 8
    python training/benchmark.py train --envs 4 --fields 4 --config config/3v3.yaml

"Robot-steps" are decisions by one robot. A robot makes 1,350 of them in a match.
"""
import argparse
import json
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
MATCH_DECISIONS = 1350


def default_build():
    return ROOT / "build" / ("mac/FrcRl.app" if sys.platform == "darwin" else "windows/FrcRl.exe")


def simulate(build, fields, seconds, port, extra):
    """One copy of the game with random actions and no learning."""
    from mlagents_envs.environment import ActionTuple, UnityEnvironment
    from mlagents_envs.side_channel.engine_configuration_channel import EngineConfigurationChannel
    from mlagents_envs.side_channel.stats_side_channel import StatsSideChannel

    engine = EngineConfigurationChannel()
    env = UnityEnvironment(str(build), base_port=port, no_graphics=True, side_channels=[engine, StatsSideChannel()],
                           additional_args=["-fields", str(fields), *extra])
    try:
        engine.set_configuration_parameters(time_scale=20, capture_frame_rate=60)
        env.reset()
        names = list(env.behavior_specs)
        if fields == 1:
            for name in names:
                spec = env.behavior_specs[name]
                print(f"  {name}: sees {[o.shape for o in spec.observation_specs]}, does {spec.action_spec}")

        def step():
            robots = 0
            for name in names:
                decisions, _ = env.get_steps(name)
                if len(decisions):
                    env.set_actions(name, env.behavior_specs[name].action_spec.random_action(len(decisions)))
                robots += len(decisions)
            env.step()
            return robots

        for _ in range(50):
            step()
        start, robots, ticks = time.perf_counter(), 0, 0
        while time.perf_counter() - start < seconds:
            robots += step()
            ticks += 1
        took = time.perf_counter() - start
        print(f"  {fields:2d} fields: {robots / took:7.0f} robot-steps/s, {ticks / took * fields / 10:6.0f}x real time over all fields")
    finally:
        env.close()


def train(build, envs, fields, cycles, port, config, device, changes, extra):
    """Real training for a short while, timed over whole collect-and-update cycles after the first."""
    settings = yaml.safe_load(Path(config).read_text())
    behavior = settings["behaviors"]["Robot"]
    for change in changes:
        path, value = change.split("=")
        *parents, last_name = path.split(".")
        target = behavior
        for name in parents:
            target = target[name]
        target[last_name] = yaml.safe_load(value)
    cycle = behavior["hyperparameters"]["buffer_size"]
    behavior["max_steps"] = int((cycles + 1.15) * cycle)
    behavior["summary_freq"], behavior["checkpoint_interval"] = cycle // 20, cycle * 1000
    with tempfile.TemporaryDirectory(prefix="frc_bench_") as folder:
        path = Path(folder) / "config.yaml"
        path.write_text(yaml.safe_dump(settings))
        command = [str(Path(sys.executable).parent / "mlagents-learn"), str(path), "--env", str(build), "--run-id", "bench",
                   "--results-dir", folder, "--num-envs", str(envs), "--no-graphics", "--base-port", str(port),
                   "--torch-device", device, "--env-args", "-fields", str(fields), *extra]
        run = subprocess.run(command, capture_output=True, text=True, errors="replace")
        output = run.stdout + run.stderr
        points = [(int(s), float(t)) for s, t in re.findall(r"Step: (\d+)\. Time Elapsed: ([\d.]+) s", output)]
        first = next((p for p in points if p[0] >= 1.1 * cycle), None)
        last = next((p for p in points if p[0] >= (cycles + 1.1) * cycle), None)
        if not first or not last:
            print(output[-3000:])
            raise SystemExit("training did not get far enough to measure")
        (s0, t0), (s1, t1) = first, last
        rate = (s1 - s0) / (t1 - t0)
        print(f"  {envs:2d} programs x {fields:2d} fields on {device}, started in {points[0][1]:.0f} s: {rate:6.0f} training steps/s, {rate * 86400 / 1e6:5.0f} million a day (measured over {t1 - t0:.0f} s)")
        timers = Path(folder) / "bench" / "run_logs" / "timers.json"
        if timers.exists():
            shares(json.loads(timers.read_text()))
        return rate


def shares(root):
    """Where the main process spent its time."""
    total, found = root["total"], {}

    def walk(node):
        for name, child in (node.get("children") or {}).items():
            short = name.split(".")[-1]
            if short in ("env_step", "step", "_update_policy", "process_trajectory", "advance", "evaluate", "communicator.exchange"):
                found[short] = found.get(short, 0) + child["total"]
            walk(child)

    walk(root)
    print("     " + ", ".join(f"{k} {100 * v / total:.0f}%" for k, v in sorted(found.items(), key=lambda x: -x[1])))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("what", choices=["sim", "train"])
    parser.add_argument("--build", type=Path, default=default_build())
    parser.add_argument("--fields", type=int, nargs="+", default=[4])
    parser.add_argument("--envs", type=int, nargs="+", default=[4])
    parser.add_argument("--seconds", type=float, default=12)
    parser.add_argument("--cycles", type=int, default=2)
    parser.add_argument("--device", default="cuda")
    parser.add_argument("--config", default=ROOT / "config" / "3v3.yaml")
    parser.add_argument("--set", nargs="*", default=[], help="config changes to try, such as hyperparameters.batch_size=4096")
    parser.add_argument("--port", type=int, default=5005)
    parser.add_argument("--extra", nargs=argparse.REMAINDER, default=[], help="options for the game, such as -redScripts")
    o = parser.parse_args()
    for f in o.fields:
        if o.what == "sim":
            simulate(o.build, f, o.seconds, o.port, o.extra)
        else:
            for e in o.envs:
                train(o.build, e, f, o.cycles, o.port, o.config, o.device, o.set, o.extra)
