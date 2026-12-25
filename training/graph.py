"""Draws how a training run improved. Works while it is still training, too.

    python training/graph.py solo
    python training/graph.py solo --reference "Cargo points=90"    adds a line for the scripted robot

Writes progress.html (the graphs) and progress.csv (every number) into the run's results folder. After
training/report.py, also shows how each generation did in the same matches as the scripted robot.
"""
import argparse
import csv
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Logged name, title, unit, what it means
CHARTS = [
    ("Match against scripts/Win rate", "Win rate against the scripts", "%", "Three against three, in the fields kept for this"),
    ("Match against scripts/Total points", "Points against the scripts", "", "Three against three: cargo, hanging and fouls"),
    ("Match against scripts/Opponent points", "Points the scripts score", "", "Three against three. Lower means better defense"),
    ("Duel against scripts/Win rate", "Win rate one against one", "%", "Against a scripted robot"),
    ("Duel against scripts/Total points", "Points one against one", "", "Against a scripted robot"),
    ("Duel/Win rate", "Win rate one against one", "%", "Against a scripted robot"),
    ("Duel/Total points", "Points one against one", "", "Per robot, per match"),
    ("Match/Total points", "Total points", "", "Per alliance, per match: cargo, hanging and fouls"),
    ("Match/Win rate", "Win rate", "%", "Against the scripted robots"),
    ("Practice/Hang points", "Hang points in practice", "", "In matches that start with little time left"),
    ("Self-play/ELO", "Skill rating", "", "Elo against its own earlier generations"),
    ("Match/Cargo points", "Cargo points", "", "Per alliance, per match"),
    ("Match/Accuracy with own cargo", "Shooting accuracy", "%", "Shots with cargo of its own color that scored"),
    ("Match/Shooting accuracy", "Shooting accuracy, all shots", "%", "Also counts opponents' cargo thrown away as misses"),
    ("Match/Opponents' cargo thrown away", "Opponents' cargo thrown away", "", "Balls shot away from the hub per match"),
    ("Match/Aim error", "Aim error", "", "Metres off the middle of the hub, per shot. Lower is better"),
    ("Match/Cargo collected", "Cargo collected", "", "Own-color balls picked up per match"),
    ("Match/Hang points", "Hang points", "", "Per alliance, per match"),
    ("Match/Foul points given away", "Foul points given away", "", "Lower is better"),
    ("Match/Opponent points", "Opponent points", "", "Scored by the scripted robots"),
    ("Environment/Group Cumulative Reward", "Team reward", "", "What training maximizes. Stays near zero in self-play"),
]


def read(folder):
    from tensorboard.backend.event_processing.event_accumulator import EventAccumulator

    log = EventAccumulator(str(folder), size_guidance={"scalars": 0})
    log.Reload()
    return {tag: [(e.step, e.value) for e in log.Scalars(tag)] for tag in log.Tags()["scalars"]}


def smooth(points, around=5):
    """Averages every point with its neighbors. A win rate from only a few matches jumps between 0 and 100%."""
    return [(step, sum(v for _, v in points[max(0, i - around):i + around + 1]) / len(points[max(0, i - around):i + around + 1]))
            for i, (step, _) in enumerate(points)]


