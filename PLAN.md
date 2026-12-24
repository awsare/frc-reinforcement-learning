# Rapid React 3v3 RL: Plan

**Goal:** find out which strategies (cycling, defense, ball denial, role-splitting) emerge from 3v3 self-play.

| Decision | Choice | Decided by |
|---|---|---|
| Simulator | Unity 6 + ML-Agents | You |
| Robots | 6 identical swerve robots | You |
| Observations | Full field state, no cameras | You |
| Match | 105 s: teleop (2:15) minus the final 30 s | Your scope, manual timing |
| Algorithm | MA-POCA with self-play, one shared policy | Proposed |

Values marked *(assumed)* are starting guesses to tune. Other game numbers come from the 2022 game manual.

## 1. What we simulate

### Field
- 16.46 x 8.23 m (54 x 27 ft), walled so cargo cannot leave.
- Central hub, 2.72 m square footprint, with 4 fenders and 4 lower exits.
  - Upper goal: opening 2.64 m high, 1.22 m diameter, **2 points**.
  - Lower goal: opening 1.04 m high, 1.53 m diameter, **1 point**.
- Hangar truss legs as obstacles. No climbing.
- Launch pads on the two hangar legs nearest the hub.
- Terminals as solid corner obstacles in v1. No human players until later.

### Cargo
- 11 red and 11 blue. 0.24 m diameter, 0.27 kg.
- A dropped ball should rebound to 0.64-0.76 m from 0.91 m. This is an automated physics test.
- Scored cargo is held inside the hub, then released from a random exit: about 7 s after an upper goal, 5 s after a lower goal. We script this instead of simulating the agitator.
- Points always go to the alliance matching the **ball's color**, whoever shot it.

