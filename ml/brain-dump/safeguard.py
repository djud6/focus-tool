"""Checks that run on the model's tasks before the user sees them (PREREG-2.md, revised after v2-dev).

  S1  withhold a task whose source quote is not in the dump              (from the start)
  S2  flag a task when a cancel word follows its quote in the same sentence (was: same or next sentence)
  S3  drop a deadline unless its words are in the dump, in the same sentence as the task's quote   (added)

Flagged tasks are shown unticked with the reason; the user decides. Scoring counts the ticked ones only.

Usage: python safeguard.py runs/v2-dev-nosafe.json --ref-data data/dev.json   # rewrites runs/v2-dev.json
"""
import argparse
import datetime as dt
import json
import pathlib
import re

import dates
from score import find_span, norm

SAFEGUARD_VERSION = "s2"
CANCEL = re.compile(r"(?<!dont )(?<!don't )\b(forget (?:it|that|about)|scratch that|never ?mind|nah|not happening|"
                    r"skip|isnt realistic|isn't realistic|can wait|actually no)\b")


def sentence_bounds(text, pos):
    start = max(text.rfind(c, 0, pos) for c in ".!?\n") + 1
    ends = [i for i in (text.find(c, pos) for c in ".!?\n") if i >= 0]
    return start, min(ends) if ends else len(text)


def safeguard(text, tasks, ref):
    """Split tasks into (shown ticked, shown unticked with a reason, withheld with a reason)."""
    ntext = norm(text)
    keep, flagged, withheld = [], [], []
    for t in tasks:
        span = find_span(ntext, t.get("source_quote", ""))
        if span is None:
            withheld.append({**t, "reason": "S1: source quote not found in the dump"})
            continue
        s0, s1 = sentence_bounds(ntext, span[0])
        t = dict(t)
        when = norm(t.get("when") or "")
        if when:
            if when not in ntext[s0:max(s1, span[1])]:
                t["deadline"], t["note"] = None, f"S3: deadline words '{t['when']}' are not next to this task"
            else:
                t["deadline"] = dates.resolve(when, ref)
        cue = CANCEL.search(ntext[span[1]:s1])
        if cue:
            flagged.append({**t, "reason": f"S2: possibly cancelled, '{cue.group(1)}' follows it"})
            continue
        keep.append(t)
    return keep, flagged, withheld


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("nosafe_run")
    ap.add_argument("--ref-data", required=True)
    args = ap.parse_args()
    src = pathlib.Path(args.nosafe_run)
    run = json.loads(src.read_text(encoding="utf-8"))
    cases = {c["id"]: c for c in json.loads(pathlib.Path(args.ref_data).read_text(encoding="utf-8"))}
    for r in run["results"]:
        if r.get("model_tasks") is None:
            continue
        case = cases[r["id"]]
        keep, flagged, withheld = safeguard(case["text"], r["model_tasks"], dt.date.fromisoformat(case["ref"]))
        r.update(parsed={"tasks": keep}, flagged=flagged, withheld=withheld)
    name = run["meta"]["name"].removesuffix("-nosafe")
    run["meta"] = {**run["meta"], "name": name, "safeguard": SAFEGUARD_VERSION}
    out = src.with_name(f"{name}.json")
    out.write_text(json.dumps(run, indent=1), encoding="utf-8")
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
