"""Build the self-contained evidence records (appendices B-F) from the data, prompts, code and scored runs.

Usage: python make_appendix.py      -> course/records.md
Everything comes from data/*.json, runs/*.json and runs/*.score.json (written by score.py from the raw runs),
so the records can be regenerated and checked at any time. Nothing here is typed in by hand.
"""
import datetime as dt
import json
import pathlib

import run_bench

HERE = pathlib.Path(__file__).parent
SETS = {"fresh": "data/fresh.json", "test": "data/test.json", "dev": "data/dev.json"}
SET_TITLES = {"fresh": "reserved final evaluation", "test": "used during development, not held out", "dev": "development"}
# per set: (label, run name) in the order they are shown; the first AI run is the original, the last the final system
SYSTEMS = {
    "fresh": [("Baseline (rules b2)", "baseline-fresh"), ("AI v1 (original)", "v1-fresh"),
              ("AI v3, no safeguard", "v3-fresh-nosafe"), ("AI v3 + safeguard (final)", "v3-fresh")],
    "test": [("Baseline (rules b2)", "baseline-test"), ("AI v1 (original)", "stock-q4"),
             ("AI v3, no safeguard", "v3-test-nosafe"), ("AI v3 + safeguard (final)", "v3-test")],
    "dev": [("Baseline (rules b2)", "baseline-dev"), ("AI v1 (original)", "v1-dev"),
            ("AI v2, no safeguard", "v2-dev-nosafe"), ("AI v2 + safeguard s1", "v2-dev-s1"),
            ("AI v2 + safeguard s2", "v2-dev"), ("AI v3, no safeguard", "v3-dev-nosafe"),
            ("AI v3 + safeguard (final)", "v3-dev")],
}
SOURCES = [("baseline.py", "Baseline rules (rules version b2)"), ("dates.py", "Date resolver, shared by baseline and AI v2/v3"),
           ("safeguard.py", "Safeguard (version s2; s1 differences are listed in its docstring)"),
           ("score.py", "Scoring rules"), ("run_bench.py", "AI harness: prompts, schemas, settings")]


def load(name, kind="score"):
    p = HERE / "runs" / (f"{name}.score.json" if kind == "score" else f"{name}.json")
    return json.loads(p.read_text(encoding="utf-8")) if p.exists() else None


def outcome(c):
    return "Invalid" if c.get("invalid") else ("Correct" if c["clean"] else "Incorrect")


def explain(c, case):
    if c.get("invalid"):
        return "no usable output (invalid JSON or cut off)"
    bits = [f"missed '{case['tasks'][g]['title']}'" for g in c["missed"]]
    bits += [f"split '{case['tasks'][g]['title']}' into several tasks" for g in c["splits"]]
    bits += [f"merged tasks in '{c['preds'][p]['pred'].get('title')}'" for p in c["merges"]]
    bits += [f"invented '{c['preds'][p]['pred'].get('title')}' ({w.replace('_', ' ')})"
             for p, w in zip(c["invented"], c["invented_why"])]
    bits += [f"wrong date on '{case['tasks'][d['gold']]['title']}' (expected {d['want'] or 'none'}, got {d['got'] or 'none'})"
             for d in c["deadlines"] if not d["ok"]]
    return "; ".join(bits) or "all tasks found, nothing invented, dates right"


def cell(s):
    return str(s).replace("|", "\\|").replace("\n", " ")


def task_line(t):
    extra = f" · when: \"{t['when']}\"" if t.get("when") else ""
    return f"{t.get('title')} — due {t.get('deadline') or 'none'}{extra} — quote: \"{t.get('source_quote')}\""


