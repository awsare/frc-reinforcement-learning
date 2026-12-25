# Rapid React 3v3 RL: Plan

**Goal:** find out which strategies (cycling, defense, ball denial, role-splitting, when to hang) emerge from 3v3 self-play.

| Decision | Choice | Decided by |
|---|---|---|
| Simulator | Unity 6 + ML-Agents | You |
| Robots | 6 identical swerve robots | You |
| Observations | Full field state, no cameras | You |
| Match | Full 135 s teleop, with hanging in the final 30 s. No autonomous | You, manual timing |
| Algorithm | MA-POCA with self-play, one shared policy | Proposed |

Values marked *(assumed)* are starting guesses to tune. Other game numbers come from the 2022 game manual.

## 1. What we simulate

### Field
- 16.46 x 8.23 m (54 x 27 ft), walled so cargo cannot leave.
- Central hub, 2.72 m square footprint, with 4 fenders and 4 lower exits.
  - Upper goal: opening 2.64 m high, 1.22 m diameter, **2 points**.
  - Lower goal: opening 1.04 m high, 1.53 m diameter, **1 point**.
- One hangar per alliance, with truss legs as obstacles and four rungs to hang from.
- Launch pads on the two hangar legs nearest the hub.
- Terminals as solid corner obstacles in v1. No human players until later.

### Cargo
- 11 red and 11 blue. 0.24 m diameter, 0.27 kg.
- A dropped ball should rebound to 0.64-0.76 m from 0.91 m. This is an automated physics test. Bounces shrink until the ball rests, about 6 s after a 1.5 m drop.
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

### Hanging
The climb is automated: the policy only decides whether, when and how high. It works in the final 30 s, inside the robot's own hangar.

| Rung | Points | Time from the floor *(assumed)* |
|---|---|---|
| Low | 4 | 2.5 s |
| Mid | 6 | 4 s |
| High | 10 | 8 s |
| Traversal | 15 | 13 s |

- Lining up adds about 1 s. Rungs are climbed in order (mid, high, traversal), and only the last rung fully reached counts. Low is a separate, quick option.
- Leaving the floor is a commitment: the robot cannot come down or score cargo again.
- The hangar fits two robots side by side. In each half, a robot on mid, high or traversal blocks the rungs next to it, so climbing order matters.
- This creates the choices we want to study: one more cycle or hang now, who hangs first, and whether to stop at a lower rung.

### Fouls
Points go to the opponent. A foul is 4 and a tech foul is 8.

| Rule | Simulated as | Phase |
|---|---|---|
| G207 launch pad | Touching an opponent who is on their own pad: foul | v1 |
| G202 pinning | Pin over 5 s: foul, then a tech foul per further 5 s. Ends at 1.83 m separation; 3 s wait before re-pinning | v1 |
| G208 hangar | Touching an opponent who is on its mid, high or traversal rung, or in its hangar zone in the final 30 s: that opponent gets a traversal hang (15) | v1 |
| G403 2-cargo limit | Intake refuses a third ball | v1 |
| G404 hoarding | Restricting more than 3 opposing cargo | Later |
| G203 collusion | Two robots shutting down a major part of play | Later, if it emerges |

A robot that rams an opponent just to draw a launch pad or hangar foul gets nothing (our reading of G201). The exception is an opponent inside the rammer's own hangar.

Tipping, damage and entanglement are left out. Robots cannot tip over.

### Match start
There is no autonomous period, so each match starts from a randomized "just after auto" state: random robot poses on each alliance's side, random cargo positions, and 0-2 balls preloaded. All 22 balls stay in play. A seed repeats the same start, but not exactly the same match.

## 2. RL design

### Actions (10 decisions per second, 50 Hz physics)
- Continuous (3): sideways, forward and turning speed, relative to the robot.
- Discrete: intake on/off; shooter {hold, shoot upper, shoot lower, eject}; climb {no, low, up}. "Up" keeps climbing for as long as it is chosen.
- Impossible actions, such as shooting while empty or climbing outside the hangar, are masked.

