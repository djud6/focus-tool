"""Rule-based brain dump -> tasks. The no-AI baseline (see PREREG-2.md).

Usage: python baseline.py --name baseline-dev --data data/dev.json
Writes runs/<name>.json in the same shape as run_bench.py, so score.py scores both the same way.
"""
import argparse
import datetime as dt
import json
import pathlib
import re
import time

import psutil

import dates

HERE = pathlib.Path(__file__).parent
RULES_VERSION = "b2"

ACTION_VERBS = set("""
add answer apply ask book bring buy call cancel change check clean clear collect confirm cook drop email
file fill finish fix fold get give go hang help look mail make message move order organise organize pack pay
pick plan post prep prepare print put read register remember renew reply replace return ring schedule send
set sharpen shop sign sort start study submit take text tidy transfer trim update upload vacuum wash water
write wrap
""".split())
NOUN_TASKS = {"groceries", "laundry", "shopping", "dishes", "homework"}
FILLERS = r"^(?:ok(?:ay)? so |so |oh |and |also |then |plus |ugh |um+ |hmm+ )*(?:i )?(?:need to |have to |gotta |got to |must |should |remember to |dont forget to |don't forget to )?"
CANCEL = re.compile(r"(?<!dont )(?<!don't )\b(forget (?:it|that|about)|scratch that|never ?mind|nah|not happening|skip|dumb idea|"
                    r"isnt realistic|isn't realistic|can wait|not this (?:week|month)|actually no)\b")
FEELING = re.compile(r"\b(feel|feeling|tired|stressed|overwhelmed|hate|wish|ugh|burnt out|unmotivated|embarrassing|"
                     r"so loud|mess|disaster|why does)\b")
DUE = re.compile(r"\b(due|appointment|checkup|inspection)\b")
CORRECTION = re.compile(r"\b(wait|actually|instead|moved|pushed|now|misread|hang on)\b")
STOP = set("a an the to for of and or on in at by my me i it is be do get with from about too also need have "
           "this that so oh up out new".split())


def clauses(text):
    """Split on sentence ends, then on ' and ' / ' also ' / ', ' when an action verb follows."""
    out = []
    for m in re.finditer(r"[^.!?;\n]+", text):
        sent, base = m.group(), m.start()
        sent_start = len(out)
        cuts = [0]
        for c in re.finditer(r"(?:,| and| also| then)\s+(\w+)", sent):
            if c.group(1).lower() in ACTION_VERBS:
                cuts.append(c.start())
        cuts.append(len(sent))
        for a, b in zip(cuts, cuts[1:]):
            piece = sent[a:b]
            lead = len(piece) - len(piece.lstrip(" ,"))
            piece = piece.strip(" ,")
            if piece:
                out.append((base + a + lead, piece, out[sent_start][1] if len(out) > sent_start else None))
    return out


def content_words(s):
    return {w for w in re.findall(r"[a-z0-9']+", s.lower()) if w not in STOP and w not in ACTION_VERBS and len(w) > 2}


def is_action(clause):
    core = re.sub(FILLERS, "", clause.lower())
    words = re.findall(r"[a-z']+", core)
    # an action verb near the start ("by friday send ...", "tonight wash ...") or a bare chore noun ("groceries too")
    return any(w in ACTION_VERBS for w in words[:4]) or (words and words[0] in NOUN_TASKS)


def extract(text, ref):
    tasks = []
    for pos, clause, first in clauses(text):
        low = clause.lower()
        if CANCEL.search(low):
            # A cancel clause drops the task it names. A bare "forget it" drops the last task;
            # "i wanted to start a podcast, scratch that" only cancels itself.
            words = content_words(CANCEL.sub(" ", low))
            hit = [t for t in tasks if words & t["_words"]]
            for t in (hit or ([] if words else tasks[-1:])):
                tasks.remove(t)
            continue
        if FEELING.search(low) and not is_action(clause):
            continue
        words = content_words(low)
        new_date = dates.resolve(clause, ref)
        if not new_date and first and first != clause and re.match(r"\s*(?:on |by )?\w+day\b|\s*(?:tonight|today|tomorrow)\b", first.lower()):
            new_date = dates.resolve(first, ref)  # "tonight wash the car and vacuum the inside"
        earlier = [t for t in tasks if words & t["_words"]]
        if earlier:  # the writer came back to a task: keep one task, take the newer date
            if new_date:
                earlier[-1]["deadline"] = new_date
            continue
        if not is_action(clause) and not (new_date and DUE.search(low)):
            if new_date and CORRECTION.search(low) and tasks:
                tasks[-1]["deadline"] = new_date  # "no wait, it's due wednesday"
            continue
        title = re.sub(FILLERS, "", low).strip()
        tasks.append({"title": title[:1].upper() + title[1:], "deadline": new_date,
                      "source_quote": clause, "_words": words})
    return [{k: v for k, v in t.items() if not k.startswith("_")} for t in tasks]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--name", required=True)
    ap.add_argument("--data", default=str(HERE / "data" / "test.json"))
    args = ap.parse_args()
    cases = json.loads(pathlib.Path(args.data).read_text(encoding="utf-8"))
    results = []
    for case in cases:
        start = time.perf_counter()
        tasks = extract(case["text"], dt.date.fromisoformat(case["ref"]))
        wall_s = time.perf_counter() - start
        results.append({"id": case["id"], "raw": json.dumps({"tasks": tasks}), "parsed": {"tasks": tasks},
                        "wall_s": round(wall_s, 4)})
    meta = {
        "name": args.name, "system": "baseline", "rules_version": RULES_VERSION, "data": args.data,
        "cold_first_answer_s": results[0]["wall_s"] if results else 0,
        "peak_working_set_mb": round(psutil.Process().memory_info().peak_wset / 2**20, 1),
        "run_at": dt.datetime.now().isoformat(timespec="seconds"),
    }
    out = HERE / "runs" / f"{args.name}.json"
    out.write_text(json.dumps({"meta": meta, "results": results}, indent=1), encoding="utf-8")
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
