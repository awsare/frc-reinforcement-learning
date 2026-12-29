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
| Points scored, 0.1 each | Robot and team, split by `team_share` | Main signal. Includes hang points as each rung is reached |
| Points given away by fouls, 0.1 each | Robot and team, split the same way | A foul costs the robot that commits it everything it gives away, at any `team_share` |
| Win +1, loss -1, draw 0 at the end | Team | True objective, worth as much as 10 points |
| Small bonuses for pickups, aiming and hanging | Robot | Bootstrapping only, faded to zero |

`team_share` decides how much of a point is shared: at 0 a robot is rewarded for its own points only, at 1 for its team's score difference only. It starts low and grows during training (see the results under milestone 6 for why).

We never reward defense directly. If it appears, it is because it wins matches.

### Training
- `poca` trainer. It adds up the rewards of all robots in a group, so a robot cannot tell its own points from a partner's. For that reason each robot is its own group (`-oneByOne`), and `team_share` handles teamwork instead.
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
The original plan was 1 robot, 3v0, 1v1, 3v3 against scripts, then self-play. What was used:

| Stage | Run | Starts from | Result |
|---|---|---|---|
| 1. One robot, no opponents | `solo`, 10 million steps | nothing | Used |
| 2. Three robots, no opponents | `3v0`, 2 million | `solo` | Dropped: no improvement, and no hanging |
| 3. 3v3 against scripts, with some 1v1 fields | `3v3_scripted2`, 6 million | `solo` | Used |
| 4. Self-play, with some 1v1 and some scripted opponents | `3v3_3`, 5 of its 9.9 million steps | `3v3_scripted2` | Used |
| 5. More self-play, 60% of the reward shared | `3v3_5`, 18 million | `3v3_3` | Used. The final robots |
| 6. Learning when to hang, with cargo sharing | `3v3_6`, stopped at 1.5 million | `3v3_5` | Dropped: no clear change in hanging |
| 7. The same with much more practice at the end of matches | `3v3_7`, stopped at 1.3 million | `3v3_6` | Dropped: more hanging, but weaker overall |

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
  art/                    script that prepares the people around the field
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
| 5 (done) | Stage 1 | One trained robot outscores the scripted scorer (82-96 cargo points alone) |
| 6 (done) | Stages 3 to 5 | Trained team beats scripted bots in over 80% of 200 matches |
| 7 (done) | Stages 4 and 5 | Newest policy beats older snapshots, not just its latest opponent |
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
- With three robots hanging is worth more, because they share the same 11 balls. Later stages practice it on purpose at first: some matches start near the end, and a robot that begins lining up has to finish.

**Milestone 6, first attempt: trained teams lost to the scripted ones in 3v3.** `3v3_scripted2` against the scripted robots, 32 matches in 3v3 and 40 in 1v1. "Usual" picks moves with some randomness, as in training; "best move" always plays the move the robot rates highest.

| Training steps | 3v3 points, usual | 3v3 points, best move | 3v3 wins, best move | 1v1 wins, usual | 1v1 wins, best move |
|---|---|---|---|---|---|
| 1 million | 79 | 75 | 0 of 32 | 0 of 40 | 11.5 of 40 |
| 4 million | 106 | 113 | 0 of 32 | 0 of 40 | 26 of 40 |
| 6 million | 116 | 124 | 2 of 32 | 6.5 of 40 | 29 of 40 |

A tie counts as half a win. A scripted team in the same place scores about 180. In 3v3 the difference between the two ways of playing is within chance; in 1v1 it is large.

