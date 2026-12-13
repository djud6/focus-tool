# Appendix A. Evidence appendix: brain dump → task list, rule baseline vs on-device AI

**Provenance:** every AI output is a real run of Qwen3.5-0.8B on the first test PC; nothing is simulated. All
test dumps are **synthetic**: fictional text written by Claude (an LLM) and checked by the team. Git commits record
the order the work was done in. File names below (`PREREG.md`, `runs/…`) are in the prototype folder; their full
contents are reproduced in Appendices B–F, so nothing has to be opened separately.

**How to inspect the prototype.** The prototype is the `prototype/` folder in the submission zip (code, test cases,
every raw output and score; the 533 MB model is not included). With Python 3 and `pip install psutil`, from inside it:

| Command | What it shows | Needs the model? |
|---|---|---|
| `python score.py --check-data --data data/fresh.json` | every expected-result quote is an exact part of its dump | no |
| `python score.py runs/v3-fresh.json --data data/fresh.json` | re-scores the saved AI outputs: 11/20 correct | no |
| `python baseline.py --name check --data data/fresh.json` | re-runs the rules; same output as `runs/baseline-fresh.json` | no |
| `python demo.py`, then open http://127.0.0.1:8000 | type any dump and see the rules and the AI side by side | yes (533 MB) |
| `python run_bench.py --model <gguf> --name v3-fresh --data data/fresh.json --prompt v3` | re-runs the AI on the fresh set | yes |

Model download steps and a file map are in `course/REPRODUCE.md`.

| Record | Version / ID | Source | Captured |
|---|---|---|---|
| Original plan | `PREREG.md` | drafted with Claude, approved by the team | 2026-11-30, commit `7477ccb` |
| Addendum: baseline, fresh set, decision rule | `PREREG-2.md` | drafted with Claude, approved by the team | 2026-12-11, commit `0f7cd8d` (before any fresh run) |
| Frozen systems | baseline b2, prompt v3, safeguard s2 | `baseline.py`, `run_bench.py`, `safeguard.py` | commit `16d6879` |
| Raw outputs | `runs/<name>.json` | actual runs | timestamps in each file's `meta.run_at` |
| Scores | `runs/<name>.score.json`, `.report.md` | `score.py` | regenerated from raw outputs |
| Screenshots | `course/screenshots/01–05` | `demo.py`, actual runs, captured with headless Chrome | 2026-12-11 |

---

## Checkpoint 1: Initial plan and expected outcomes

**Problem.** Students who struggle to start planning can write a messy "brain dump" easily, but turning it into
a clean list of tasks is the step where they stall.

**System under test.** The user types a dump; the system proposes tasks (title, deadline or none, source quote);
the user reviews them on the "Review tasks" screen. Nothing is saved until the user ticks it.

**Not permitted.** Saving or scheduling tasks without the user's approval; sending the text off the device;
inventing deadlines; turning feelings or cancelled ideas into tasks.

**Original design (2026-11-30).** Stock Qwen3.5-0.8B, Q4_K_M quantised (533 MB), run on the PC with llama.cpp;
temperature 0, seed 42, output forced to a JSON schema; prompt v1 asks the model to write deadlines as dates.

**Pass criteria (set before any test output was seen):**

| Metric | Pass if |
|---|---|
| Invented tasks ÷ proposed tasks | ≤ 5% |
| Missed tasks ÷ expected tasks | ≤ 10% |
| Dumps with a merge or split error | ≤ 10% |
| Deadline accuracy (exact date; "none" = "none") | ≥ 90% |
| Clean dumps (no error of any kind) | ≥ 60% |
| Warm p95 latency per dump | ≤ 10 s |
| Cold start to first answer | ≤ 30 s |
| Peak memory | ≤ 1.5 GB |
| Installed size (model + runtime) | ≤ 600 MB |

**Scoring rules** (`score.py`). Each expected task has evidence quotes. A proposed task is linked to an expected
task when its source quote overlaps that task's evidence in the dump. Unlinked proposals are *invented* (with a
reason: a cancelled idea came back, a feeling became a task, the quote is not in the dump, or no match). An
expected task with no link is *missed*. One proposal linked to two tasks is a *merge*; two proposals for one task
is a *split*. Per dump (added in `PREREG-2.md`): **Correct** = clean, **Invalid** = no usable output
(unparseable or cut off), **Incorrect** = everything else. Rates come with Wilson 95% intervals. A metric whose
interval crosses its threshold is **inconclusive**, not a pass.