### Robot
- 0.76 m square frame (the manual's 120 in perimeter limit), plus bumpers.
- About 65 kg with battery and bumpers *(assumed)*. The manual's limit is 56 kg without them.
- One rigidbody, not four simulated wheel modules. The action sets a target velocity, and a controller applies force to reach it, **capped by tire grip**. That cap makes pushing matches realistic: equal robots stall, and a hit from the side moves you.
- Top speed 4.5 m/s, grip coefficient 1.1 *(assumed)*. Motors can push with 90% of grip, while holding and braking use all of it, so a planted robot can hold its ground *(assumed)*.
- Front intake, 2-ball storage in order. It can pick up either color.
- Fixed forward shooter. The simulator computes launch speed for the chosen goal and adds random error that grows with distance and robot speed. The policy still chooses position, aim and timing.
- Balls in flight are physical, so robots can block shots.

### Fouls
Points go to the opponent. A foul is 4 and a tech foul is 8.

| Rule | Simulated as | Phase |
|---|---|---|
| G207 launch pad | Touching an opponent who is on their own pad: foul | v1 |
| G202 pinning | Pin over 5 s: foul, then a tech foul per further 5 s. Ends at 1.83 m separation; 3 s wait before re-pinning | v1 |
| G403 2-cargo limit | Intake refuses a third ball | v1 |
| G404 hoarding | Restricting more than 3 opposing cargo | Later |
| G203 collusion | Two robots shutting down a major part of play | Later, if it emerges |

Tipping, damage and entanglement are left out. Robots cannot tip over.

### Match start
There is no autonomous period, so each match starts from a randomized "just after auto" state: random robot poses on each alliance's side, random cargo positions, and 0-2 balls preloaded. All 22 balls stay in play.

## 2. RL design

### Actions (10 decisions per second, 50 Hz physics)
- Continuous (3): field-relative x velocity, y velocity, rotation.
- Discrete: intake on/off; shooter {hold, shoot upper, shoot lower, eject}.
- Impossible actions, such as shooting while empty, are masked.

### Observations
- **Self:** pose, velocity, stored ball colors, shooter readiness, pin timer, on-pad flag.
- **Match:** time left, score difference, cargo currently in the hub.
- **Other 5 robots** and **all 22 cargo:** relative position, velocity, and team or color. These go through ML-Agents `BufferSensor`s, which handle variable-length lists.
- Blue sees the field rotated 180 degrees, so both alliances share one policy.

### Rewards

| Reward | Given to | Purpose |
|---|---|---|
| Change in (our score - their score), scaled | Team | Main signal. It also rewards defense and penalizes fouls |
| Win +1, loss -1, draw 0 at the end | Team | True objective. ML-Agents' ELO depends on it |
| Small bonus for own-color pickups and approach | Robot | Bootstrapping only, faded to zero |

We never reward defense directly. If it appears, it is because it wins matches.

### Training
- `poca` trainer: its critic judges the whole team, which helps with "who deserves credit?"
- Both alliances share a behavior name but have different team IDs. Opponents are drawn from past snapshots.
- Starting discount 0.995, a horizon of about 20 s, meant to cover one scoring cycle *(assumed)*.

### Curriculum
Each stage starts from the previous stage's weights.
1. **1 robot, no opponents:** collect and score.
2. **3v0:** share space and cargo.
3. **1v1 self-play:** contact, pushing, fouls.
4. **3v3 against scripted bots.**
5. **3v3 self-play:** the real experiment.

The observation and action layout stays fixed from stage 1, with absent robots left out of the list, so weights carry over.

## 3. Setup

Checked on this PC: RTX 2070 Super (8 GB), i7-10700K, 16 GB RAM. Unity 6000.7.1f1 is installed, and there is a Python 3.10 folder to check at milestone 4.

| Component | Version |
|---|---|
| Unity | 6000.0 or later |
| `com.unity.ml-agents` | 4.1.0 |
| `mlagents` | 1.1.0 |
| Python | 3.10.1 to 3.10.12, in its own environment |
| PyTorch | 2.1.1 to 2.8.0, CUDA build |

```
frc-rl/
  unity/Assets/Scripts/   Field, Cargo, Hub, Robot, Referee, MatchController, Agent
  unity/Assets/Tests/     physics and rules tests
  config/                 one training YAML per curriculum stage
  analysis/               match logs to metrics and heatmaps
  PLAN.md
```

## 4. Milestones

| # | Build | Done when |
|---|---|---|
| 1 (built, awaiting your check) | Field, cargo, one robot you can drive | Keyboard driving, pickup and scoring work; bounce and pushing tests pass |
| 2 | Hub recycling, score, clock, fouls | Tests cover every v1 rule, and cargo count is always 22 |
| 3 | Scripted cycler and defender bots | A full 3v3 scripted match runs without errors |
| 4 | Agent and **speed benchmark** | Steps per second measured in a headless build with multiple fields |
| 5 | Stages 1-2 | One trained robot outscores the scripted cycler |
| 6 | Stages 3-4 | Trained team beats scripted bots in over 80% of 200 matches |
| 7 | Stage 5 | Newest policy beats older snapshots, not just its latest opponent |
| 8 | Strategy analysis | Heatmaps, cycle times, defense time and replays |

**Milestone 4 is the go/no-go point.** A match is 1,050 decisions per robot, or 3,150 for the learning team. Once we measure speed, we can estimate training time. If it is too slow, in order: simplify colliders, lower the decision rate, shorten training matches, then consider 2v2 or a custom GPU simulator.

## 5. Finding strategies
- **Metrics:** points, cycle time, accuracy, opposing cargo held, contact time, fouls drawn and committed.
- **Role-splitting:** does one robot consistently defend while two score?
- **Experiments:** disable defense, change shooter range or top speed, and see how strategy shifts.
- **Repeats:** use at least 3 random seeds before calling something a strategy instead of a fluke.

## 6. Main risks

| Risk | Response |
|---|---|
| Unity is too slow for 3v3 | Benchmark at milestone 4, before long runs |
| Policies exploit physics bugs | Watch replays at every stage; add a test for each exploit |
| Everyone defends and nobody scores | Start from scoring-capable weights; keep varied past opponents |
| Self-play goes in circles | Evaluate against a fixed set of old snapshots and scripted bots |
| Robots farm fouls | Track points from fouls separately; check the referee logic |

## 7. Defaults you may want to change
1. **Human players:** left out of v1. Adding them makes terminals useful for feeding cargo.
2. **Robot specs:** generic. Send your team's speed, weight and shooter range to use those instead.
3. **Shooter:** fixed forward. A turret would allow shooting while driving in any direction and make defense harder.
4. **Intaking opponent cargo:** allowed, so robots can steal or relocate it, as in the real game.