What did not work, and what fixed it:
- **Rewarding the whole team for everything.** Three robots without opponents scored 163 points at 1 million steps and 153 at 2 million (no real change, each is +-10), and never hung; a scripted trio scores 219. A first try against the scripts failed too. Rewarding each robot for its own points first got them learning again.
- **Large learning steps in self-play.** At a learning rate of 0.0003, points against the scripts fell from 116 to 98 in 2 million steps. At 0.0001 they held. That is the likely cause, not a proven one.
- **More self-play was not always better.** At 5 million steps `3v3_3` won 28.5 of 40 matches against the version it started from. After that its shooting got worse (1v1 accuracy 76% at 7 million, 70% at 9 million) while 3v3 points held, so it was stopped at 9.9 million.

Where the points are lost in 3v3, for `3v3_3` at 7 to 9 million steps against a scripted team: 65-66% accuracy instead of 96%, about 16 hang points instead of 33, and 12-17 points given away by touching opponents in their hangar instead of about 2. The robots take more shots than the script (84-89 against 77), so collecting is not the problem.

**Milestone 6, second attempt: more self-play and cargo sharing.** `3v3_5` against the scripted robots, always playing its best move, 64 matches a row on the same layouts unless noted:

| Robots | Points | Opponent | Won |
|---|---|---|---|
| 12 million steps | 174.6 +-2.9 | 172.8 | 41 of 64 |
| 12 million, sharing cargo | 185.6 +-2.0 | 167.3 | 53.5 of 64 |
| 18 million, sharing cargo | 192.3 +-1.5 | 167.7 | 57.5 of 64 |
| 18 million, sharing cargo, 64 other layouts | 195.4 +-1.6 | 167.5 | 62 of 64 |
| Scripted team in the same place | 180.2 +-1.0 | 165.1 | 58 of 64 |

These layouts were also used to choose between generations, so the final number comes from 200 matches on new ones:

| 200 new layouts each | Points | Opponent | Won |
|---|---|---|---|
| **18 million, sharing cargo** | **193.1 +-0.9** | 165.4 | **188.5 of 200 (94%)** |
| Scripted team in the same place | 180.7 +-0.5 | 164.0 | 181.5 of 200 (91%) |

**Milestone 6 is reached:** the goal was more than 80% of 200 matches. The trained team also leads by more than a scripted team in the same place does (27.6 +-1.1 points against 16.7 +-0.9). The difference in wins alone, 94% against 91%, could be chance.

**Cargo sharing.** Partners run the same policy and see the same balls, so they often went for the same one, collided and got stuck. `CargoClaims` gives each loose ball to the nearest partner with room for it and hides it from the others. This is a hand-written rule, not something they learned.

| Level in the game | Points without | Points with | Robot-seconds stuck on a partner |
|---|---|---|---|
| Rookie | 20.8 | 24.3 (+3.5 +-1.7) | 8.9 to 3.2 |
| Regional | 76.3 | 89.3 (+13.0 +-2.6) | 21.9 to 0.3 |
| Championship | 121.6 | 138.8 (+17.3 +-5.1) | 47.8 to 4.1 |
| `3v3_scripted2`, 6 million | 126.2 | 151.9 (+25.7 +-4.6) | 40.6 to 1.0 |
| `3v3_5`, 12 million | 174.6 | 185.6 (+10.9 +-3.5) | 11.8 to 0.6 |

The cost: Rookie and Regional robots follow balls into the opponents' hangar more often, which gives away 8 to 12 more points a match.

**Where points are still lost**, for `3v3_5` at 12 million steps with sharing:
- **Hanging.** About 11 points a match instead of 33. Most robots never go to their hangar. See below.
- **Accuracy.** 86% on their own cargo instead of 96%. A tenth of their shots go more than 0.5 m wide and cause 58% of the misses. Holding those back raised accuracy but not clearly the lead (+1 to +2, +-3), so it is not used.

**Teaching them to hang did not work.** Two runs continued from the final robots, with extra practice and rewards that were to fade out. Changes are against the final robots in the same 64 full matches, without any help:

| Run, after 1 million steps | Hang points | Cargo points | Lead over the scripts | Won |
|---|---|---|---|---|
| `3v3_5`, final robots | 11.2 | 179.4 | 24.6 | 57.5 of 64 |
| `3v3_6`: 60% of matches start late, hang points count double | 8.7 (-2.5 +-1.8) | 179.7 | 24.7 | 58.5 of 64 |
| `3v3_7`: 90% start in the last 18 to 32 s, a third of the robots in their hangar, triple points | 16.3 (+5.1 +-2.1) | 160.2 (-19.1 +-3.3) | 12.5 (-12.2 +-3.2) | 47.5 of 64 |

- `3v3_7` also scored less before the last 30 seconds, so playing mostly endgames cost it ordinary skill. It might have recovered with whole matches, but that was not tried (your choice to stop).
- **What hanging is worth to these robots:** less than it first seemed. When the scripted climb took over just in time, hang points rose by 20 but cargo points fell by 13, because a climb takes 14 to 20 seconds. In the 200 final matches the lead over the scripts grew by 5.8 +-1.6 points and wins went from 188.5 to 193. That rule is not in the game (your choice).
- So skipping most hangs costs these robots some points, but not many.

**Milestone 7: the final robots beat their older versions.** `3v3_5` at 18 million, best move, no cargo sharing on either side, on new layouts:

| Against | Average lead | Won |
|---|---|---|
| `3v3_scripted2`, 6 million | +61.2 +-10.7 | 36 of 40 |
| `3v3_3`, 5 million | +44.7 +-6.7 | 36 of 40 |
| `3v3_5`, 9 million | +15.1 +-4.9 | 50 of 80 |

**The levels in the game**, each played as in the game, against the scripted robots in 64 new layouts (200 for Einstein in 3v3):

| Level | Generation | 3v3 points | 3v3 won | 1v1 points | 1v1 won |
|---|---|---|---|---|---|
| Rookie | `solo`, 2.25 million | 21 | 0% | 16 | 0% |
| Regional | `3v3_scripted2`, 1 million | 94 | 0% | 74 | 1% |
| Championship | `3v3_scripted2`, 4 million | 137 | 6% | 93 | 48% |
| Einstein | `3v3_5`, 18 million | 193 | 94% | 115 | 95% |

**What the final robots do:**
- **More scoring trips, fewer hangs:** 180 cargo and 11 hang points a match, against 147 and 33 for the scripts.
- **Taking opponents' cargo:** 14 balls a match against 3 for the scripts, most of them thrown away from the hub. The opponents score no less for it.
- **No clear defense or fixed roles.**
- **Lock-ups between trained teams:** without cargo sharing, a few matches got stuck in shoving, and one gave away 424 points in pinning fouls. With sharing on for both teams, as in the game, the most in 64 matches was 28.

### The defense robot

An optional robot, off by default, that replaces one robot of a team. The robots above are unchanged. Reward: minus every point the opponents gain (fouls included), plus a quarter of its own points.

| Run | What was tried | Result |
|---|---|---|
| `defense`, 1.5M steps | Start from Einstein, let it find out | Failed. Hardly ever touched an opponent |
| `defense2`, 2M steps | No credit for its own points, mostly 1v1 | Failed. Stopped scoring, still did not defend |
| `defense_copy` | Copy 256 recorded matches of Einstein with the scripted defense taking over within 5 m of a loaded opponent | Defends, but gives away 30 points a match in fouls |
| `defense3`, 2.5M steps | Train on from the copy, reminders of the examples fade out by 1M | Better in 1v1, but still 23 points a match for pinning in 3v3 |
| `defense4`, 1.5M steps | Same, with a rule that backs it away just before a pin is called | **Used in the game** |

New layouts, not used to choose it. "Without" is the same match with one more Einstein instead:

| | Own points, without / with | Opponents' points, without / with | Foul points given, without / with | Wins, without / with |
|---|---|---|---|---|
| 3v3 against Einstein, 128 matches | 225 / 193 | 222 / **205** | 4.7 / 5.2 | 73.5 / 41 |
| 3v3 against the scripts, 64 matches | 193 / 160 | 168 / **149** | 1.9 / 7.5 | 62 / 45 |
| 1v1 against Einstein, 64 matches | 108 / 44 | 113 / **63** | 0.2 / 1.1 | 28 / 4 |