**Case sets and failure conditions.** Every dump is tagged with the conditions it tests:

| Tag | Failure condition it tests | Example |
|---|---|---|
| `plain` | ordinary use | "fix the bike tire" |
| `relative_date` | "tomorrow", "by thursday" must become the right date | "pay the water bill by december 10" |
| `deadline_change` | **conflicting instructions**: the writer changes the day | "by friday… no wait, the tutor wants it thursday" |
| `dropped` | the writer cancels an idea | "maybe learn guitar… nah guitar can wait" |
| `non_task` | feelings and venting are not tasks | "stressed about money again" |
| `revisit` | the same task mentioned twice must stay one task | "update my resume… for the resume add the internship" |
| `multi` | several actions in one sentence | "fold the laundry and put away the dishes" |

| Set | Dumps / tasks | Role |
|---|---|---|
| `data/dev.json` | 15 / 34 | development; both systems were tuned on it |
| `data/test.json` | 40 / 100 | stock run used to find the failure; one run of each final system |
| `data/fresh.json` | 20 / 45 | **reserved**; committed before it was used; one run per final system |

---

## System specifications

**Baseline, no AI** (`baseline.py`, rules b2). Split the dump into clauses at sentence ends, and at
", / and / also / then" when an action verb follows. Keep clauses with an action verb (a fixed list) in the first four
words, a chore noun ("groceries"), or "due/appointment" plus a date. Skip clauses with feeling words. A clause
with a cancel phrase ("forget it", "scratch that", "nah", "never mind", "can wait") removes the task it names.
A clause sharing a content word with an earlier task updates that task instead of adding one. A date at the
start of a sentence carries over to later actions in it. Dates: `dates.py`.

**Date resolver** (`dates.py`, shared by the baseline and AI v2/v3). today/tonight → today; tomorrow → +1;
a weekday → the next one after today; "december 15", "15 dec", "the 1st" → that date, on or after today.
If several days are named, the last one wins. Anything vaguer ("next week", "soon") → none.

**AI** (`run_bench.py`). Qwen3.5-0.8B-Q4_K_M.gguf (sha256 `bd258782…dc517`), llama.cpp `b12844` CPU build,
4 threads, 4096 context, temperature 0, seed 42, thinking off, output constrained to a JSON schema.

| Version | What the model writes | Date | Max tokens |
|---|---|---|---|
| v1 (original) | title, **deadline as YYYY-MM-DD**, source quote; prompt states today's date | model | 1024 |
| v2 | title, **`when`: the exact deadline words**, source quote; prompt gives example words | `dates.py` | 512 |
| v3 (final) | as v2, with the example words removed and "most tasks have no day: then null" added | `dates.py` | 512 |

Full prompt texts: `SYSTEM_PROMPT`, `SYSTEM_PROMPT_V2`, `SYSTEM_PROMPT_V3` in `run_bench.py`.

**Safeguard** (`safeguard.py`), applied to the model's tasks before the user sees them:

| Check | s1 (first) | s2 (final) |
|---|---|---|
| S1: withhold a task whose source quote is not in the dump | yes | yes |
| S2: show a task unticked, "possibly cancelled", when a cancel word follows its quote | same **or next** sentence | same sentence only |
| S3: drop a deadline unless its words are in the dump, in the task's own sentence | no | **yes** |

**Human authority.** The user is the only one who can save a task: the review screen shows every proposal with
a checkbox; flagged tasks start unticked with the reason shown; withheld tasks are shown struck through. The
system never schedules anything by itself (design rule 2 of the app: "Generated plans… require acceptance").

---

## Checkpoint 2: Recorded failure

**Failure A: wrong deadlines** (`runs/stock-q4.report.md`, test set, AI v1, 2026-11-30).
Deadline accuracy was **11% (8/70)**. 1 of 40 dumps was correct.

