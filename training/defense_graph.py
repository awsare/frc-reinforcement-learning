"""Draws how the defense robot learned, over all its training runs, into results/defense.html.

    python training/defense_graph.py

The numbers come from practice matches against the final robots of 3v3_5, where the robot still tries random moves.
"""
import json
from pathlib import Path

from tensorboard.backend.event_processing.event_accumulator import EventAccumulator

RESULTS = Path(__file__).resolve().parent.parent / "results"
# line: (name, color, [(run, millions of steps before it, last step used)])
LINES = [("First two tries, no examples", "#9c9c9c", [("defense", 0, 9e9)]), (None, "#9c9c9c", [("defense2", 0, 9e9)]),
         ("After copying examples", "#257de0", [("defense3", 0, 2.51e6), ("defense4", 2.5, 9e9)])]
PANELS = [("Defense 1v1/Opponent points", "1v1: opponent's points", "lower is better"),
          ("Defense/Opponent points", "3v3: opponents' points", "lower is better"),
          ("Defense 1v1/Foul points given away", "1v1: points given away in fouls", "lower is better"),
          ("Defense/Foul points given away", "3v3: points given away in fouls", "lower is better"),
          ("Defense 1v1/Total points", "1v1: its own points", "higher is better"),
          ("Defense/Total points", "3v3: its team's points", "higher is better")]
BIN, RULE = 0.25, 2.5  # millions of steps per point; when the pinning rule was switched on


def read(run):
    got = {}
    for f in sorted((RESULTS / run / "Robot").glob("events*")):
        e = EventAccumulator(str(f), size_guidance={"scalars": 0})
        e.Reload()
        for tag in e.Tags()["scalars"]:
            if tag in [p[0] for p in PANELS]:
                for x in e.Scalars(tag):
                    got.setdefault(tag, {})[x.step] = x.value
    return got


runs = {run: read(run) for _, _, parts in LINES for run, _, _ in parts}
panels = []
for tag, title, hint in PANELS:
    lines = []
    for name, color, parts in LINES:
        bins = {}
        for run, before, last in parts:
            for step, value in runs[run].get(tag, {}).items():
                if step <= last:
                    bins.setdefault(int((before + step / 1e6 - 1e-6) / BIN), []).append(value)
        lines.append({"name": name or "Second try, no own points", "color": color, "points": [[round((b + 0.5) * BIN, 3), round(sum(v) / len(v), 1)] for b, v in sorted(bins.items())]})
    panels.append({"title": title, "hint": hint, "lines": lines})

