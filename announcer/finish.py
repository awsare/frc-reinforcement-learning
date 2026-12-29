"""Picks the best take of each line, cleans it up and puts it in the game.

    python finish.py <takes> <scores.tsv from check.ps1> <Assets/Art/Announcer> [--retake list.txt] [--game crescendo]

Trims silence, evens out loudness and saves small OGG files plus lines.json, which SceneBuilder reads.
Lines that no take got right are written to the retake list for record.py --list.
"""
import argparse
import json
import pathlib
import re

import numpy as np
import soundfile as sf

from lines import all_lines

LOUDNESS = 0.16      # average level of the loud parts of a line
GOOD = 0.80          # recognizer confidence that needs no retake


def level(x, rate, step=0.01):
    n = int(rate * step)
    x = x[: len(x) // n * n].reshape(-1, n)
    return np.sqrt((x ** 2).mean(1))


def trim(x, rate):
    e = level(x, rate)
    loud = np.flatnonzero(e > max(0.012, 0.05 * e.max()))
    n = int(rate * 0.01)
    a, b = max(0, loud[0] * n - int(0.03 * rate)), min(len(x), loud[-1] * n + int(0.14 * rate))
    x = x[a:b].copy()
    fade = int(0.05 * rate)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def even_out(x, rate):
    e = level(x, rate)
    x = x * (LOUDNESS / np.sqrt((e[e > 0.3 * e.max()] ** 2).mean()))
    return np.tanh(x * 1.1) / 1.1  # rounds off the highest peaks


def spread(x, rate, words, gap):
    """Splits a countdown at its quietest points and puts the words an even time apart."""
    e = np.convolve(level(x, rate), np.ones(5) / 5, "same")
    n, cuts, busy = int(rate * 0.01), [], e.copy()
    edge = int(0.12 / 0.01)
    busy[:edge] = busy[-edge:] = 9
    for _ in range(words - 1):
        c = int(busy.argmin())
        cuts.append(c)
        busy[max(0, c - 28): c + 28] = 9  # words are at least this far apart
    parts = [trim(p, rate) for p in np.split(x, [c * n for c in sorted(cuts)])]
    out, beats = np.zeros(int(rate * (gap * (words - 1) + len(parts[-1]) / rate + 0.05))), []
    for i, p in enumerate(parts):
        at = int(i * gap * rate)
        p = p[: int(gap * rate)] if i < words - 1 else p
        out[at: at + len(p)] += p
        beats.append(round(i * gap + 0.03, 3))
    return out, beats


a = argparse.ArgumentParser()
a.add_argument("takes", type=pathlib.Path)
a.add_argument("scores", type=pathlib.Path)
a.add_argument("out", type=pathlib.Path)
a.add_argument("--retake", type=pathlib.Path)
a.add_argument("--game", default="rapid react")
a = a.parse_args()

takes = {}
for row in a.scores.read_text(encoding="utf-8-sig").splitlines():
    name, confidence, verdict = row.split("\t")[:3]
    line, take = re.match(r"(.*)~(\d+)\.wav", name).groups()
    x, rate = sf.read(a.takes / name)
    takes.setdefault(line, []).append((float(confidence) if verdict == "match" else 0.0, int(take), trim(x, rate), rate))

a.out.mkdir(parents=True, exist_ok=True)
for old in a.out.glob("*.ogg"):
    old.unlink()
entries, again, missing = [], [], []
for line, key, heat, text, show in all_lines(a.game):
    options = []
    for confidence, take, x, rate in takes.get(line, []):
        pace = len(text) / (len(x) / rate)  # letters per second; far off means mumbling or added sounds
        options.append((confidence - (0.3 if not 8 <= pace <= 26 and key != "countdown" else 0), take, x, rate))
    best = max(options, default=None, key=lambda o: o[0])
    if best is None or best[0] < GOOD:
        again.append(line)
    if best is None or best[0] < 0.45:
        missing.append(line)  # better silent than garbled: this line is left out
        continue
    x, rate, beats = even_out(best[2], best[3]), best[3], []
    if key == "countdown":
        x, beats = spread(x, rate, 4, 0.85)
    file = re.sub(r"[^a-z0-9]+", "-", line.lower()).strip("-")
    sf.write(a.out / f"{file}.ogg", x.astype(np.float32), rate, format="OGG", subtype="VORBIS")
    entries.append({"file": file, "key": key, "text": show, "like": f"{key.rsplit('.', 1)[0]} {line.rsplit(' ', 1)[1]}", "beats": beats})
(a.out / "lines.json").write_text(json.dumps({"lines": entries}, indent=1), encoding="utf-8")
if a.retake:
    a.retake.write_text("\n".join(again), encoding="utf-8")
seconds = sum(sf.info(a.out / f"{e['file']}.ogg").duration for e in entries)
print(f"{len(entries)} lines, {seconds / 60:.1f} minutes. {len(again)} worth another take, {len(missing)} left out: {', '.join(missing[:12])}")