- **It defends, but does not pay off:** it takes 17 to 19 points from the opponents in 3v3 and costs its own team about 32.
- **Not all learned:** the style began as a copy of the scripted defender, and letting go before a pin is a rule.
- **Repeat it:** the commands are at the top of `config/defense.yaml` and `config/defense2.yaml`. `training/defense_graph.py` draws `results/defense.html`.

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
| Self-play goes in circles or gets worse | It did, twice. Every few million steps, play fair matches against the scripts and old generations, watch accuracy as well as points, and go back to the best generation |
| The best generation only looks best by luck | Choose on one set of matches, then measure the finalists on new ones |
| A ball gets stuck | Rare. Seen twice in random test matches, 1.6 m up in the hangar. The second time it was lying on top of a robot hanging from the traversal rung. Not fixed, because that would change the physics the robots trained with |
| Robots farm fouls | Track points from fouls separately; check the referee logic |

## 7. Choices so far
1. **Human players:** left out (your choice).
2. **Robot specs:** generic, with no real robot to match (your choice).
3. **Shooter:** fixed forward (your choice).
4. **Climb times:** our guesses, in `Assets/Config/RobotSpec`. Slower climbs favor scoring; faster ones favor hanging.
5. **Intaking opponent cargo:** allowed, so robots can steal or relocate it, as in the real game.

## 8. The game