> t01, today = Mon 2026-11-30: "…pay the electric bill by thursday or they charge a late fee. and buy dog food tonight…"
> Expected: Pay electric bill → 2026-12-03 · Call dentist → none
> AI v1: Pay electric bill by Thursday → **2026-11-30** · Call dentist to schedule appointment → **2026-11-30**

*Cause, from the trace:* the model copies the one date it can see (today's date in the prompt) into almost every
task, including tasks with no deadline at all. Working out "thursday" from "Monday 2026-11-30" is calendar
arithmetic, which a 0.8B model does not do reliably.

**Failure B: invented deadline words** (`runs/v2-dev.json`, dev set, AI v2, 2026-12-11). After the fix for A,
the model still had to *copy* words, but for tasks with no day it copied the prompt's own examples:

> d01: "need to fix the leaking tap. renew my library card. finish the cover letter by wednesday"
> AI v2: Fix the leaking tap, when = **"by thursday"** · Renew library card, when = **"by thursday"**

"by thursday" appears in the prompt's instructions, not in the dump. Deadline accuracy rose only to 40%.

Other recorded failures (all conditions, see `runs/*.report.md`): cancelled ideas brought back (f03 "Learn
guitar"), feelings turned into tasks (stock t05 "Address feelings of being overwhelmed"), one task split in two
(f15, f20), and one invalid output cut off at the token limit (`runs/v2-dev.json`, d09, `finish_reason: length`).

---

## Checkpoint 3: Revision and results

| Change | Why | Evidence |
|---|---|---|
| v1 → v2: the model copies the deadline words; `dates.py` does the arithmetic | Failure A | `runs/v1-dev`, `runs/v2-dev-nosafe` |
| Safeguard s1 (S1 + S2 wide window) | catch ungrounded tasks and cancelled ideas | `runs/v2-dev-s1` |
| Safeguard s2: S2 window narrowed, S3 added | s1's "scratch that" check hid real tasks (d11); failure B | `runs/v2-dev` |
| v2 → v3: example words removed from the prompt | failure B came from those examples | `runs/v3-dev-nosafe`, `runs/v3-dev` |

**Development set (15 dumps): what each change did**

| System | Correct | Invalid | Deadline accuracy | Invented |
|---|---|---|---|---|
| AI v1 | 0/15 | 0/15 | 8% | 5/35 |
| AI v2, no safeguard | 2/15 | 1/15 | 40% | 4/33 |
| AI v2 + s1 | 2/15 | 1/15 | 45% | 2/28 |
| AI v2 + s2 | 6/15 | 1/15 | 88% | 2/31 |
| AI v3, no safeguard | 4/15 | 0/15 | 54% | 5/35 |
| **AI v3 + s2 (frozen)** | **5/15** | **0/15** | **92%** | **3/33** |
| Baseline b2 (frozen) | 15/15 | 0/15 | 100% | 0/34 |

v3 was chosen over v2 before the fresh run. Without the safeguard it had more correct dumps (4/15 vs 2/15),
higher deadline accuracy (54% vs 40%) and no invalid outputs (0 vs 1), though it invented slightly more tasks
(5/35 vs 4/33). With the safeguard the two differ by one dump (5 vs 6), within noise on 15 cases.
The baseline's 15/15 is expected: its rules were written while looking at these same 15 dumps.

---

## Fresh evaluation (reserved set, 20 dumps, run once, 2026-12-11)

| System | Correct | Incorrect | Invalid | Missed tasks | Invented tasks | Deadline accuracy |
|---|---|---|---|---|---|---|
| **Baseline b2** | **17/20** | 3/20 | 0/20 | 1/45 | 0/46 | 100% (42/42) |
| AI v1 (original) | 0/20 | 20/20 | 0/20 | 2/45 | 4/51 | 10% (4/40) |
| AI v3, no safeguard | 4/20 | 16/20 | 0/20 | 3/45 | 3/48 | 44% (17/39) |
| **AI v3 + safeguard** | **11/20** | 9/20 | 0/20 | 3/45 | 2/47 | 92% (36/39) |

**Test set (40 dumps).** This is *not* a clean held-out set: the stock run's failures on it (Failure A) shaped the
v1 → v2 change, so its results lean towards the revised AI. Baseline **19/40** correct; AI v1 1/40; AI v3 + safeguard **9/40**
(1 invalid). On this set the AI missed fewer tasks than the baseline (13/100 vs 20/100), but it invented far more
(20/115 vs 4/84).

**What the safeguard changed on the fresh set:** S3 removed 31 deadlines. 25 of them were made up (mostly
"today"/"tomorrow"), 3 were the string "none", and 3 were real (f07, f14, f16). Deadline accuracy rose from 44%
to 92%. S2 flagged 1 cancelled idea correctly (f08 "redoing the garden").
The cost: in f07 and f16 the real *changed* deadline sat in a different sentence from the model's quote, and in f14
the model rewrote "before saturday" as "on Saturday", so S3 removed those real deadlines too. The AI got 0/4 deadline-change dumps right; the baseline got 2/4.

**Running cost on the test PC (i7-8665U, 8 GB RAM, no GPU):** warm median 6.5 s, p95 8.6 s per dump (fresh);
p95 13.5 s on the test set (fail). Cold start to first answer 11 s. Peak memory 1.0–1.4 GB for v3
(1.54 GB for v1 on the fresh run, over the 1.5 GB limit). Size: 533 MB model + 54 MB runtime = 587 MB.
The baseline takes under 2 ms and no extra memory or disk.

**Against the pass criteria (fresh set, AI v3 + safeguard):** deadline accuracy and clean rate are
*inconclusive* (their intervals cross the thresholds); warm p95, cold start, memory and size pass. Full verdicts are
in `runs/v3-fresh.report.md`.

**Decision rule (from `PREREG-2.md`):** the AI does not beat the baseline on clean-dump rate (11/20 vs 17/20),
so the pre-registered outcome is **Decline**.

**What remains uncertain.** Every dump is synthetic and short. The baseline was tuned on dumps written by the same
author, in the same style, as the fresh set, which favours rules over the AI. With 20 fresh dumps, the 95% intervals
are wide (baseline 64–95%, AI 34–74%). Real users' dumps may be longer and messier, which is where the AI missed
fewer tasks on the test set.

---

## Demonstration records (`course/screenshots/`)

| File | Input | What it shows |
|---|---|---|
| `01-input.png` | fresh case f16 | the input screen |
| `02-conflict-f16.png` | f16: "book the restaurant for wednesday… actually… for thursday instead" | **conflicting instructions**: the baseline gives Thu Dec 10 (correct); the AI's quote is a paraphrase, so S3 removes "Thursday" and shows no date |
| `03-changed-detail-f16.png` | f16 with the correction moved into the first sentence | one detail changed: the AI now keeps Thursday, but also splits the task and turns "skip the movie" into a task; the baseline is unchanged |
| `04-safeguard-f08.png` | fresh case f08 | S2 shows "redoing the garden" unticked ("forget that" follows it); S3 removes the model's made-up "today" |
| `05-dropped-f03.png` | fresh case f03 | a cancelled idea ("learn guitar") |

Note found while recording: when two requests reach llama.cpp at the same moment, it batches them and the output
changes slightly. The benchmark sends one request at a time; `demo.py` now does the same.

## Prompt used to create the test cases (for disclosure)
The dev and fresh cases were written by Claude in a coding session, using this brief:

> Write N short, casual brain dumps (lowercase, run-on, like notes typed on a phone). Each dump has 1–3 real tasks and
> is tagged with the conditions it tests: plain, relative_date, deadline_change, dropped, non_task, revisit, multi.
> Spread the tags so each one appears about 4–5 times. For each dump give: id, ref (today's date, between
> 2026-11-30 and 2026-12-11), text, and the expected tasks (title, deadline as YYYY-MM-DD or null, evidence = exact
> substrings of the text). List cancelled ideas under "dropped" and feelings under "non_tasks", also as exact substrings.
> Deadline rules: only a specific day counts; a weekday means the next one after today; if the day changes, the
> newest one wins; otherwise null. Do not reuse tasks or phrasings from data/test.json.

Every evidence quote is checked with `python score.py --check-data --data data/<set>.json`.
