"""Records the announcer with Chatterbox (MIT license, https://github.com/resemble-ai/chatterbox), using its
built-in voice, not a copy of anyone's.

    python record.py <folder for raw takes> [--takes 2] [--only score,win] [--game crescendo]

Saves several takes of each line as WAV files. check.ps1 listens to them, then finish.py picks the best.
Takes that already exist are kept, so it can be stopped and started again.
"""
import argparse
import os
import pathlib
import time

os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("HF_HUB_OFFLINE", "1")
import numpy as np
import soundfile as sf
import torch
from chatterbox.tts import ChatterboxTTS

from lines import all_lines

p = argparse.ArgumentParser()
p.add_argument("folder", type=pathlib.Path)
p.add_argument("--takes", type=int, default=2)
p.add_argument("--only", default="")
p.add_argument("--list", type=pathlib.Path, help="file with line ids to record, one per row")
p.add_argument("--first", type=int, default=1, help="number of the first take")
p.add_argument("--game", default="rapid react")
a = p.parse_args()
a.folder.mkdir(parents=True, exist_ok=True)

lines = all_lines(a.game)
if a.only:
    lines = [l for l in lines if l[1].split(".")[0] in a.only.split(",")]
if a.list:
    wanted = set(a.list.read_text(encoding="utf-8").split("\n"))
    lines = [l for l in lines if l[0] in wanted]

voice = ChatterboxTTS.from_pretrained("cuda")
print(f"loaded, {torch.cuda.max_memory_allocated() / 1e9:.1f} GB", flush=True)
start, sound = time.time(), 0.0
for n, (name, key, heat, text, _) in enumerate(lines):
    for take in range(a.first, a.first + a.takes):
        path = a.folder / f"{name}~{take}.wav"
        if path.exists():
            continue
        torch.manual_seed(1000 * take + n)
        wave = voice.generate(text, exaggeration=0.45 + 0.45 * heat, cfg_weight=0.5 - 0.17 * heat, temperature=0.75)
        wave = wave.squeeze().cpu().numpy().astype(np.float32)
        sound += len(wave) / voice.sr
        sf.write(path, wave, voice.sr, subtype="PCM_16")
    if n % 20 == 0:
        print(f"{n + 1}/{len(lines)}  {time.time() - start:.0f} s, {sound:.0f} s of speech, {torch.cuda.max_memory_allocated() / 1e9:.1f} GB", flush=True)
print("recorded", flush=True)