This section is about Rapid React. [Section 10](#10-crescendo) has what differs in Crescendo.

`Assets/Generated/Play.unity`, or the stand-alone program (Unity menu: FRC > Build Game, saved in `build/game`). The physics, rules and robots are exactly the ones used in training. Everything here only draws, plays sound or gives a robot commands.

| Part | What it does |
|---|---|
| Matches | 3v3 with two AI teammates, 1v1, solo practice, or watching the AI |
| Controls | Controller, or keyboard and mouse, listed on the Controls page. Hold to auto-aim; shots wait until the robot is lined up |
| Difficulty | Saved training generations, set in `config/difficulty.json`. The harder levels always play their best move. Trained partners share out loose cargo, and leave you the balls nearest your robot |
| Skill checks | Only for people. At random moments of a climb a needle goes around a ring in 1.15 s, and the button has to be pressed inside a zone of 16% of the turn. A miss slips back and costs about 1.5 s. The first 4.5% of the turn saves 0.5 s. AI robots climb without checks, so their results and difficulty stay as they were |
| Leaderboard | On the results screen: every robot's own cargo and hang points, best first. Points given away in fouls are shown, but not taken off |
| Defense robot | A switch per alliance in 3v3 and Watch the AI, and one for your 1v1 opponent. Off by default |
| Cameras | Behind the robot (pulls back when you drive toward it, so the floor behind you stays in view), driver station, broadcast. Steering while hanging circles the hangar. Walls in front of the camera fade to see-through |
| Display | Arcade sports style: glowing score pods with a tag per robot (balls held, or points for its rung), robot card, map, and a menu with your robot on a turning stage |
| Arena | High Definition Render Pipeline, live scoreboards, light show, sparks and confetti. About 2,900 people in the stands who sit, clap and jump up on their own, plus drivers, referees and field crew |
| Announcer | 401 recorded lines, chosen by what is happening, with the wordings heard longest ago first. Calls robots by team number, sometimes with their name, and leaves quiet stretches between key moments |
| Quality | Fast, Balanced, High, Ultra: 166, 152, 105 and 75 frames per second at 1080p on this PC, with training and test matches running at the same time |

- **Code:** `Assets/Show` holds everything visual and `Assets/Show/Play` the game itself. Nothing in `Assets/Scripts` depends on either, and training leaves them out.
- **Checking the physics:** every collider, mass and material was compared before and after the graphics work.
- **Art:** people from Microsoft Rocketbox (MIT), the Barlow Condensed font (OFL), and public-domain textures and sounds, all listed in `Assets/Art/Credits.md`. `art/people.py` prepares the people. The rest is made in code.
- **Measuring speed:** `"Rapid React.exe" -benchmark <folder>` writes the frame rate at each quality level, and `-pictures <folder>` saves a picture of every screen. Add `-game crescendo` for the other game.

## 9. Online multiplayer

One to six people on either alliance, in a 3v3, a 1v1, or a custom match with one to three robots on each side. AI robots fill the empty spots.

**Your choices:** friends join with a code, AI fills the gaps, names float above the robots people drive, Unity Relay makes the connection, and your own robot must react at once. You also accepted these: nobody sees their own name tag, there is no watching or chat, only the host picks the AI levels and starts matches, and friends get the game as a Windows zip.

### How it works

- **One player's game, the host's, runs the real match:** physics, AI, referee and score. The others send their commands, 50 a second, and get back the state of the whole field 25 times a second. People and AI already drove robots through the same `RobotCommand`, so training and the physics are unchanged.
- **Every other player has a full copy of the field that runs slightly ahead of the host,** just far enough that their commands arrive in time. That is why their own robot moves at once. When news from the host arrives, the copy goes back to that moment, takes over everything the host says, and plays forward again with the commands given since. Any difference is blended away over about a tenth of a second.
- **What only the host decides:** pickups, shots, goals, fouls and crashes. The others hear about each one once and in order, so sounds, effects and the announcer work for everyone.
- **Losing a player:** the AI takes the robot, after 3 seconds of silence or at once if they leave. Joining again with the same name gives it back. If the host leaves, the game ends for everyone.
- **Connection:** Unity Transport, through Unity Relay with a 6-character code. Hosting for the same network uses the host's address instead and needs no online service.
- **Custom sizes:** when the host changes a size, people stay on their alliance if there is room, earliest first, then move to the other one, then wait without a robot. The match cannot start while somebody waits. The 1v1 AI models are used only in a real 1v1. Uneven matches use the 3v3 models, which also trained on some 1v1, but how strong they are in uneven matches has not been measured.
- **Changed from the first plan:** no Netcode for GameObjects. On this Unity version it brings in Unity's whole Entities system, and its main feature, keeping separate objects in step, does not fit a field that has to be replayed as one.

| Code | What it does |
|---|---|
| `Assets/Online` | Connections, lobby, snapshots, the host's side and the copy's side. Nothing in `Assets/Scripts` depends on it |
| `Assets/Show/Play/PlayGame.Online.cs` | Menus, lobby page and the online match around it |
| `Assets/Show/Play/NameTags.cs` | Names above robots |

### Stages

| Stage | Done when | Result (2026-12-28) |
|---|---|---|
| 1. A shared match | A host and a second player agree on a whole match over a poor connection | Done. Every goal, shot, pickup, foul and final position agreed at 10, 50 and 100 ms each way with 2% of packets lost |
| 2. Real game | Lobby, name tags, AI takeover, countdown, results and rematch | Done |
| 3. Over the internet | Copies of the built game play through real join codes | Done with 2, 3, 4 and 6 copies on one PC through Unity Relay. **Not yet tried between two homes** |
| 4. Instant driving | Your own robot reacts at once with 100 ms of delay each way and lost packets | Done, see below. **No person has driven it online yet** |
| 5. Finish | Several copies play whole matches, tests pass, README and build are ready | Done, apart from putting a zip on GitHub, which is up to you |

### Measured

How far the picture had to be corrected when news from the host arrived, 25 times a second, over whole 3v3 matches:

| Delay each way | Your own robot: usually / 1 in 20 | Other robots: usually / 1 in 20 |
|---|---|---|
| 10 ms | 0.2 mm / 1 cm | 0.2 cm / 2 cm |
| 50 ms | 0.2 mm / 2 cm | 0.2 cm / 5 cm |
| 100 ms | 0.3 mm / 6 cm | 0.2 cm / 12 cm |

- **Your own robot** is nearly always right, and the larger corrections come from contact with others. **Other robots** are off more, because nobody can know what their drivers will do next. At first they were drawn at the guessed position, and the guesses being put right 25 times a second looked like stutter. Now they are drawn as they were at about the last news from the host, and catch up with the guess only within about 2 m of your robot, so that pushing still looks like contact.
- **Smoothness:** how far the other robots' speed on the screen is from its average around that moment, in the worst tenth of frames. With two copies of the built game over the internet service it fell from 2.4 to 1.0 m/s, and the host's own screen shows 0.9 to 1.0. A test now compares the two screens, also while ramming.
- **Data:** a snapshot is about 520 bytes at most. The host sends about 1.3 MB per player and match, so about 7 MB with five others.
- **Speed:** two copies on this PC at the Fast setting ran at about 100 frames a second each, and six at 33.

### Try it without other people

`"Rapid React.exe" -trial <folder> -as Ann -host internet -players 2` and a second copy with `-trial <folder> -as Bo -profile bo` play each other, driven by the script. Each writes a report and pictures. `OnlineTests`, `OnlineGameTests` and `LobbyTests` cover the rest, including lost connections, frozen games, leaving and coming back, and wrong codes.

### Limits

- **The host could cheat,** and has no delay. Fine among friends.
- **If the host leaves, the match is over.** Nobody else can take it over.
- **Anyone who types the name of a player who just left** gets that player's robot. The code keeps strangers out, but names are not checked.
- **The Unity project ID is in the repository,** because builds need it to use Relay. It is not a password, but copies built from this repository would use this project's Relay allowance.
- **Two old tests are sometimes unlucky.** Their matches are not seeded. `TheAnnouncerLeavesQuietStretches` also failed 1 of 4 runs on the code from before this work. `TeamMatchRunsFromTheCountdownToTheResults` failed once: another robot can lean on the climber for longer than the 8 seconds it allows. Repeating that climb 14 times each on the old and new code always worked.


## 10. Crescendo

The 2024 game, as a second game in the main menu and the online lobby.

**Your choices:** every mode including online, simple arcade rules, one new robot for everyone, skill checks on the chains too, and scripted AI robots only.

### Rules here, and what was left out

| | Here | The real game |
|---|---|---|
| Speaker | 2 points, 5 while loud | The same |
| Amp | 1 point. The second note turns the speaker up by itself, for 10 s or 4 notes | A person presses a button |
| Chains | 3 points for each robot hanging | The same, plus points for sharing a chain (harmony) and for a spotlight |
| Notes | 15, one per robot. Scored notes come out of the source of the alliance that scored them, and only that alliance may pick them up there | People hand out about 50 notes. Anybody may take one that lies on the floor |
| Left out | | Autonomous, fouls, the trap, coopertition, human players |

Field sizes come from the 2024 game manual. Robot numbers are guesses again, in `Assets/Config/CrescendoRobotSpec`: *(assumed)* a 13 m/s shot, a chain climb of 3.5 s once lined up, and a robot low enough to drive under the stage.

### How it works

- **The same match code runs both games.** `Field`, `Robot`, `Climber`, `Match` and the online code ask what differs from three things: where notes and cargo go (`Goals`: `Hub` or `CrescendoGoals`), where robots climb (`ClimbSite`: `Hangar` or `ChainStage`), and what they carry (`Cargo` or `Note`). Rapid React takes the same steps with the same numbers as before.
- **Each game has its own scenes,** `Match` and `Play`, or `Crescendo Match` and `Crescendo Play`. Changing the game in the menu loads the other one. Everything a player reads about a game is in `GameWords`.
- **Notes** fly as flat discs and lie flat on the floor. A note belongs to nobody until a robot picks it up, except that one from a source is kept for that alliance until one of its robots has had it (`Cargo.KeptFor`). A source keeps two notes ready on the floor and hands out more to robots that come for them. An alliance that is running out of notes gets some of the other's.
- **Scripted robots** (`CrescendoDriver`) take the nearest note they may have, from the floor or their source, and shoot from a good spot. They go to the amp when the detour is short and partners can use the loud speaker, never more robots than it takes. They leave for a chain in time to climb it.
- **Online:** snapshots also carry both amps' notes and times, and whom each note is kept for. The host's lobby choice moves everybody to the right scene. Copies from before this do not connect, and are told why.
- **Nothing was trained for it.** The trained robots only know Rapid React's field. Training would need new observations, since the hub, cargo colors and hangar rungs are built into them.

| Code | What it does |
|---|---|
| `Assets/Scripts` | `CrescendoGoals`, `ChainStage`, `Note` and `CrescendoDriver`: the rules, the chains, the notes and the script |
| `Assets/Editor/SceneBuilder.Crescendo.cs`, `NoteRobotBuilder.cs` | Build the field and the robot |
| `Assets/Show/NoteHandling.cs`, `ChainLook.cs`, `SpeakerLights.cs` | Moving robot parts, chains that sag under a robot, and lights that show a loud speaker |
| `Assets/Art/Announcer/Crescendo` | 105 more recorded lines. The rest are shared with Rapid React |

### Measured

| What | Result (2026-12-29) |
|---|---|
| Whole 3v3 matches of the script against itself | 8 of 8 ended with all six robots on the chains. 84 to 160 points a side, and no robot was stuck for more than 2.0 s |
| Trips across the middle of the field | 26 for each robot in a match of three scorers a side |
| One robot alone | 46 to 48 points from notes, and it climbed every time |
| Shots at the speaker | All went in up to 3.2 m away, 77% from 4.2 m and 40% from 5.5 m |
| Climbing from beside the stage | At most 4.4 s |
| Online, 10 ms each way | Your own robot corrected 0.2 mm usually and 8 mm 1 time in 20, others 2 and 21 mm |
| Online, 80 ms each way | Your own robot 0.2 and 30 mm, others 2 and 39 mm |
| Two copies of the built game through Unity Relay | Both saw the same scores in two matches, at about 80 frames a second each |
| Frame rate at 1080p on this PC: Fast, Balanced, High, Ultra | 161, 130, 96 and 66 a second, with nothing else running |

**Making robots cross the field.** At first anybody could take any note. An alliance's source is at the other end, right beside the opponents' speaker, so 86% of all pickups were notes meant for the other side, and a robot crossed the middle only 5 times a match. Keeping those notes for their alliance made it 22 times. Handing notes out only to robots that are there worked as well, but opponents still got 6% of them and there was less to see on the floor.

That put everybody on the same straight line between source and speaker, where robots met head-on. Now they keep right, 2.2 m from the middle of the field, and go around the other alliance's stage in the last 16 seconds. That halved the time robots spend held up, from about 120 to 58 robot seconds a match, and brought 135 points a side instead of 113. In 144 endgames and 32 whole matches, 991 of 992 robots that should climb did, and the longest anybody was stuck was 3.5 s.

**Not getting in each other's way.** A robot on a chain, or lining up for one, blocks the way under its stage. At first a partner could end up pushing against it for up to 17 s, which a person would have noticed most. Now the scripted robots plan their way around it and step aside for whoever is lining up. Among partners, the one stuck for longest goes first, and a robot that is wedged in backs out the way it came. In 135 replays of a match where a robot parks at a chain and climbs as early as allowed, the longest anybody was stuck was 3.4 s, and usually it is 1 to 2 s.

**Not tried yet:** a person driving Crescendo with a controller, and a match between two homes.
