# Credits for people, textures, fonts and sounds

Everything in this table is CC0 (public domain). Names in the project differ from the originals because textures were
resized, recolored or combined.

| Files | Source |
|---|---|
| Carpet (Carpet012); Cloth (Fabric061); cargo felt (Fabric084); Brushed (Metal009); Powder (Metal027); Rubber (Rubber004); Plate (DiamondPlate008C); Floor (Concrete048); Plastic (Plastic010); Clear (Fingerprints002) | ambientCG, https://ambientcg.com |
| Sky/circus_arena_2k.hdr | Poly Haven, https://polyhaven.com/a/circus_arena |
| Applause | https://opengameart.org/content/applause-in-a-large-hall-or-church |
| Crowd | https://opengameart.org/content/crowd-shoutingspeaking-ambience |
| Menu move, Menu select, Menu back, Points, Foul | Kenney, https://opengameart.org/content/interface-sounds |
| Hit, Bumper, Latch, Clunk, Shoot, Ball | Kenney, https://opengameart.org/node/21999 |

Drawn for this project: cargo seams, punched tube, numbers, ribbon boards, banners, also those for Crescendo. The motor
sounds, horns and buzzers are generated in code (`Assets/Show/Synth.cs`).

## People
The people in `People/` are from [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox),
Copyright (c) 2020 Microsoft, under the MIT license in `People/Microsoft Rocketbox license.md`. Their
textures were made smaller, and some shirts were recolored for the alliances and the referees.
`art/people.py` does this and says which files to download.

## Font
[Barlow Condensed](https://github.com/jpt/barlow), Copyright 2017 The Barlow Project Authors, under the SIL
Open Font License in `Fonts/Barlow Condensed license.txt`.

## Announcer
All lines were written for this game and recorded on this computer with
[Chatterbox](https://github.com/resemble-ai/chatterbox) by Resemble AI (MIT license), using its
built-in voice. It is a computer voice, not a recording of a person. The scripts are in `announcer/`.
To change or add lines, edit `lines.py`, run `record.py`, `check.ps1` and `finish.py`, then rebuild the scene. Add `--game crescendo` to
`record.py` and `finish.py` for the lines only that game has.
