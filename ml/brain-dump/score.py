"""Score a run against the gold test set.

Usage:
  python score.py --check-data            # validate data/test.json
  python score.py runs/stock-q4.json      # score a run; writes runs/<name>.score.json and .report.md
"""
import argparse
import difflib
import json
import math
import pathlib
import re
import statistics
import sys

HERE = pathlib.Path(__file__).parent
STOP = set("a an the to for of and or on in at by my me i it is be do get with from about".split())


def norm(s):
    return re.sub(r"\s+", " ", s.lower()).strip()


def find_span(text, quote):
    """Locate a quote in normalized text. Returns (start, end, kind) or None."""
    q = norm(quote)
    if not q:
        return None
    i = text.find(q)
    if i >= 0:
        return (i, i + len(q), "exact")
    m = difflib.SequenceMatcher(None, text, q, autojunk=False).find_longest_match(0, len(text), 0, len(q))
    if m.size >= 6 and m.size >= 0.6 * len(q):
        return (m.a, m.a + m.size, "approx")
    return None


def overlaps(a, b):
    o = min(a[1], b[1]) - max(a[0], b[0])
    return o >= min(6, a[1] - a[0], b[1] - b[0]) and o > 0


def words(s):
    return {w for w in re.findall(r"[a-z0-9']+", s.lower()) if w not in STOP}


def wilson(k, n):
    if n == 0:
        return (None, None)
    z = 1.96
    p = k / n
    d = 1 + z * z / n
    c = (p + z * z / (2 * n)) / d
    h = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return (round(max(0, c - h), 3), round(min(1, c + h), 3))


def gold_spans(case):
    text = norm(case["text"])
    spans = lambda quotes: [find_span(text, q) for q in quotes]
    return (
        text,
        [spans(t["evidence"]) for t in case["tasks"]],
        spans(case.get("dropped", [])),
        spans(case.get("non_tasks", [])),
    )


def check_data(cases):
    ok = True
    for c in cases:
        _, tasks, dropped, non = gold_spans(c)
        for label, group in [("task", [s for t in tasks for s in t]), ("dropped", dropped), ("non_task", non)]:
            for s in group:
                if s is None or s[2] != "exact":
                    print(f"{c['id']}: {label} evidence is not an exact substring")
                    ok = False
        for i in range(len(tasks)):
            for j in range(i + 1, len(tasks)):
                if any(overlaps(a, b) for a in tasks[i] for b in tasks[j]):
                    print(f"{c['id']}: evidence of tasks {i} and {j} overlaps")
                    ok = False
    n_tasks = sum(len(c["tasks"]) for c in cases)
    tags = {}
    for c in cases:
        for t in c["tags"]:
            tags[t] = tags.get(t, 0) + 1
    print(f"{len(cases)} dumps, {n_tasks} gold tasks, tags: {tags}")
    return ok


