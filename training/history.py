"""Draws how the 3v3 robots improved over all the runs they came from, on one page.

    python training/history.py

Writes results/history.html. It needs the runs in generations.py's HISTORY and the match results that training/report.py wrote for them.
For the graphs of a single run use training/graph.py.
"""
import csv
import json
from pathlib import Path

from generations import HISTORY, ROOT
from graph import read, smooth

RESULTS = ROOT / "results"

# Run, how many of its steps the next stage was built on, name in the graphs. The first run had one robot alone.
STAGES = [(run, used, name) for (run, used, _), name in zip(HISTORY[1:], ("Against scripts", "Self-play 1", "Self-play 2"))]

# Logged name, title, unit, what it means
LOGGED = [
    ("Total points", "Points in practice", "", "3v3 against the scripts, still trying random moves"),
    ("Cargo points", "Cargo points", "", "Per match, in practice"),
    ("Shooting accuracy", "Shooting accuracy", "%", "All shots, also opponents' cargo thrown away"),
    ("Cargo collected", "Cargo collected", "", "Own balls picked up per match"),
    ("Hang points", "Hang points", "", "Per match. The scripts get about 33"),
    ("Foul points given away", "Foul points given away", "", "Per match. Lower is better"),
]


def fair_matches():
    """Full 3v3 matches against the scripts, always the best move: {(shares cargo, player): {seed: match}}."""
    found = {}
    for path in sorted(RESULTS.glob("3v3_*/generations_3v3x*best*.csv")):
        tags = path.stem.split("_")
        if {"shots", "hang", "against"} & set(tags) or tags[-1] not in ("best", "share"):
            continue
        with open(path, newline="", encoding="utf-8") as file:
            for row in csv.DictReader(file):
                found.setdefault((tags[-1] == "share", row["player"]), {})[row["seed"]] = {k: float(v) for k, v in row.items() if k not in ("player", "seed")}
    return found


def average(matches, key):
    value = {"points": lambda m: m["points"], "won": lambda m: (m["points"] > m["opponent"]) + 0.5 * (m["points"] == m["opponent"])}[key]
    return sum(value(m) for m in matches) / len(matches)


def main():
    before = {}
    total = 0
    for run, used, _ in STAGES:
        before[run] = (total, used)
        total += used

    fair = fair_matches()
    script = {**fair.pop((True, "scripted"), {}), **fair.pop((False, "scripted"), {})}
    charts = []
    for key, title, unit in (("points", "Points in fair matches", ""), ("won", "Matches won", "%")):
        series = []
        for shares, name in ((False, "Each for itself"), (True, "Sharing the balls")):
            points = []
            for (sharing, player), matches in fair.items():
                run, step = player.rsplit("_", 1)
                if sharing == shares and run in before and int(step) <= before[run][1] * 1.01:
                    points.append((before[run][0] + int(step), average(matches.values(), key), len(matches)))
            series.append({"name": name, "points": sorted(points), "dots": True})
        charts.append({"title": title, "unit": unit, "about": "3v3 against the scripts, always playing the best move", "series": series,
                       "reference": average(script.values(), key), "fromZero": True})

    logs = {run: read(RESULTS / run / "Robot") for run, _, _ in STAGES}
    for tag, title, unit, about in LOGGED:
        points = []
        for run, used, _ in STAGES:
            log = logs[run].get("Match against scripts/" + tag) or logs[run]["Match/" + tag]  # the first run has only scripted opponents
            points += [(before[run][0] + step, value) for step, value in smooth(log) if step <= used * 1.01]
        charts.append({"title": title, "unit": unit, "about": about, "series": [{"name": title, "points": points}], "reference": None, "fromZero": True})

    solo = read(RESULTS / "solo" / "Robot")
    first = {"title": "Before that: one robot alone", "unit": "", "about": "Points per match on an empty field, in practice", "reference": None, "fromZero": True,
             "series": [{"name": "Points", "points": smooth(solo["Match/Total points"])}], "stages": []}
    stages = [{"name": name, "from": before[run][0], "to": before[run][0] + used} for run, used, name in STAGES]
    data = {"charts": [{**c, "stages": stages} for c in charts] + [first],
            "about": f"{total / 1e6:.0f} million robot decisions in 3v3, after 10 million alone. The dashed line is the scripted team. Sharing the balls is a rule in the game, not something they learned."}
    (RESULTS / "history.html").write_text(PAGE.replace("/*DATA*/", json.dumps(data).replace("</", "<\\/")), encoding="utf-8")
    for c in charts[:2]:
        print(c["title"], "scripted", round(c["reference"], 3))
        for s in c["series"]:
            print("  ", s["name"], [(round(x / 1e6, 1), round(y, 2), n) for x, y, n in s["points"]])
    print(f"wrote {RESULTS / 'history.html'}")