PAGE = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Training progress</title>
<style>
:root { color-scheme: light; --page:#f6f6f5; --surface:#ffffff; --ink:#191919; --soft:#666666; --grid:#e8e8e6; --line:#257de0; }
@media (prefers-color-scheme: dark) { :root { color-scheme: dark; --page:#111111; --surface:#191919; --ink:#efefef; --soft:#9c9c9c; --grid:#2c2c2c; --line:#338ced; } }
body { margin:0; padding:32px 24px; background:var(--page); color:var(--ink); font:15px/1.45 system-ui, "Segoe UI", sans-serif; }
main { max-width:1120px; margin:0 auto; }
h1 { font-size:24px; margin:0 0 4px; } .soft { color:var(--soft); }
#charts { display:grid; grid-template-columns:repeat(auto-fit, minmax(min(100%, 420px), 1fr)); gap:16px; margin:24px 0; }
figure { margin:0; padding:16px; background:var(--surface); border-radius:8px; position:relative; }
figcaption b { font-size:16px; } figcaption div { color:var(--soft); font-size:13px; }
svg { display:block; width:100%; height:auto; margin-top:8px; overflow:visible; } svg:focus-visible { outline:2px solid var(--line); outline-offset:4px; }
text { fill:var(--soft); font-size:12px; font-variant-numeric:tabular-nums; } text.end { fill:var(--ink); font-weight:600; font-size:13px; }
.tip { position:absolute; pointer-events:none; background:var(--surface); border:1px solid var(--grid); border-radius:6px; padding:6px 10px; font-size:13px; white-space:nowrap; box-shadow:0 2px 8px #0003; visibility:hidden; }
.tip b { font-size:15px; }
.scroll { overflow-x:auto; } table { border-collapse:collapse; font-variant-numeric:tabular-nums; font-size:13px; background:var(--surface); }
th, td { padding:6px 12px; text-align:right; border-bottom:1px solid var(--grid); white-space:nowrap; } summary { cursor:pointer; margin-bottom:12px; }
</style></head><body><main>
<h1 id="title"></h1><div class="soft" id="about"></div><div id="charts"></div>
<details><summary>All numbers</summary><div class="scroll"><table id="table"></table></div></details>
</main><script>
const data = /*DATA*/;
const make = (name, attrs, parent, text) => { const e = document.createElementNS("http://www.w3.org/2000/svg", name); for (const k in attrs) e.setAttribute(k, attrs[k]); if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const add = (name, parent, text) => { const e = document.createElement(name); if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const show = (v, unit) => unit === "%" ? (100 * v).toFixed(0) + "%" : Math.abs(v) >= 100 ? v.toFixed(0) : Math.abs(v) >= 10 ? v.toFixed(1) : v.toFixed(2);
const steps = s => s >= 1e6 ? +(s / 1e6).toFixed(2) + "M" : s >= 1e3 ? +(s / 1e3).toFixed(0) + "K" : String(s);
function ticks(low, high, count) {
  const raw = (high - low) / count, size = 10 ** Math.floor(Math.log10(raw)), step = [1, 2, 5, 10].map(m => m * size).find(s => s >= raw), out = [];
  for (let v = Math.ceil(low / step - 1e-9) * step; v <= high + step * 1e-6; v += step) out.push(+v.toPrecision(12));
  return out;
}
const tickLabel = (v, unit) => unit === "%" ? Math.round(100 * v) + "%" : String(+v.toFixed(2)).replace(/\\B(?=(\\d{3})+(?!\\d))/g, ",");
document.getElementById("title").textContent = "Training progress: " + data.run;
document.getElementById("about").textContent = steps(data.last) + " robot decisions of training, " + data.generations + " generations saved";
for (const c of data.charts) {
  const W = 460, H = 220, L = 44, R = 52, T = 14, B = 26, figure = add("figure", document.getElementById("charts")), caption = add("figcaption", figure);
  add("b", caption, c.title); add("div", caption, c.about);
  const ys = c.points.map(p => p[1]).concat(c.reference === null ? [] : [c.reference]);
  let low = c.fromZero ? Math.min(0, ...ys) : Math.min(...ys), high = Math.max(...ys);
  if (c.unit === "%") { low = 0; high = 1; }
  if (high - low < 1e-6) high = low + 1;
  if (c.unit !== "%") { const pad = (high - low) * 0.08; high += pad; if (!c.fromZero || low < 0) low -= pad; }
  const end = Math.max(...c.points.map(p => p[0])), x = s => L + (W - L - R) * s / end, y = v => T + (H - T - B) * (high - v) / (high - low);
  const svg = make("svg", { viewBox: `0 0 ${W} ${H}`, tabindex: 0, role: "img", "aria-label": `${c.title}: from ${show(c.points[0][1], c.unit)} to ${show(c.points.at(-1)[1], c.unit)}` }, figure);
  for (const v of ticks(low, high, 4)) { make("line", { x1: L, x2: W - R, y1: y(v), y2: y(v), stroke: "var(--grid)" }, svg); make("text", { x: L - 8, y: y(v) + 4, "text-anchor": "end" }, svg, tickLabel(v, c.unit)); }
  for (const s of ticks(0, end, 4)) make("text", { x: x(s), y: H - 6, "text-anchor": "middle" }, svg, steps(s));
  if (c.reference !== null) { make("line", { x1: L, x2: W - R, y1: y(c.reference), y2: y(c.reference), stroke: "var(--soft)", "stroke-width": 1.5, "stroke-dasharray": "6 4" }, svg); make("text", { x: L + 4, y: y(c.reference) - 6 }, svg, `Scripted ${show(c.reference, c.unit)}`); }
  make("polyline", { points: c.points.map(p => `${x(p[0])},${y(p[1])}`).join(" "), fill: "none", stroke: "var(--line)", "stroke-width": 2, "stroke-linejoin": "round", "stroke-linecap": "round" }, svg);
  const last = c.points.at(-1);
  make("circle", { cx: x(last[0]), cy: y(last[1]), r: 4, fill: "var(--line)", stroke: "var(--surface)", "stroke-width": 2, "paint-order": "stroke" }, svg);
  make("text", { x: x(last[0]) + 9, y: y(last[1]) + 4, class: "end" }, svg, show(last[1], c.unit));
  const hair = make("line", { y1: T, y2: H - B, stroke: "var(--soft)", visibility: "hidden" }, svg), dot = make("circle", { r: 4, fill: "var(--line)", stroke: "var(--surface)", "stroke-width": 2, visibility: "hidden" }, svg);
  const tip = add("div", figure); tip.className = "tip"; const value = add("b", tip), where = add("div", tip); where.className = "soft";
  let at = c.points.length - 1;
  const point = i => {
    at = Math.max(0, Math.min(c.points.length - 1, i)); const [s, v] = c.points[at];
    for (const [e, a] of [[hair, { x1: x(s), x2: x(s) }], [dot, { cx: x(s), cy: y(v) }]]) { for (const k in a) e.setAttribute(k, a[k]); e.setAttribute("visibility", "visible"); }
    value.textContent = show(v, c.unit); where.textContent = "after " + steps(s) + (c.reference === null ? "" : `, scripted ${show(c.reference, c.unit)}`);
    const box = svg.getBoundingClientRect(), home = figure.getBoundingClientRect(), px = box.left - home.left + x(s) * box.width / W;
    tip.style.left = Math.max(4, Math.min(home.width - tip.offsetWidth - 4, px + 12)) + "px"; tip.style.top = box.top - home.top + "px"; tip.style.visibility = "visible";
  };
  const hide = () => { hair.setAttribute("visibility", "hidden"); dot.setAttribute("visibility", "hidden"); tip.style.visibility = "hidden"; };
  svg.addEventListener("pointermove", e => { const box = svg.getBoundingClientRect(), s = ((e.clientX - box.left) * W / box.width - L) / (W - L - R) * end; let best = 0; c.points.forEach((p, i) => { if (Math.abs(p[0] - s) < Math.abs(c.points[best][0] - s)) best = i; }); point(best); });
  svg.addEventListener("pointerleave", hide); svg.addEventListener("blur", hide); svg.addEventListener("focus", () => point(at));
  svg.addEventListener("keydown", e => { if (e.key === "ArrowLeft") point(at - 1); if (e.key === "ArrowRight") point(at + 1); });
}
const table = document.getElementById("table"), head = add("tr", table); add("th", head, "Steps"); data.charts.forEach(c => add("th", head, c.title));
for (const s of [...new Set(data.charts.flatMap(c => c.points.map(p => p[0])))].sort((a, b) => a - b)) { const row = add("tr", table); add("td", row, s.toLocaleString("en-US")); data.charts.forEach(c => { const p = c.points.find(p => p[0] === s); add("td", row, p ? show(p[1], c.unit) : ""); }); }
if (data.charts.some(c => c.reference !== null)) { const row = add("tr", table); add("td", row, "Scripted"); data.charts.forEach(c => add("td", row, c.reference === null ? "" : show(c.reference, c.unit))); }
</script></body></html>
"""


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", help="the --run-id used for training")
    parser.add_argument("--reference", action="append", default=[], help='a scripted result to compare with, such as "Cargo points=90"')
    parser.add_argument("--results", type=Path, default=ROOT / "results")
    o = parser.parse_args()

    folder = o.results / o.run
    logged = read(folder / "Robot")
    if not logged:
        raise SystemExit(f"nothing logged yet in {folder / 'Robot'}")
    references = {name.strip(): float(value) for name, value in (r.split("=") for r in o.reference)}
    if "Self-play/ELO" in logged:  # then only the fields marked "against scripts" have scripted robots
        CHARTS = [(tag, *([f"{title} in self-play", unit, "Against its own earlier generations"] if tag.startswith("Duel/") or tag in ("Match/Win rate", "Match/Opponent points")
                          else [title, unit, about])) for tag, title, unit, about in CHARTS]
        if "Match against scripts/Win rate" in logged:
            CHARTS = [c for c in CHARTS if c[0] != "Self-play/ELO"]  # it also counts matches against the scripts, so it means little
    charts = [{"title": title, "unit": unit, "about": about + (". Averaged over neighboring points" if "Win rate" in title else ""),
               "points": smooth(logged[tag]) if "Win rate" in title else logged[tag], "reference": references.get(title),
               "fromZero": not tag.startswith(("Environment", "Self-play"))}
              for tag, title, unit, about in CHARTS if logged.get(tag)]
    if (folder / "generations.csv").exists():
        from report import averages

        scores = averages(folder / "generations.csv")
        script = scores.pop("scripted")
        same = "Every generation played the same matches"
        final = [("points", "Final score by generation", ""), ("won", "Matches won by generation", "%"),
                 ("cargo", "Cargo points by generation", ""), ("hang", "Hang points by generation", "")]
        if script["opponent"] == 0:
            del final[1]  # nobody to beat
        charts = [{"title": title, "unit": unit, "about": same, "reference": script[key], "fromZero": True,
                   "points": sorted((int(player.rsplit("_", 1)[1]), a[key]) for player, a in scores.items())}
                  for key, title, unit in final] + charts
    generations = sorted(int(p.stem.split("-")[1]) for p in (folder / "Robot").glob("Robot-*.onnx"))
    if len(generations) > 1 and generations[-1] - generations[-2] < 0.01 * generations[-1]:
        del generations[-2]  # the extra save when training ends
    last = max(points[-1][0] for points in logged.values())
    data = {"run": o.run, "last": last, "generations": len(generations), "charts": charts}
    (folder / "progress.html").write_text(PAGE.replace("/*DATA*/", json.dumps(data).replace("</", "<\\/")), encoding="utf-8")

    by_step = {}
    for tag, points in logged.items():
        for step, value in points:
            by_step.setdefault(step, {})[tag] = value
    with open(folder / "progress.csv", "w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, ["step", *sorted(logged)])
        writer.writeheader()
        writer.writerows({"step": step, **row} for step, row in sorted(by_step.items()))
    print(f"wrote {folder / 'progress.html'} and progress.csv")