def score_case(case, pred_tasks):
    text, gold, dropped, non = gold_spans(case)
    preds = []
    for p in pred_tasks:
        span = find_span(text, p.get("source_quote", ""))
        links = [gi for gi, g in enumerate(gold) if span and any(overlaps(span, s) for s in g)]
        if len(links) > 1:
            # A long quote can touch several gold tasks; keep the one the title clearly names.
            pw = words(p.get("title", ""))
            sims = {gi: len(pw & (words(case["tasks"][gi]["title"]) | words(" ".join(case["tasks"][gi]["evidence"])))) for gi in links}
            best = max(sims.values())
            if best > 0 and sum(1 for v in sims.values() if v == best) == 1 and sorted(sims.values())[-2] < best:
                links = [max(sims, key=sims.get)]
        kind = "ungrounded" if span is None else span[2]
        why = None
        if not links:
            if span and any(s and overlaps(span, s) for s in dropped):
                why = "resurrected_dropped"
            elif span and any(s and overlaps(span, s) for s in non):
                why = "non_task"
            elif span is None:
                why = "ungrounded"
            else:
                why = "unmatched"
        preds.append({"pred": p, "quote": kind, "links": links, "invented": why})

    by_gold = {gi: [pi for pi, p in enumerate(preds) if gi in p["links"]] for gi in range(len(gold))}
    missed = [gi for gi, ps in by_gold.items() if not ps]
    splits = [gi for gi, ps in by_gold.items() if len(ps) > 1]
    merges = [pi for pi, p in enumerate(preds) if len(p["links"]) > 1]
    invented = [pi for pi, p in enumerate(preds) if p["invented"]]

    deadlines = []
    for gi, ps in by_gold.items():
        if len(ps) == 1 and len(preds[ps[0]]["links"]) == 1:
            want = case["tasks"][gi]["deadline"]
            got = preds[ps[0]]["pred"].get("deadline")
            deadlines.append({"gold": gi, "want": want, "got": got, "ok": want == got})

    clean = not (missed or splits or merges or invented) and all(d["ok"] for d in deadlines)
    return {
        "id": case["id"], "tags": case["tags"], "n_gold": len(gold), "n_pred": len(preds),
        "missed": missed, "splits": splits, "merges": merges, "invented": invented,
        "invented_why": [preds[i]["invented"] for i in invented],
        "deadlines": deadlines, "clean": clean, "preds": preds,
    }


def aggregate(scored):
    n_gold = sum(s["n_gold"] for s in scored)
    n_pred = sum(s["n_pred"] for s in scored)
    missed = sum(len(s["missed"]) for s in scored)
    invented = sum(len(s["invented"]) for s in scored)
    ms_dumps = sum(1 for s in scored if s["merges"] or s["splits"])
    dl = [d for s in scored for d in s["deadlines"]]
    dl_ok = sum(d["ok"] for d in dl)
    clean = sum(s["clean"] for s in scored)
    invalid = sum(s.get("invalid", False) for s in scored)
    why = {}
    for s in scored:
        for w in s["invented_why"]:
            why[w] = why.get(w, 0) + 1
    return {
        "dumps": len(scored), "gold_tasks": n_gold, "pred_tasks": n_pred,
        "missed_rate": round(missed / n_gold, 3), "missed_ci": wilson(missed, n_gold), "missed": missed,
        "invented_rate": round(invented / n_pred, 3) if n_pred else None, "invented_ci": wilson(invented, n_pred), "invented": invented,
        "invented_breakdown": why,
        "merges": sum(len(s["merges"]) for s in scored), "splits": sum(len(s["splits"]) for s in scored),
        "merge_split_dump_rate": round(ms_dumps / len(scored), 3), "merge_split_ci": wilson(ms_dumps, len(scored)),
        "deadline_acc": round(dl_ok / len(dl), 3) if dl else None, "deadline_ci": wilson(dl_ok, len(dl)), "deadlines_scored": len(dl),
        "clean_rate": round(clean / len(scored), 3), "clean_ci": wilson(clean, len(scored)),
        # per-dump outcome (PREREG-2.md): correct = clean, invalid = no usable output, incorrect = the rest
        "correct": clean, "incorrect": len(scored) - clean - invalid, "invalid": invalid,
    }


CRITERIA = [  # (metric, ci key, threshold, lower_is_better)
    ("invented_rate", "invented_ci", 0.05, True),
    ("missed_rate", "missed_ci", 0.10, True),
    ("merge_split_dump_rate", "merge_split_ci", 0.10, True),
    ("deadline_acc", "deadline_ci", 0.90, False),
    ("clean_rate", "clean_ci", 0.60, False),
]


