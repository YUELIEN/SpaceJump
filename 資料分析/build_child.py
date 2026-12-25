# Builds one page for one child, for the child's parents or teacher: only that child's own runs are in it.
# Usage: python -I build_child.py <data folder> <output folder> [child]
#   child is station-number as in the big page's table, e.g. ab12cd-03. Without it, a page is written for every child.
# Runs played with the keyboard are left out. Nothing is fetched from the network.
import io, json, os, sys
import pandas as pd

folder, out = sys.argv[1].rstrip("/\\"), sys.argv[2].rstrip("/\\")
only = sys.argv[3] if len(sys.argv) > 3 else None
runs = pd.read_csv(folder + "/runs.csv")
simulated = bool((runs["version"].astype(str) == "SIMULATED").any())
runs = runs[runs["input"] != "keyboard"].copy()
runs["kid"] = runs["station"].astype(str) + "-" + runs["player"].astype(str).str.zfill(2)
runs = runs.sort_values("date")

def num(v, least):
    return None if pd.isna(v) or float(v) < least else float(v)

template = io.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "child_template.html"), encoding="utf-8").read()
os.makedirs(out, exist_ok=True)
written = 0
for kid, mine in runs.groupby("kid"):
    if only and kid != only:
        continue
    data = {
        "simulated": simulated, "number": kid.split("-")[-1],
        "runs": [{
            "date": r.date, "level": r.level, "finished": int(r.finished), "jumps": int(r.jumps), "stars": int(r.stars), "score": int(r.score),
            "pace": num(r.pace_per_min, 1), "steady": num(r.steadiness, 0), "longest": int(r.longest_run), "breaks": int(r.breaks),
            "tries": [int(r.jump_tries), int(r.stop_tries), int(r.run_tries), int(r.sprint_tries), int(r.rhythm_tries)],
            "wins": [int(r.jump_ok), int(r.stop_ok), int(r.run_ok), int(r.sprint_ok), int(r.rhythm_ok)],
        } for r in mine.itertuples()],
    }
    page = template.replace("/*DATA*/null", json.dumps(data, ensure_ascii=False, separators=(",", ":")))
    io.open(f"{out}/{kid}.html", "w", encoding="utf-8", newline="\n").write(page)
    written += 1
print(f"{written} pages -> {out}")
