"""Starts a defense robot off with examples, then trains it.

    python training/copy_defender.py copy                    copies the examples into results/defense_copy
    python training/copy_defender.py train config/defense.yaml --run-id defense3 [other mlagents-learn options]

The examples come from training/report.py --teacher 5 --examples results/examples: the best generation, with the
scripted defense taking over near loaded opponents. "copy" teaches the network to do the same. "train" is
mlagents-learn, with reminders of the examples that fade out over the first steps, so what it does in the end is
only what earns reward.
"""
import argparse
import os
import sys
from pathlib import Path

import numpy as np
from mlagents.torch_utils import default_device, torch
from mlagents.trainers.policy.torch_policy import TorchPolicy
from mlagents.trainers.settings import NetworkSettings
from mlagents.trainers.torch_entities.model_serialization import ModelSerializer
from mlagents.trainers.torch_entities.networks import SimpleActor
from mlagents_envs.base_env import ActionSpec, BehaviorSpec, DimensionProperty, ObservationSpec, ObservationType

ROOT = Path(__file__).resolve().parent.parent
SELF, OTHERS, CARGO = 45, (5, 14), (22, 9)
CHOICES = (2, 4, 3)
SEEN = SELF + OTHERS[0] * OTHERS[1] + CARGO[0] * CARGO[1]
FULL = 3.0  # the network's output for full speed: ML-Agents divides it by 3


class Examples:
    def __init__(self, folder):
        files = sorted(Path(folder).glob("*.bin"))
        rows = np.concatenate([np.fromfile(f, dtype=np.float32).reshape(-1, SEEN + 6) for f in files])
        self.rows = torch.from_numpy(rows).to(default_device())
        print(f"{len(rows):,} examples from {len(files)} matches")

    def batch(self, index):
        rows = self.rows[index]
        others = SELF + OTHERS[0] * OTHERS[1]
        # The network takes its lists in alphabetical order, then the robot itself.
        seen = [rows[:, others:SEEN].reshape(-1, *CARGO), rows[:, SELF:others].reshape(-1, *OTHERS), rows[:, :SELF]]
        return seen, rows[:, SEEN:SEEN + 3], rows[:, SEEN + 3:].long()

    def loss(self, actor, index):
        """How far the robot's usual choice is from the example: (driving, choices)."""
        seen, drive, choice = self.batch(index)
        body, _ = actor.network_body(seen)
        dists = actor.action_model._get_dists(body, torch.ones(len(index), sum(CHOICES), device=body.device))
        driving = torch.nn.functional.mse_loss(dists.continuous.mean.clamp(-FULL * 1.2, FULL * 1.2) / FULL, drive)
        # Climbing and shooting are rare but matter, so they count for more than the many moments without.
        choosing = 0
        for i, d in enumerate(dists.discrete):
            picked = choice[:, i]
            weight = torch.where((picked > 0) & (i > 0), 3.0, 1.0)
            choosing = choosing - (weight * torch.log(d.probs.gather(1, picked[:, None]).squeeze(1) + 1e-7)).mean()
        return driving, choosing


def spec():
    entity, vector = (DimensionProperty.VARIABLE_SIZE, DimensionProperty.NONE), (DimensionProperty.NONE,)
    kind = ObservationType.DEFAULT
    return BehaviorSpec([ObservationSpec(CARGO, entity, kind, "cargo"), ObservationSpec(OTHERS, entity, kind, "others"),
                         ObservationSpec((SELF,), vector, kind, "self")], ActionSpec(3, CHOICES))


def copy(o):
    policy = TorchPolicy(0, spec(), NetworkSettings(normalize=True, hidden_units=256, num_layers=2), SimpleActor,
                         {"conditional_sigma": False, "tanh_squash": False})
    start = torch.load(o.start, map_location=default_device())
    policy.actor.load_state_dict(start["Policy"])
    examples = Examples(o.examples)
    order = torch.randperm(len(examples.rows))
    held, rest = order[:20000], order[20000:]
    weights = [p for n, p in policy.actor.named_parameters() if "log_sigma" not in n]
    adam = torch.optim.Adam(weights, lr=5e-4)

    def check(name):
        with torch.no_grad():
            parts = [examples.loss(policy.actor, c) for c in held.split(4000)]
        print(f"{name}: driving {sum(p[0].item() for p in parts) / len(parts):.4f}, choices {sum(p[1].item() for p in parts) / len(parts):.4f}", flush=True)

    check("before")
    for epoch in range(o.epochs):
        for g in adam.param_groups:
            g["lr"] = 5e-4 * (1 - epoch / o.epochs)
        for index in rest[torch.randperm(len(rest))].split(2048):
            driving, choosing = examples.loss(policy.actor, index)
            adam.zero_grad()
            (4 * driving + choosing).backward()
            adam.step()
        check(f"round {epoch + 1}")

    out = ROOT / "results" / "defense_copy" / "Robot"
    out.mkdir(parents=True, exist_ok=True)
    start["Policy"] = policy.actor.state_dict()
    if o.critic:  # already used to judging defense
        judge = torch.load(o.critic, map_location=default_device())
        start.update({k: v for k, v in judge.items() if k.startswith("Optimizer")})
    torch.save(start, out / "Robot-1.pt")
    ModelSerializer(policy).export_policy_model(str(out / "Robot-1"))
    print("saved", out / "Robot-1.pt")


class Reminders:
    """Takes the place of ML-Agents' own copying, which compares with one third of the speed the example drove at."""

    def __init__(self, policy, settings, policy_learning_rate, **_):
        self.policy, self.steps, self.rate = policy, settings.steps, policy_learning_rate * settings.strength
        self.examples = Examples(settings.demo_path)
        self.adam = torch.optim.Adam([p for n, p in policy.actor.named_parameters() if "log_sigma" not in n], lr=self.rate)

    def update(self):
        left = 1 - self.policy.get_current_step() / self.steps
        if left <= 0:
            return {"Losses/Pretraining Loss": 0}
        for g in self.adam.param_groups:
            g["lr"] = self.rate * left
        total = []
        for _ in range(30):
            driving, choosing = self.examples.loss(self.policy.actor, torch.randint(len(self.examples.rows), (2048,)))
            loss = 4 * driving + choosing
            self.adam.zero_grad()
            loss.backward()
            self.adam.step()
            total.append(loss.item())
        return {"Losses/Pretraining Loss": float(np.mean(total))}


if __name__ == "__main__":
    os.chdir(ROOT)
    if len(sys.argv) > 1 and sys.argv[1] == "train":
        import mlagents.trainers.optimizer.torch_optimizer as optimizer
        from mlagents.trainers.learn import main

        optimizer.BCModule = Reminders
        sys.argv = [sys.argv[0]] + sys.argv[2:]
        main()
    else:
        parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
        parser.add_argument("what", choices=["copy"])
        parser.add_argument("--start", default="results/3v3_5/Robot/Robot-18000361.pt")
        parser.add_argument("--critic", default="results/defense2/Robot/Robot-1999878.pt")
        parser.add_argument("--examples", default="results/examples")
        parser.add_argument("--epochs", type=int, default=12)
        copy(parser.parse_args())