def verdicts(agg, meta, results):
    out = {}
    for m, ci, thr, low in CRITERIA:
        v, (lo, hi) = agg[m], agg[ci]
        if low:
            out[m] = "PASS" if hi <= thr else ("FAIL" if lo > thr else "INCONCLUSIVE")
        else:
            out[m] = "PASS" if lo >= thr else ("FAIL" if hi < thr else "INCONCLUSIVE")
    walls = sorted(r["wall_s"] for r in results[1:]) or [results[0]["wall_s"]]
    p95 = walls[min(len(walls) - 1, math.ceil(0.95 * len(walls)) - 1)]
    agg["warm_median_s"] = round(statistics.median(walls), 2)
    agg["warm_p95_s"] = round(p95, 2)
    out["warm_p95_s"] = "PASS" if p95 <= 10 else "FAIL"
    out["cold_first_answer_s"] = "PASS" if meta["cold_first_answer_s"] <= 30 else "FAIL"
    out["peak_working_set_mb"] = "PASS" if meta["peak_working_set_mb"] <= 1536 else "FAIL"
    return out


def report(name, scored, agg, verdict, meta, cases):
    by_id = {c["id"]: c for c in cases}
    lines = [f"# {name}", "", "## Summary", "", "```", json.dumps({**agg, "verdicts": verdict}, indent=1), "```", ""]
    tag_names = sorted({t for s in scored for t in s["tags"]})
    lines += ["## Clean-dump rate by tag", "", "| tag | dumps | clean |", "|---|---|---|"]
    for t in tag_names:
        sub = [s for s in scored if t in s["tags"]]
        lines.append(f"| {t} | {len(sub)} | {sum(s['clean'] for s in sub)} |")
    lines += ["", "## Per dump", ""]
    for s in scored:
        c = by_id[s["id"]]
        lines.append(f"### {s['id']} {'✅' if s['clean'] else '❌'} ({', '.join(s['tags'])}, ref {c['ref']})")
        lines.append(f"> {c['text']}")
        lines.append("")
        for gi, g in enumerate(c["tasks"]):
            flag = "MISSED" if gi in s["missed"] else ("SPLIT" if gi in s["splits"] else "")
            lines.append(f"- gold: {g['title']} | {g['deadline']} {flag}")
        for pi, p in enumerate(s["preds"]):
            pr = p["pred"]
            tags = []
            if p["invented"]:
                tags.append(f"INVENTED:{p['invented']}")
            if pi in s["merges"]:
                tags.append("MERGE")
            if p["quote"] == "approx":
                tags.append("approx-quote")
            lines.append(f"- pred: {pr.get('title')} | {pr.get('deadline')} | “{pr.get('source_quote')}” {' '.join(tags)}")
        for d in s["deadlines"]:
            if not d["ok"]:
                lines.append(f"- DEADLINE WRONG on '{c['tasks'][d['gold']]['title']}': want {d['want']}, got {d['got']}")
        lines.append("")
    return "\n".join(lines)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("run", nargs="?")
    ap.add_argument("--data", default=str(HERE / "data" / "test.json"))
    ap.add_argument("--check-data", action="store_true")
    args = ap.parse_args()
    cases = json.loads(pathlib.Path(args.data).read_text(encoding="utf-8"))
    if args.check_data:
        sys.exit(0 if check_data(cases) else 1)

    run = json.loads(pathlib.Path(args.run).read_text(encoding="utf-8"))
    by_id = {c["id"]: c for c in cases}
    scored = []
    for r in run["results"]:
        tasks = (r["parsed"] or {}).get("tasks", [])
        s = score_case(by_id[r["id"]], tasks)
        if r["parsed"] is None:
            s["invalid"], s["clean"] = True, False
        scored.append(s)
    agg = aggregate(scored)
    verdict = verdicts(agg, run["meta"], run["results"])
    base = pathlib.Path(args.run).with_suffix("")
    base.with_suffix(".score.json").write_text(json.dumps({"aggregate": agg, "verdicts": verdict, "cases": scored}, indent=1, default=str), encoding="utf-8")
    base.with_suffix(".report.md").write_text(report(run["meta"]["name"], scored, agg, verdict, run["meta"], cases), encoding="utf-8")
    print(json.dumps({**agg, "verdicts": verdict}, indent=1))


if __name__ == "__main__":
    main()