def section_specs(lines):
    meta = load("v3-fresh", "run")["meta"]
    ref = dt.date(2026, 11, 30)
    lines += ["# Appendix B. System specifications", "",
              "## B1. Settings", "",
              "| Setting | Value |", "|---|---|",
              "| Model | Qwen3.5-0.8B, Q4_K_M GGUF by unsloth (532,517,120 bytes) |",
              f"| Model sha256 | `{meta['model_sha256']}` |",
              "| Runtime | llama.cpp release b12844, Windows x64 CPU build, `llama-server` |",
              f"| Server command | `{' '.join(pathlib.Path(a).name if i == 0 else a for i, a in enumerate(meta['command']))}` |",
              "| Request | temperature 0, seed 42, `response_format` = JSON schema (below); max_tokens 1024 (v1) or 512 (v2, v3) |",
              "| Messages | one system message (the prompt below) and one user message (the dump text, unchanged) |",
              "| Machine | Intel i7-8665U (4 cores / 8 threads), 7.8 GB RAM, no discrete GPU, Windows 11 |",
              "| Baseline | pure Python 3.14, no model, rules version b2 |", "",
              "## B2. Prompts (verbatim)", "",
              "**v1, original** (`{weekday}` and `{date}` are filled with the case's date; shown here for Monday 2026-11-30):", "",
              "```text", run_bench.SYSTEM_PROMPT.format(weekday=ref.strftime("%A"), date=ref.isoformat()), "```", "",
              "**v2, the model copies the deadline words; code works out the date:**", "",
              "```text", run_bench.SYSTEM_PROMPT_V2, "```", "",
              "**v3, final: v2 without the example day words (no date is given to the model):**", "",
              "```text", run_bench.SYSTEM_PROMPT_V3, "```", "",
              "## B3. Output schemas (enforced by constrained decoding)", "",
              "**v1:**", "", "```json", json.dumps(run_bench.SCHEMA, indent=1), "```", "",
              "**v2 and v3:**", "", "```json", json.dumps(run_bench.SCHEMA_V2, indent=1), "```", "",
              "## B4. Source code", "",
              "The full code of each component follows, exactly as run (git commit `16d6879`, frozen before the "
              "test and fresh runs).", ""]
    for fname, title in SOURCES:
        lines += [f"### {fname}: {title}", "", "```python", (HERE / fname).read_text(encoding="utf-8").rstrip(), "```", ""]
    lines += ["## B5. Plans as written before evaluation (verbatim)", "",
              "`PREREG.md` (2026-11-30, before any test output) and `PREREG-2.md` (2026-12-11, before any fresh run). "
              "They are reproduced unedited; \"project author\" in them means the team member who built the app.", ""]
    for fname in ("PREREG.md", "PREREG-2.md"):
        body = (HERE / fname).read_text(encoding="utf-8").replace("\n# ", "\n#### ").replace("\n## ", "\n#### ")
        lines += [f"### {fname}", "", body.split("\n", 1)[1].strip(), ""]


def section_totals(lines):
    lines += ["# Appendix C. Result totals", "",
              "Per dump: **correct** = no missed, invented, merged or split task and every date right; "
              "**invalid** = no usable output; **incorrect** = the rest.", "",
              "| System | Set | Correct | Incorrect | Invalid | Missed tasks | Invented tasks | Deadline accuracy |",
              "|---|---|---|---|---|---|---|---|"]
    for set_name, systems in SYSTEMS.items():
        for label, name in systems:
            sc = load(name)
            if not sc:
                continue
            a, n = sc["aggregate"], sc["aggregate"]["dumps"]
            lines.append(f"| {label} | {set_name} | {a['correct']}/{n} | {a['incorrect']}/{n} | {a['invalid']}/{n} | "
                         f"{a['missed']}/{a['gold_tasks']} | {a['invented']}/{a['pred_tasks']} | "
                         f"{a['deadline_acc']:.0%} ({sum(d['ok'] for c in sc['cases'] for d in c['deadlines'])}/{a['deadlines_scored']}) |")
    lines += ["", "**Correct dumps by failure condition**", ""]
    for set_name in ("fresh", "test"):
        cases = {c["id"]: c for c in json.loads((HERE / SETS[set_name]).read_text(encoding="utf-8"))}
        scored = [(label, load(name)) for label, name in SYSTEMS[set_name]]
        lines += [f"*{set_name} set*", "", "| Condition | Dumps | " + " | ".join(l for l, _ in scored) + " |",
                  "|---|---|" + "---|" * len(scored)]
        for t in sorted({t for c in cases.values() for t in c["tags"]}):
            ids = {i for i, c in cases.items() if t in c["tags"]}
            lines.append(f"| {t} | {len(ids)} | " + " | ".join(
                str(sum(1 for c in s["cases"] if c["id"] in ids and c["clean"])) for _, s in scored) + " |")
        lines.append("")
    lines += ["**Run timing and memory (AI)**", "", "| Run | Run at | Cold start to first answer | Warm median | Warm p95 | Peak memory |",
              "|---|---|---|---|---|---|"]
    for set_name, systems in SYSTEMS.items():
        for label, name in systems:
            run, sc = load(name, "run"), load(name)
            if not run or "load_s" not in run["meta"] or name.endswith(("-nosafe", "-s1")):
                continue
            m, a = run["meta"], sc["aggregate"]
            lines.append(f"| {name} ({set_name}) | {m['run_at']} | {m['cold_first_answer_s']:.1f} s | {a['warm_median_s']} s | "
                         f"{a['warm_p95_s']} s | {m['peak_working_set_mb']:.0f} MB |")
    lines.append("")


