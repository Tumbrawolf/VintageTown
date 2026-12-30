"""Day by day figures for test towns: python tools/townstats.py town7 town8
Reads each run's logs: the food ledger (days of food for one person, by source), the fields and the larder."""
import collections, glob, os, re, sys

root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "testruns")
for name in sys.argv[1:]:
    run = os.path.join(root, name)
    files = sorted(glob.glob(os.path.join(run, "logs", "*.log")))
    live = os.path.join(run, "data", "Logs", "server-main.log")
    # The live log is copied into logs/ when a segment ends: don't count it twice
    if os.path.exists(live) and not (files and open(files[-1], errors="ignore").read() == open(live, errors="ignore").read()):
        files.append(live)
    ledger = collections.defaultdict(lambda: collections.defaultdict(float))
    fields, larder = {}, {}
    for path in files:
        for line in open(path, encoding="utf-8", errors="ignore"):
            if m := re.search(r"Soak\] ledger day (\d+): (.*)", line):
                for key, value in (part.split("=") for part in m[2].strip().split(", ")):
                    ledger[int(m[1])][key] += float(value)
            elif m := re.search(r"Soak\] fields day (\d+): (.*)", line):
                fields[int(m[1])] = m[2].strip()
            elif m := re.search(r"Soak\] larder day (\d+): (.*)", line):
                larder[int(m[1])] = m[2].strip()
    print(f"== {name}")
    for day in sorted(set(ledger) | set(larder)):
        sources = {k: v for k, v in ledger[day].items() if "." not in k}
        print(f"day {day}: " + ", ".join(f"{k} {v:.2f}" for k, v in sorted(sources.items())))
        if day in larder:
            print(f"  larder: {larder[day]}")
        if day in fields:
            print(f"  fields: {fields[day]}")
