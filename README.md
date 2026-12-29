# FRC Reinforcement Learning: Rapid React

Robots that taught themselves to play the 2022 FIRST Robotics Competition game, *Rapid React*, three against three. They learn by playing matches in a physics simulation built in Unity, and you can play with or against them in the included game, alone or online with friends.

![Six Einstein robots, the best trained level, scoring in a 3v3 match](docs/images/einstein-scoring.webp)

*Six robots at the best trained level, Einstein, playing each other. Ten seconds at normal speed.*

The game also has the 2024 competition, [*Crescendo*](#crescendo), with hand-written robots instead of trained ones.

This is an unofficial fan project. It is not affiliated with or endorsed by FIRST®. FIRST®, the FIRST® Robotics Competition, *Rapid React* and *Crescendo* belong to their owners.

**Contents:** [AI use](#ai-use-disclaimer) · [Summary](#simulation-summary) · [Screenshots](#screenshots) · [Simulation and training](#simulation-and-training-details) · [Findings and decisions](#findings-and-decisions) · [Run the game](#run-the-game) · [Credits](#credits)

## AI use disclaimer

This project was made with heavy use of generative AI.

- **Code and writing:** Claude (Anthropic), working through Claude Code, wrote the simulation, game, training setup, tests, scripts and documentation, including this README. It also ran the training and the test matches.
- **Direction:** a person set the goals, made the main design choices, played the game and asked for changes. [Decisions](#decisions-made) lists who chose what.
- **Announcer:** a computer voice made with [Chatterbox](https://github.com/resemble-ai/chatterbox), using its built-in voice. It is not a recording of a person. The lines were written by Claude.
- **Robots:** the AI players are small neural networks trained from scratch in this simulation. They are not language models.
- **Checking:** automated tests cover the physics, rules and game, and results come from recorded matches. The code has not had a full human review, so check anything before relying on it.

## Simulation summary

Two alliances of three robots collect cargo (balls), shoot them into a central hub and can hang from their hangar in the last 30 seconds.

| | |
|---|---|
| **Match** | 2:15 of driver-controlled play. There is no autonomous period, so matches start from a random "just after auto" layout |
| **Robots** | Six identical swerve robots with an intake, room for two balls and a fixed shooter |
| **Scoring** | Upper hub 2, lower hub 1. Rungs: low 4, mid 6, high 10, traversal 15 |
| **Contact** | Robots push, block shots and defend. Launch pad, pinning and hangar fouls are called |
| **Learning** | Self-play reinforcement learning with Unity ML-Agents |

**Main result:** the final trained team won **94% of 200 matches** against a hand-written scripted team, on layouts not used to choose it. It averaged 193 points to 165. One hand-written rule, which stops teammates chasing the same ball, helps it do this.

## Screenshots

| | |
|---|---|
| ![Collecting](docs/images/collecting.jpg)<br>Collecting cargo near the hub, with a shot lined up | ![Scoring](docs/images/scoring.jpg)<br>Shooting between two opponents |
| ![Pushing](docs/images/pushing.jpg)<br>Robots pushing for position | ![Foul](docs/images/foul.jpg)<br>A launch pad foul, from the broadcast camera |
| ![Driver station](docs/images/driver-station.jpg)<br>The driver station camera | ![Climbing](docs/images/climbing.jpg)<br>Climbing with 14 seconds left |
| ![Hanging](docs/images/hanging.jpg)<br>Looking around the hangar during a climb | ![Main menu](docs/images/menu.jpg)<br>Main menu |

The match pictures show a trained team in blue against the scripted team in red.

## Simulation and training details

### Simulation

- **Field:** 16.46 x 8.23 m, with the hub, hangars, launch pads and terminals. Scored cargo returns to the field after 5 to 7 seconds. There are no human players.
- **Cargo:** 11 red and 11 blue balls. Their bounce is tested against the 2022 game manual.
- **Driving:** each robot is one rigid body whose pushing force is limited by tire grip, so equal robots stall head-on and a hit from the side moves you. Wheels are not simulated one by one. Robots cannot tip or break.
- **Shooting:** launch speed is calculated for the chosen goal, with random error that grows with distance and robot speed. There is no air drag.
- **Hanging:** the climb is automated. The robot decides whether, when and how high. Once off the floor, it cannot come back down. People also get skill checks on the way up, which AI robots do not.
- **Estimates:** robot weight (65 kg), grip, shooter accuracy and climb times are guesses, not measurements of a real robot. They affect which strategies pay off.

### Learning setup

| | |
|---|---|
| **Trainer** | MA-POCA from ML-Agents 1.1.0, with PyTorch 2.8.0 |
| **Sees** | The whole field: itself, the other robots, loose cargo, score and clock, from its own point of view |
| **Controls** | Drive, turn, intake, shoot high or low, eject, climb. 10 decisions a second, with physics at 50 Hz |
| **Policy** | One network shared by all robots on both alliances |
| **Final reward** | 60% team score difference and 40% the robot's own points, plus a win bonus worth 10 points. Fouls cost the robot that commits them in full |
| **Hardware** | One PC with an RTX 2070 Super, i7-10700K and 16 GB RAM. About 1,800 training steps a second in short speed tests |

### Training stages

| Stage | Steps used | What it added |
|---|---|---|
| One robot alone | 10 million | Collecting, aiming and shooting. Early bonuses faded to zero |
| 3v3 against scripts, with some 1v1 | 6 million | Opponents, contact and fouls |
| Self-play, first run | 5 million | Playing against its own older versions |
| Self-play, second run | 18 million | The final robots, called Einstein in the game |

![Points and wins against the scripted team as training went on](docs/images/training-results.png)

<details>
<summary>More training graphs</summary>

These come from practice matches, where the robots still try random moves, so scores are lower than in test matches.

![Practice results during training](docs/images/training-details.png)

</details>

### Difficulty levels

The levels are saved generations from training. Each played the scripted team on 64 new layouts, or 200 for Einstein in 3v3.

| Level | 3v3 points | 3v3 won | 1v1 won |
|---|---|---|---|
| Rookie | 21 | 0% | 0% |
| Regional | 94 | 0% | 1% |
| Championship | 137 | 6% | 48% |
| Einstein | 193 | 94% | 95% |

## Findings and decisions

### What the robots learned

- **Shoot more and accept misses.** Alone, the trained robot took about 78 shots a match against the script's 46. It scored 119 points to 105, with 76% accuracy against 98%.
- **Cycling beats hanging, for them.** Einstein averages 180 cargo and 11 hang points, against 147 and 33 for the scripted team. A climb takes 14 to 20 seconds that could be spent scoring. Making them leave in time added only about 6 points to their lead.
- **No clear defense or fixed roles appeared** from self-play. They do throw away about 14 of the opponents' balls a match, but the opponents score no less for it.
- **They beat their older versions:** 36 of 40 matches against the 3v3 stage before self-play, 36 of 40 against the first self-play run, and 50 of 80 against the halfway point of the last run.

### What did not work

- **Rewarding only the team.** Robots could not tell their own points from a teammate's and stopped improving. Rewarding each robot's own points first fixed that.
- **Large learning steps in self-play.** Points against the scripts fell from 116 to 98. A smaller learning rate held steady, and is the likely fix.
- **Teaching them to hang.** One extra run changed nothing clear. A harder one raised hang points but cost 19 cargo points a match, so both were dropped.

### Does defense pay off?

An optional defense robot was trained separately. Two tries at letting it discover defense failed, because it almost never made contact. It worked after first copying recorded examples of a hand-written defender.

| New layouts, against Einstein | Opponents' points | Own team's points | Wins |
|---|---|---|---|
| 3v3, three Einsteins | 222 | 225 | 73.5 of 128 |
| 3v3, two Einsteins and the defender | **205** | 193 | 41 of 128 |
| 1v1, Einstein | 113 | 108 | 28 of 64 |
| 1v1, the defender | **63** | 44 | 4 of 64 |

It really does hold opponents back, but it costs its own team more than it takes away. A tie counts as half a win.

<details>
<summary>Defense training graphs</summary>

![Defense robot during training](docs/images/defense-training.png)

</details>

### Decisions made

| Decision | Why | Chosen by |
|---|---|---|
| Unity and ML-Agents | Good visuals, built-in self-play, and easy to watch and play | Person |
| Identical swerve robots with fixed shooters | One policy learns from every robot, and robots must turn to aim | Person |
| Robots see the whole field | Easiest to train, and the goal was strategy rather than sensing | Person |
| Endgame added, no autonomous | Adds the choice between hanging and scoring | Person |
| No hanging rule in the game | Robots should make that choice themselves, even if it costs a few points | Person |
| Never reward defense for the main robots | If it appears, it is because it helps win | Claude |
| Ball-sharing rule | Teammates kept colliding over the same ball. The rule added 11 to 26 points to the stronger robots | Person spotted it, Claude wrote the rule |
| Defender backs off before a pin is called | Learning alone did not stop its pinning fouls | Claude |

### Limits

- The final robots come from one training line, not several repeats with different random seeds, so some of what they do could be chance.
- Results depend on the estimated robot numbers above. They do not show what would win at a real event.
- Rarely, a ball comes to rest on a robot hanging from the traversal rung and is out of play.

[PLAN.md](PLAN.md) has the full record, including every test result and failed run.

## Run the game

The built game is not in this repository, so you run it from Unity or build it once. Only Windows has been tested.

**You need**
- [Unity Hub](https://unity.com/download) with Unity **6000.7.1f1**
- A graphics card that can run Unity's High Definition Render Pipeline. An RTX 2070 Super runs High at about 105 frames a second at 1080p
- A controller, or a keyboard and mouse

**Play in Unity**
1. Clone this repository.
2. In Unity Hub, choose **Add > Add project from disk** and pick the `unity` folder. The first import takes a while.
3. Open `Assets/Generated/Play` and press **Play**.

**Build a program you can double-click**
1. In Unity, choose **FRC > Build Game**. The first build is slow.
2. Run `build/game/Rapid React.exe`.

If it stutters, lower **Graphics** in the settings.

### Crescendo

Change **Game** at the top of the main menu to play *Crescendo*, the 2024 game, in every mode, also online.

- **Notes:** robots carry one foam ring at a time, from the floor or from their source in the far corner. A note that comes out of a source has a glowing ring in blue or red, and only that alliance may pick it up.
- **Speaker and amp:** a note in the speaker is worth 2 points and one in the amp 1. Two notes in the amp turn the speaker up: for 10 seconds, or until four more notes go in, each is worth 5.
- **Stage:** in the last 30 seconds, robots can climb a chain for 3 points, with the same skill checks. Each stage has three chains.
- **Simpler than the real game:** there are no fouls, trap, spotlight, harmony or human players, and the speaker turns up by itself.
- **AI robots** follow a hand-written script here. There are no difficulty levels, and nothing was trained for this game.

| | |
|---|---|
| ![Notes with a blue ring next to three red robots](docs/images/crescendo-match.jpg)<br>Notes with a blue ring are only for blue. Red has to fetch its own at the other end | ![Climbing a chain](docs/images/crescendo-climb.jpg)<br>A skill check while climbing a chain |

### Play online

One to six people can play on either alliance, in a 3v3, a 1v1, or a custom match with one to three robots on each side, such as 2v1. AI robots take the empty spots. Robots that people drive have a name above them, and AI robots do not. You do not see your own name.

| | |
|---|---|
| ![An online match with names above two robots](docs/images/online-match.jpg)<br>Names show which robots are people | ![The online lobby with a join code](docs/images/online-lobby.jpg)<br>The lobby, with the code to share |

1. One player chooses **Play online > Host a game** and sends the code to the others.
2. They choose **Play online > Join a game** and type or paste it.
3. In the lobby, everyone picks a robot. The host sets the game, match type and AI levels, and starts. For uneven teams, set **Match** to *Custom* and choose the two team sizes.

- **Who should host:** whoever has the fastest computer, because it runs the whole match. The host also has no delay.
- **Everyone needs the same version of the game.** The game says so if they differ.
- **If someone leaves,** the AI drives their robot. They get it back by joining again with the same name and code. If the host leaves, the game ends for everyone.
- **On one network, without internet,** set **Host for** to *Same network*. The code is then the host's address, and Windows may ask the host to allow the game through its firewall.
- **The menu does not stop an online match.**
- **Tested so far** with up to six copies on one PC, playing through the real internet service. It has not been tried between different homes yet.

Internet codes use [Unity Relay](https://unity.com/products/relay), so players sign in without an account and do not see each other's addresses. If you build your own version, link it to your own Unity cloud project with Relay turned on (**Edit > Project Settings > Services**).

### Controls

| Action | Xbox | PlayStation | Keyboard and mouse |
|---|---|---|---|
| Drive, or look around while hanging | Left stick | Left stick | W A S D |
| Turn | Right stick | Right stick | Q / E |
| Collect cargo or a note (hold) | LT | L2 | Left Shift |
| Aim at the hub, speaker or amp (hold) | A | Cross | Right mouse |
| Shoot at the upper hub or speaker | RT | R2 | Left mouse |
| Shoot at the lower hub, or put a note in the amp | LB | L1 | F |
| Drop what you hold | RB | R1 | X |
| Climb in the hangar or at the stage, last 30 seconds (hold) | B | Circle | G |
| Hang from the low rung (hold, Rapid React only) | X | Square | B |
| Hit a skill check while climbing | RT | R2 | Space |
| Change camera | Y | Triangle | C |
| Pause | Menu | Options | Esc |

**Skill checks:** at random moments during a climb, a needle goes around a ring. Press the button while it is in the marked zone. The small gold part at the start of the zone speeds the climb up, and a miss makes the robot slip and lose about 1.5 seconds. AI robots climb without them.

### Watch the robots improve

Open `Assets/Generated/Match` and press **Play**. **1** changes who plays blue and **2** changes who plays red, from the scripted team through 20 generations in training order. Hold **Shift** to go back.

### Train your own

Training needs Python 3.10 and was only run on an NVIDIA card. From the repository folder in PowerShell:

```powershell
py -3.10 -m venv .venv
.venv\Scripts\python -m pip install torch==2.8.0 --index-url https://download.pytorch.org/whl/cu126
.venv\Scripts\python -m pip install -r requirements.txt
```

Then choose **FRC > Build Training Program** in Unity and start with one robot alone:

```powershell
.venv\Scripts\mlagents-learn config/solo.yaml --run-id solo
```

Later stages start from an earlier run's saved files, which are too big to include here. Their settings and notes are in `config/`.

## Credits

People from Microsoft Rocketbox (MIT), the Barlow Condensed font (SIL Open Font License), and public-domain textures and sounds from ambientCG, Poly Haven, Kenney and OpenGameArt. The full list is in [Credits.md](unity/Assets/Art/Credits.md).