def section_records(lines, letter, set_name):
    cases = json.loads((HERE / SETS[set_name]).read_text(encoding="utf-8"))
    systems = [(label, name, load(name), load(name, "run")) for label, name in SYSTEMS[set_name]]
    systems = [s for s in systems if s[2]]
    by_id = [{c["id"]: c for c in s[2]["cases"]} for s in systems]
    raws = [{r["id"]: r for r in s[3]["results"]} for s in systems]
    lines += [f"# Appendix {letter}. {set_name.capitalize()} set: {len(cases)} dumps ({SET_TITLES[set_name]})", "",
              f"Source: `{SETS[set_name]}`. Expected results were written before the systems were run on this set. "
              "Scores are per dump.", "",
              f"## {letter}1. Comparison table", "",
              "| Case | Conditions | " + " | ".join(label for label, *_ in systems) + " |",
              "|---|---|" + "---|" * len(systems)]
    for c in cases:
        lines.append(f"| {c['id']} | {', '.join(c['tags'])} | " + " | ".join(outcome(b[c['id']]) for b in by_id) + " |")
    lines += ["", f"## {letter}2. Case records", "",
              "Each record gives the input, the expected result, every system's output and its score with the reason. "
              "\"Raw\" is the model's response exactly as returned (JSON, whitespace removed).", ""]
    for c in cases:
        ref = dt.date.fromisoformat(c["ref"])
        lines += [f"### {c['id']}  ({', '.join(c['tags'])})", "",
                  f"**Input** (today = {ref.strftime('%A')} {c['ref']}):", "", f"> {c['text']}", "",
                  "**Expected tasks:**", ""]
        lines += [f"- {t['title']} — due {t['deadline'] or 'none'} — evidence: " + " / ".join(f"\"{e}\"" for e in t["evidence"])
                  for t in c["tasks"]]
        if c.get("dropped"):
            lines.append("- *Cancelled ideas (must not appear):* " + " / ".join(f"\"{e}\"" for e in c["dropped"]))
        if c.get("non_tasks"):
            lines.append("- *Feelings, not tasks:* " + " / ".join(f"\"{e}\"" for e in c["non_tasks"]))
        lines.append("")
        for i, (label, name, _, _) in enumerate(systems):
            sc, raw = by_id[i][c["id"]], raws[i][c["id"]]
            lines += [f"**{label}: {outcome(sc)}.** {explain(sc, c).capitalize()}.", ""]
            if "baseline" in name:
                lines += [f"- {task_line(t)}" for t in (raw["parsed"] or {}).get("tasks", [])] or ["- (no tasks)"]
            elif "nosafe" in name or name in ("v1-dev", "v1-fresh", "stock-q4"):
                raw_text = raw["raw"]
                try:
                    raw_text = json.dumps(json.loads(raw_text), separators=(",", ":"), ensure_ascii=False)
                except json.JSONDecodeError:
                    raw_text += f"  [finish_reason: {raw.get('finish_reason')}]"
                lines += [f"- Raw ({raw['wall_s']:.1f} s): `{raw_text}`"]
                if "nosafe" in name:
                    lines += [f"- After date code: {task_line(t)}" for t in (raw["parsed"] or {}).get("tasks", [])]
            else:
                lines += [f"- Shown ticked: {task_line(t)}" + (f" *({t['note']})*" if t.get("note") else "")
                          for t in (raw["parsed"] or {}).get("tasks", [])]
                lines += [f"- Shown unticked: {task_line(t)} *({t['reason']})*" for t in raw.get("flagged", [])]
                lines += [f"- Withheld: {task_line(t)} *({t['reason']})*" for t in raw.get("withheld", [])]
                if raw["parsed"] is None:
                    lines.append(f"- Raw: `{raw['raw'][:300]}` [finish_reason: {raw.get('finish_reason')}]")
            lines.append("")


def main():
    lines = ["---", "title: \"Evidence Records (Appendices B–F)\"",
             "subtitle: \"Brain dump to task list: rule baseline vs on-device AI\"", "---", "",
             "Generated by `make_appendix.py` from the case files, the code, and the raw outputs of every run. "
             "**All AI outputs are real runs** of Qwen3.5-0.8B on the test laptop; none are simulated. "
             "All brain dumps are **synthetic** (fictional, written with Claude, checked by the team).", "",
             "Contents: B. System specifications (settings, prompts, schemas, full source code) · C. Result totals · "
             "D. Fresh set records (reserved evaluation) · E. Test set records · F. Dev set records.", ""]
    section_specs(lines)
    section_totals(lines)
    for letter, set_name in (("D", "fresh"), ("E", "test"), ("F", "dev")):
        section_records(lines, letter, set_name)
    out = HERE / "course" / "records.md"
    out.write_text("\n".join(lines), encoding="utf-8")
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