PAGE = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Training history</title>
<style>
:root { color-scheme: light; --page:#f9f9f9; --surface:#ffffff; --ink:#191919; --soft:#666666; --grid:#e8e8e6; --s0:#257de0; --s1:#f47230; }
@media (prefers-color-scheme: dark) { :root { color-scheme: dark; --page:#0b0b0b; --surface:#191919; --ink:#efefef; --soft:#9c9c9c; --grid:#2c2c2c; --s0:#338ced; --s1:#e76624; } }
body { margin:0; padding:32px 24px; background:var(--page); color:var(--ink); font:15px/1.45 system-ui, "Segoe UI", sans-serif; }
main { max-width:1120px; margin:0 auto; } h1 { font-size:24px; margin:0 0 4px; } .soft { color:var(--soft); }
#charts { display:grid; grid-template-columns:repeat(auto-fit, minmax(min(100%, 420px), 1fr)); gap:16px; margin:24px 0; }
figure { margin:0; padding:16px; background:var(--surface); border-radius:8px; position:relative; }
figcaption b { font-size:16px; } figcaption div { color:var(--soft); font-size:13px; }
.legend { display:flex; gap:16px; font-size:13px; color:var(--soft); margin-top:4px; } .legend i { display:inline-block; width:14px; height:3px; border-radius:2px; margin-right:6px; vertical-align:middle; }
svg { display:block; width:100%; height:auto; margin-top:8px; overflow:visible; } svg:focus-visible { outline:2px solid var(--s0); outline-offset:4px; }
text { fill:var(--soft); font-size:12px; font-variant-numeric:tabular-nums; } text.end { fill:var(--ink); font-weight:600; font-size:13px; }
.tip { position:absolute; pointer-events:none; background:var(--surface); border:1px solid var(--grid); border-radius:6px; padding:6px 10px; font-size:13px; white-space:nowrap; box-shadow:0 2px 8px #0003; visibility:hidden; }
.scroll { overflow-x:auto; } table { border-collapse:collapse; font-variant-numeric:tabular-nums; font-size:13px; background:var(--surface); margin-bottom:24px; }
th, td { padding:6px 12px; text-align:right; border-bottom:1px solid var(--grid); white-space:nowrap; } summary { cursor:pointer; margin-bottom:12px; }
</style></head><body><main>
<h1>How the robots learned to play 3v3</h1><div class="soft" id="about"></div><div id="charts"></div>
<details><summary>Fair matches as a table</summary><div class="scroll" id="tables"></div></details>
</main><script>
const data = /*DATA*/;
const make = (name, attrs, parent, text) => { const e = document.createElementNS("http://www.w3.org/2000/svg", name); for (const k in attrs) e.setAttribute(k, attrs[k]); if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const add = (name, parent, text) => { const e = document.createElement(name); if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const show = (v, unit) => unit === "%" ? (100 * v).toFixed(0) + "%" : Math.abs(v) >= 100 ? v.toFixed(0) : v.toFixed(1);
const steps = s => s ? +(s / 1e6).toFixed(1) + "M" : "0";
function ticks(low, high, count) {
  const raw = (high - low) / count, size = 10 ** Math.floor(Math.log10(raw)), step = [1, 2, 5, 10].map(m => m * size).find(s => s >= raw), out = [];
  for (let v = Math.ceil(low / step - 1e-9) * step; v <= high + step * 1e-6; v += step) out.push(+v.toPrecision(12));
  return out;
}
document.getElementById("about").textContent = data.about;
for (const c of data.charts) {
  const W = 460, H = 230, L = 40, R = 48, T = 24, B = 26, figure = add("figure", document.getElementById("charts")), caption = add("figcaption", figure);
  add("b", caption, c.title); add("div", caption, c.about);
  const legend = add("div", caption); legend.className = "legend";
  if (c.series.length > 1) c.series.forEach((s, i) => { const e = add("span", legend), key = add("i", e); key.style.background = `var(--s${i})`; e.append(s.name); });
  const all = c.series.flatMap(s => s.points), high = c.unit === "%" ? 1 : Math.max(...all.map(p => p[1]), c.reference ?? 0) * 1.08;
  const end = Math.max(...all.map(p => p[0]), ...c.stages.map(s => s.to)), x = s => L + (W - L - R) * s / end, y = v => T + (H - T - B) * (high - v) / high;
  const svg = make("svg", { viewBox: `0 0 ${W} ${H}`, tabindex: 0, role: "img", "aria-label": c.title + ": " + c.series.map(s => `${s.name} from ${show(s.points[0][1], c.unit)} to ${show(s.points.at(-1)[1], c.unit)}`).join(", ") }, figure);
  for (const v of ticks(0, high, 4)) { make("line", { x1: L, x2: W - R, y1: y(v), y2: y(v), stroke: "var(--grid)" }, svg); make("text", { x: L - 8, y: y(v) + 4, "text-anchor": "end" }, svg, c.unit === "%" ? Math.round(100 * v) + "%" : v); }
  for (const s of ticks(0, end, 4)) make("text", { x: x(s), y: H - 6, "text-anchor": "middle" }, svg, steps(s));
  c.stages.forEach((s, i) => { if (i) make("line", { x1: x(s.from), x2: x(s.from), y1: 6, y2: H - B, stroke: "var(--soft)", "stroke-width": 1, opacity: .5 }, svg); make("text", { x: x(s.from) + 4, y: 14, style: "font-size:10.5px" }, svg, s.name); });
  if (c.reference !== null) { make("line", { x1: L, x2: W - R, y1: y(c.reference), y2: y(c.reference), stroke: "var(--soft)", "stroke-width": 1.5, "stroke-dasharray": "6 4" }, svg); make("text", { x: L + 4, y: y(c.reference) + 15 }, svg, `Scripted ${show(c.reference, c.unit)}`); }
  c.series.forEach((s, i) => {
    make("polyline", { points: s.points.map(p => `${x(p[0])},${y(p[1])}`).join(" "), fill: "none", stroke: `var(--s${i})`, "stroke-width": 2, "stroke-linejoin": "round", "stroke-linecap": "round" }, svg);
    for (const p of s.dots ? s.points : [s.points.at(-1)]) make("circle", { cx: x(p[0]), cy: y(p[1]), r: 4, fill: `var(--s${i})`, stroke: "var(--surface)", "stroke-width": 2 }, svg);
    const last = s.points.at(-1); make("text", { x: x(last[0]) + 9, y: y(last[1]) + (c.series.length > 1 && !i ? 14 : 4), class: "end" }, svg, show(last[1], c.unit));
  });
  const hair = make("line", { y1: T, y2: H - B, stroke: "var(--soft)", visibility: "hidden" }, svg), tip = add("div", figure); tip.className = "tip";
  const where = [...new Set(all.map(p => p[0]))].sort((a, b) => a - b); let at = where.length - 1;
  const point = i => {
    at = Math.max(0, Math.min(where.length - 1, i)); const s = where[at]; hair.setAttribute("x1", x(s)); hair.setAttribute("x2", x(s)); hair.setAttribute("visibility", "visible");
    tip.replaceChildren(); c.series.forEach(q => { const p = q.points.find(p => p[0] === s); if (p) { const row = add("div", tip); add("b", row, show(p[1], c.unit)); if (c.series.length > 1) row.append(" " + q.name.toLowerCase() + (p[2] ? `, ${p[2]} matches` : "")); } });
    add("div", tip, "after " + steps(s)).className = "soft";
    const box = svg.getBoundingClientRect(), home = figure.getBoundingClientRect(), px = box.left - home.left + x(s) * box.width / W;
    tip.style.left = Math.max(4, Math.min(home.width - tip.offsetWidth - 4, px + 12)) + "px"; tip.style.top = box.top - home.top + 24 + "px"; tip.style.visibility = "visible";
  };
  const hide = () => { hair.setAttribute("visibility", "hidden"); tip.style.visibility = "hidden"; };
  svg.addEventListener("pointermove", e => { const box = svg.getBoundingClientRect(), s = ((e.clientX - box.left) * W / box.width - L) / (W - L - R) * end; let best = 0; where.forEach((p, i) => { if (Math.abs(p - s) < Math.abs(where[best] - s)) best = i; }); point(best); });
  svg.addEventListener("pointerleave", hide); svg.addEventListener("blur", hide); svg.addEventListener("focus", () => point(at));
  svg.addEventListener("keydown", e => { if (e.key === "ArrowLeft") point(at - 1); if (e.key === "ArrowRight") point(at + 1); });
}
const table = add("table", document.getElementById("tables")), head = add("tr", table), pair = data.charts.slice(0, 2);
["Steps in 3v3", "Team play", "Matches", ...pair.map(c => c.title)].forEach(t => add("th", head, t));
pair[0].series.forEach((s, i) => s.points.forEach((p, j) => { const row = add("tr", table); [steps(p[0]), s.name, p[2], show(p[1], ""), show(pair[1].series[i].points[j][1], "%")].forEach(t => add("td", row, t)); }));
</script></body></html>
"""

if __name__ == "__main__":
    main()