page = """<!doctype html><meta charset="utf-8"><title>Defense robot training</title><style>
body{font:15px system-ui,Segoe UI,sans-serif;color:#0b0b0b;background:#fff;margin:28px auto;max-width:1080px}
h1{font-size:24px;margin:0 0 4px}p{color:#666;margin:0 0 14px;line-height:1.45}.key{display:flex;gap:22px;margin:0 0 10px;color:#2c2c2c}
.key i{display:inline-block;width:20px;height:3px;border-radius:2px;margin-right:7px;vertical-align:middle}
.all{display:grid;grid-template-columns:1fr 1fr;gap:20px 30px}h2{font-size:16px;margin:0}h2 span{font-weight:400;color:#666;font-size:13px;margin-left:8px}
text{font:12px system-ui,Segoe UI,sans-serif;fill:#666}#tip{position:fixed;display:none;background:#191919;color:#fff;padding:6px 10px;border-radius:6px;font-size:13px;pointer-events:none;white-space:pre}
table{border-collapse:collapse;font-size:13px;margin-top:10px}td,th{padding:3px 10px;text-align:right;border-bottom:1px solid #e8e8e6}</style>
<h1>How the defense robot is learning</h1><p>Practice matches against Einstein robots, averaged over every 250,000 steps. The robot still tries random moves here, so these are rougher than test matches. At the dashed line, a rule was added that makes it let go before a pinning foul.</p>
<div class="key"><span><i style="background:#9c9c9c"></i>First two tries, without examples</span><span><i style="background:#257de0"></i>After copying examples</span></div>
<div class="all" id="all"></div><details><summary>All numbers</summary><div id="tables"></div></details><div id="tip"></div><script>
const P=DATA,RULE=2.5,W=510,H=215,L=38,B=34,T=12,R=10,tip=document.getElementById('tip');
const maxX=Math.max(5,...P.flatMap(p=>p.lines.flatMap(l=>l.points.map(q=>q[0]))));
for(const p of P){const ys=p.lines.flatMap(l=>l.points.map(q=>q[1]));let lo=Math.min(...ys),hi=Math.max(...ys);const zero=p.title.includes('foul')||p.title.includes('1v1');
 const raw=(hi-(zero?0:lo))/4,step=[1,2,5,10,20,25,50].find(s=>s>=raw)||50;lo=zero?0:Math.floor(lo/step)*step;hi=Math.ceil(hi/step)*step;
 const x=v=>L+v/maxX*(W-L-R),y=v=>H-B-(v-lo)/(hi-lo)*(H-B-T);let s='';
 for(let v=lo;v<=hi;v+=step)s+=`<line x1=${L} x2=${W-R} y1=${y(v)} y2=${y(v)} stroke="#e8e8e6"/><text x=${L-6} y=${y(v)+4} text-anchor=end>${v}</text>`;
 for(let v=0;v<=maxX;v++)s+=`<text x=${x(v)} y=${H-B+17} text-anchor=middle>${v}</text>`;
 s+=`<text x=${(L+W-R)/2} y=${H-2} text-anchor=middle>million steps</text><line x1=${x(RULE)} x2=${x(RULE)} y1=${T} y2=${H-B} stroke="#666" stroke-dasharray="4 4"/>`;
 for(const l of p.lines){s+=`<path fill=none stroke="${l.color}" stroke-width=2 stroke-linejoin=round d="M${l.points.map(q=>x(q[0]).toFixed(1)+' '+y(q[1]).toFixed(1)).join('L')}"/>`;const e=l.points[l.points.length-1];s+=`<circle cx=${x(e[0])} cy=${y(e[1])} r=4 fill="${l.color}" stroke=#fff stroke-width=2 />`}
 s+=`<line class=c y1=${T} y2=${H-B} stroke=#9c9c9c visibility=hidden />`;const d=document.createElement('div');
 d.innerHTML=`<h2>${p.title}<span>${p.hint}</span></h2><svg viewBox="0 0 ${W} ${H}" width=100%>${s}</svg>`;all.append(d);const g=d.querySelector('svg'),c=d.querySelector('.c');
 g.onmousemove=e=>{const b=g.getBoundingClientRect(),v=((e.clientX-b.left)/b.width*W-L)/(W-L-R)*maxX,bin=(Math.floor(v/.25)+.5)*.25;const t=p.lines.map(l=>[l.name,l.points.find(q=>Math.abs(q[0]-bin)<.01)]).filter(q=>q[1]);if(!t.length)return g.onmouseleave();
  c.setAttribute('x1',x(bin));c.setAttribute('x2',x(bin));c.setAttribute('visibility','visible');tip.textContent=`${(bin-.125).toFixed(2)} to ${(bin+.125).toFixed(2)} million steps\\n`+t.map(q=>q[0]+': '+q[1][1]).join('\\n');tip.style.display='block';tip.style.left=Math.min(e.clientX+14,innerWidth-270)+'px';tip.style.top=e.clientY+14+'px'};
 g.onmouseleave=()=>{tip.style.display='none';c.setAttribute('visibility','hidden')};
 tables.innerHTML+=`<table><tr><th>${p.title}<th>`+p.lines.map(l=>l.name).join('<th>')+[...new Set(p.lines.flatMap(l=>l.points.map(q=>q[0])))].sort((a,b)=>a-b).map(v=>`<tr><td>${(v+.125).toFixed(2)}M<td>`+p.lines.map(l=>(l.points.find(q=>q[0]==v)||['',''])[1]).join('<td>')).join('')+'</table>'}
</script>""".replace("DATA", json.dumps(panels))
(RESULTS / "defense.html").write_text(page, encoding="utf-8")
for p in panels:
    print(p["title"], [q[1] for q in p["lines"][2]["points"]])
print("wrote", RESULTS / "defense.html")