### Observations
- **Self:** pose, velocity, stored ball colors, shooter readiness, pin timer (the referee's own), on-pad flag, rung and climb progress.
- **Match:** time left, score difference, cargo currently in the hub, which rungs are free.
- **Other 5 robots** and **all loose cargo:** direction, distance, velocity, and team or color. These go through ML-Agents `BufferSensor`s, which handle variable-length lists.
- Everything is seen from the robot's own point of view, and red's place on the field is rotated 180 degrees, so both alliances share one policy.

### Rewards

| Reward | Given to | Purpose |
|---|---|---|
| Change in (our score - their score), scaled | Team | Main signal. It includes hang points as each rung is reached, rewards defense and penalizes fouls |
| Win +1, loss -1, draw 0 at the end | Team | True objective. ML-Agents' ELO depends on it |
| Small bonus for own-color pickups and approach | Robot | Bootstrapping only, faded to zero |

We never reward defense directly. If it appears, it is because it wins matches.

### Training
- `poca` trainer: its critic judges the whole team, which helps with "who deserves credit?"
- Both alliances share a behavior name but have different team IDs. Opponents are drawn from past snapshots.
- Starting discount 0.995, a horizon of about 20 s, meant to cover one scoring cycle *(assumed)*.
- First matches start at different points on the clock, so training always sees every part of a match.

### Watching it improve
- **Generations:** training saves the policy every 250,000 to 500,000 steps and never deletes one. `training/generations.py <run>` copies them into Unity, where the Match scene can play any generation against any other or against the scripts.
- **Metrics:** points, win rate, shooting accuracy, cargo collected, hang points, fouls and skill rating are logged all through training. `training/graph.py <run>` turns them into graphs and a spreadsheet, during training or after.

### Scripted robots
Hand-written yardsticks that use the same commands and decision rate as the policies will.
- **Scorer:** collects its own cargo, shoots from within about 3 m, and hangs as late as it safely can. Two go for traversal and the third takes low.
- **Defender:** gets between the most dangerous opponent and the hub and pushes, backing off before a pin is called.

| Measured | Result |
|---|---|
| Lone scorer, no opponents | 82-96 cargo points a match |
| Three scorers in 3v3 | 138-156 cargo points, limited by how fast the hub returns cargo |
| Lone scorer against a defender | about 18-24 cargo points instead of about 90 |
| 3v3, swapping one of three scorers for a defender | opponent scores 27 less, own side 43 less; wins 1 of 12 |

So scripted defense works one on one but does not pay off in 3v3. Whether trained robots find a defense that does is one of the main questions.

### Curriculum
Each stage starts from the previous stage's weights.
1. **1 robot, no opponents:** collect and score.
2. **3v0:** share space and cargo.
3. **1v1 self-play:** contact, pushing, fouls, hanging or scoring.
4. **3v3 against scripted bots.**
5. **3v3 self-play:** the real experiment.

The observation and action layout stays fixed from stage 1, with absent robots left out of the list, so weights carry over.

## 3. Setup

Checked on this PC: RTX 2070 Super (8 GB), i7-10700K, 16 GB RAM. Unity 6000.7.1f1 and Python 3.10.11 are installed, and the training tools are in `.venv` (see `requirements.txt`).

| Component | Version |
|---|---|
| Unity | 6000.0 or later |
| `com.unity.ml-agents` | 4.1.0 |
| `mlagents` | 1.1.0 |
| Python | 3.10.1 to 3.10.12, in its own environment |
| PyTorch | 2.8.0, CUDA build |

```
frc-rl/
  unity/Assets/Scripts/   Field, Cargo, Hub, Hangar, Robot, Climber, Match, Referee, NavGrid, ScriptedDriver, Agent
  unity/Assets/Tests/     physics and rules tests
  config/                 one training YAML per curriculum stage
  training/               speed test, generation copier, graphs
  build/                  the windowless training program (Unity menu: FRC > Build Training Program)
  results/                one folder per training run: generations and metrics
  announcer/              script and tools for the announcer's lines
  analysis/               match logs to heatmaps (milestone 8)
  PLAN.md
```

## 4. Milestones

| # | Build | Done when |
|---|---|---|
| 1 (done) | Field, cargo, one robot you can drive | Keyboard driving, pickup and scoring work; bounce and pushing tests pass |
| 2 (done) | Hub recycling, score, clock, fouls, hanging, follow camera | Tests cover every v1 rule, and cargo count is always 22 |
| 3 (done) | Scripted scorer and defender, random starts | A full 3v3 scripted match runs without errors |
| 4 (done) | Agent and **speed benchmark** | Steps per second measured in a headless build with multiple fields |
| 5 (stage 1 done) | Stages 1-2 | One trained robot outscores the scripted scorer (82-96 cargo points alone) |
| 6 | Stages 3-4 | Trained team beats scripted bots in over 80% of 200 matches |
| 7 | Stage 5 | Newest policy beats older snapshots, not just its latest opponent |
| 8 | Strategy analysis | Heatmaps, cycle times, defense time and replays |

**Milestone 4 was the go/no-go point: go.** A match is 1,350 decisions per robot, or 4,050 training steps for the learning team. Measured on this PC in 3v3 self-play, with the Unity editor also open:

| Programs x fields each | Update batch / buffer | Training steps per second |
|---|---|---|
| 4 x 4 | 2,048 / 40,960 | 450 |
| 4 x 16 | 2,048 / 40,960 | 990 |
| 2 x 32 | 2,048 / 40,960 | 1,177 |
| 2 x 32 | 4,096 / 81,920 | 1,547 |
| **4 x 32** | 4,096 / 81,920 | **1,791** |
| 2 x 64 | 4,096 / 81,920 | 1,800 |

- About 1,800 steps per second is roughly 150 million a day, or 38,000 matches. A 50 million step run takes about 8 hours.
- These are short tests of about a minute. Long runs may be somewhat slower.
- The game is not the bottleneck. ML-Agents' single Python process is, so simplifying the physics would gain little.
- To compare another computer: `python training/benchmark.py train --envs 4 --fields 32`.

**Milestone 5, stage 1: the trained robot beats the scripted one.** Playing alone in the same 40 matches, 10 million training steps in:

| Robot | Total | Cargo | Hanging | Shots scored |
|---|---|---|---|---|
| Scripted | 105.2 +-0.7 | 90.2 | 15.0 | 98% |
| Trained | 118.7 +-1.6 | 118.7 | 0 | 76% |

- It shoots about 1.7 times as often (78 shots a match against 46) and accepts more misses.
- It stopped hanging, and did not start again once the bonuses for collecting and aiming ended. Alone, that costs it almost nothing: it scores nearly as much in those seconds as a hang pays (+2.4 +-3.1 points when the script took over to hang).
- With three robots hanging is worth more, because they share the same 11 balls. Stage 2 practices it on purpose at first: some matches start near the end, and a robot that begins lining up has to finish.

## 5. Finding strategies
- **Metrics:** points, cycle time, hang start time and rung, accuracy, opposing cargo held, contact time, fouls drawn and committed.
- **Role-splitting:** does one robot consistently defend while two score?
- **Experiments:** disable defense, change shooter range or top speed, and see how strategy shifts.
- **Repeats:** use at least 3 random seeds before calling something a strategy instead of a fluke.

## 6. Main risks

| Risk | Response |
|---|---|
| Training is too slow for 3v3 | Measured at milestone 4: about 8 hours per 50 million steps |
| Policies exploit physics bugs | Watch replays at every stage; add a test for each exploit |
| Everyone defends and nobody scores | Start from scoring-capable weights; keep varied past opponents |
| Self-play goes in circles | Evaluate against a fixed set of old snapshots and scripted bots |
| Robots farm fouls | Track points from fouls separately; check the referee logic |

## 7. Choices so far
1. **Human players:** left out (your choice).
2. **Robot specs:** generic, with no real robot to match (your choice).
3. **Shooter:** fixed forward (your choice).
4. **Climb times:** our guesses, in `Assets/Config/RobotSpec`. Slower climbs favor scoring; faster ones favor hanging.
5. **Intaking opponent cargo:** allowed, so robots can steal or relocate it, as in the real game.

## 8. The game

`Assets/Generated/Play.unity`, or the stand-alone program (Unity menu: FRC > Build Game, saved in `build/game`). The physics, rules and robots are exactly the ones used in training. Everything here only draws, plays sound or gives a robot commands.

| Part | What it does |
|---|---|
| Matches | 3v3 with two AI teammates, 1v1, solo practice, or watching the AI |
| Controls | Controller, or keyboard and mouse. Hold to auto-aim; shots wait until the robot is lined up |
| Difficulty | Saved training generations, listed in `Assets/Config/AiLevels` |
| Cameras | Behind the robot, driver station, broadcast |
| Arena | High Definition Render Pipeline, live scoreboards, crowd, light show, sparks and confetti |
| Announcer | About 300 recorded lines, chosen by what is happening. Talks almost nonstop unless turned down |
| Quality | Fast, Balanced, High, Ultra: 263, 218, 147 and 88 frames per second at 1080p on this PC, with training running at the same time |

- **Code:** `Assets/Show` holds everything visual and `Assets/Show/Play` the game itself. Nothing in `Assets/Scripts` depends on either, and training leaves them out.
- **Checking the physics:** every collider, mass and material was compared before and after the graphics work.
- **Art:** public-domain textures and sounds, listed in `Assets/Art/Credits.md`. The rest is made in code.
- **Measuring speed:** `"Rapid React.exe" -benchmark <folder>` writes the frame rate at each quality level.
