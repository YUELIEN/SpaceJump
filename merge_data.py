# Puts the data folders copied off several computers together into one folder that the page builders can read.
# Usage: python -I merge_data.py <output folder> <input folder> [<input folder> ...]
#   Each input folder is searched with everything under it, so one folder holding every computer's copy will do.
#   The same run copied twice (an older and a newer copy of one computer) is kept once.
#   Also read: the files the game writes beside a table when the table was open in a spreadsheet (runs_<run>.csv ...).
# The output folder's three tables are written afresh each time; the input folders are never changed.
import csv, glob, io, os, sys

TABLES = {"runs": ("run_id",), "events": ("run_id", "index"), "jumps": ("run_id", "n")}   # table: what names one row

if len(sys.argv) < 3:
    sys.exit("usage: python -I merge_data.py <output folder> <input folder> [<input folder> ...]")
out = os.path.abspath(sys.argv[1])
inputs = [os.path.abspath(p) for p in sys.argv[2:]]
for folder in inputs:
    if not os.path.isdir(folder):
        sys.exit(f"not a folder: {folder}")

def inside(path, folder):
    return os.path.commonpath([os.path.abspath(path), folder]) == folder

merged, problems, files_read = {}, [], 0
for table, key in TABLES.items():
    files = []
    for folder in inputs:
        for path in glob.glob(os.path.join(glob.escape(folder), "**", "*.csv"), recursive=True):
            name = os.path.basename(path)
            if (name == table + ".csv" or name.startswith(table + "_")) and not inside(path, out):
                files.append(path)
    header, rows, same, differ = [], {}, 0, 0
    for path in sorted(set(files)):
        with io.open(path, encoding="utf-8-sig", newline="") as f:
            reader = csv.DictReader(f)
            if not reader.fieldnames or any(k not in reader.fieldnames for k in key):
                problems.append(f"skipped, not a {table} table: {path}")
                continue
            files_read += 1
            for name in reader.fieldnames:              # a later version of the game may add columns
                if name not in header:
                    header.append(name)
            for row in reader:
                if None in row or any(v is None for v in row.values()):
                    problems.append(f"skipped a broken line in {path} (line {reader.line_num})")
                    continue
                k = tuple(row[c] for c in key)
                if k not in rows:
                    rows[k] = row
                elif rows[k] == row:
                    same += 1
                else:
                    differ += 1
                    if differ <= 5:
                        problems.append(f"{table}: {' '.join(k)} appears twice with different contents; the first one read is kept ({path})")
    merged[table] = (header, rows, same, differ)

runs = merged["runs"][1]
if not runs:
    sys.exit("no runs.csv found under the input folders")

# Rows of a run that has no row in runs.csv cannot be used by the pages: say so, and keep them anyway.
known = {k[0] for k in runs}
for table in ("events", "jumps"):
    stray = {k[0] for k in merged[table][1]} - known
    if stray:
        problems.append(f"{table}: {len(stray)} runs have rows here but no row in runs.csv, e.g. {sorted(stray)[0]}")
with_jumps = {k[0] for k in merged["jumps"][1]}
bare = [r["run_id"] for r in runs.values() if int(r.get("jumps") or 0) > 0 and r["run_id"] not in with_jumps]
if bare:
    problems.append(f"runs: {len(bare)} runs have jumps counted but no rows in jumps.csv, e.g. {bare[0]}")

os.makedirs(out, exist_ok=True)
for table, (header, rows, same, differ) in merged.items():
    order = sorted(rows, key=lambda k: (k[0], int(k[1]) if len(k) > 1 and k[1].isdigit() else 0))
    with io.open(os.path.join(out, table + ".csv"), "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=header, restval="", lineterminator="\n")
        writer.writeheader()
        for k in order:
            writer.writerow(rows[k])

stations = {}
for r in runs.values():
    s = stations.setdefault(r["station"], {"runs": 0, "players": set(), "first": r["date"], "last": r["date"], "keyboard": 0})
    s["runs"] += 1
    s["players"].add(r["player"])
    s["first"], s["last"] = min(s["first"], r["date"]), max(s["last"], r["date"])
    s["keyboard"] += r.get("input") == "keyboard"

print(f"read {files_read} files under {len(inputs)} folders -> {out}")
for table, (header, rows, same, differ) in merged.items():
    print(f"  {table}.csv  {len(rows)} rows  ({same} repeated rows left out" + (f", {differ} conflicting" if differ else "") + ")")
print(f"{len(stations)} computers, {sum(len(s['players']) for s in stations.values())} children:")
for name in sorted(stations):
    s = stations[name]
    print(f"  {name}  {len(s['players'])} children  {s['runs']} runs ({s['keyboard']} with the keyboard)  {s['first'][:10]} to {s['last'][:10]}")
for p in problems:
    print("! " + p)
