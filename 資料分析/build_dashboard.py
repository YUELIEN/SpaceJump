# Builds one self-contained web page from the game's data folder (runs.csv, events.csv, jumps.csv).
# Usage: python -I build_dashboard.py <data folder> <output html> [folder of the children's pages]
#   With the third argument (the output folder of build_child.py), each child in the page links to that child's own page.
# Runs played with the keyboard are left out. Nothing is fetched from the network.
import io, json, os, sys
import pandas as pd

folder, out = sys.argv[1].rstrip("/\\"), sys.argv[2]
runs = pd.read_csv(folder + "/runs.csv")
events = pd.read_csv(folder + "/events.csv")
jumps = pd.read_csv(folder + "/jumps.csv")

simulated = bool((runs["version"].astype(str) == "SIMULATED").any())
runs = runs[runs["input"] != "keyboard"].copy()
runs["kid"] = runs["station"].astype(str) + "-" + runs["player"].astype(str).str.zfill(2)
runs = runs.sort_values("date").reset_index(drop=True)
runs["nth"] = runs.groupby("kid").cumcount() + 1          # this child's 1st, 2nd, ... run
index = {run: i for i, run in enumerate(runs["run_id"])}

# The speed through a run: jumps a minute in each ten seconds, from the gaps between jumps.
BIN = 10
curves = {}
for run, g in jumps[jumps["run_id"].isin(index)].groupby("run_id"):
    t = g["time_s"].to_numpy()
    gaps, at = t[1:] - t[:-1], t[1:]
    curve = []
    for b in range(0, 16):
        inside = gaps[(at >= b * BIN) & (at < (b + 1) * BIN) & (gaps <= 1.0)]
        curve.append(round(60.0 / float(inside.mean()), 1) if len(inside) >= 4 else None)
    curves[run] = curve

def num(v):
    return None if pd.isna(v) else float(v)

data = {
    "simulated": simulated,
    "childDir": os.path.relpath(sys.argv[3], os.path.dirname(os.path.abspath(out))).replace("\\", "/") if len(sys.argv) > 3 else None,
    "runs": [{
        "kid": r.kid, "level": r.level, "date": r.date, "nth": int(r.nth), "finished": int(r.finished), "seconds": float(r.seconds),
        "jumps": int(r.jumps), "stars": int(r.stars), "pace": num(r.pace_per_min), "steady": num(r.steadiness),
        "longest": int(r.longest_run), "breaks": int(r.breaks), "fade": num(r.fade_percent) if r.fade_known else None,
        "curve": curves.get(r.run_id, []),
    } for r in runs.itertuples()],
    "events": [[index[e.run_id], e.type, e.skill, int(e.success)] for e in events.itertuples() if e.run_id in index and e.resolved == 1],
}

page = io.open(__file__.replace("build_dashboard.py", "dashboard_template.html"), encoding="utf-8").read()
page = page.replace("/*DATA*/null", json.dumps(data, ensure_ascii=False, separators=(",", ":")))
io.open(out, "w", encoding="utf-8", newline="\n").write(page)
print(f"{len(data['runs'])} runs, {len(data['events'])} events -> {out}")
