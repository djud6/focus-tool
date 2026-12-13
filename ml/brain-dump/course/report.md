---
title: "Brain Dump to Task List: Do Rules Beat a Small On-Device Language Model?"
subtitle: "AIG 110 Final Project: Evidence-Based AI Proposal and Demonstration"
author: "[TEAM: member names]"
date: "December 13, 2026"
---

# 1. Problem, users and stakeholders

*Follow-Through*, a Windows planning app built by a team member, starts planning with a "brain dump": the user
types everything on their mind, and the app turns it into a task list for review. We investigated whether a small
AI language model running on the user's computer does that conversion better than simple rules.

The **intended users** are students who stall at planning. Their dumps are messy. They change their minds
("saturday… actually tuesday"), cancel ideas ("forget it"), and vent ("so tired of being tired"). A missed task is
forgotten, a wrong date causes a missed deadline, and an invented task clutters a list meant to calm them down.

**Other stakeholders:** people named in dumps, whose details pass through the system; the app's maker, who handles
complaints; and instructors or employers affected by missed deadlines.

# 2. Task boundary and success criteria

The system **is designed to** read one dump and propose tasks. Each task has a short title, a deadline (a date, or
none), and the exact words it came from. The user then sees every proposal on a review screen.

It is **not permitted to** save or schedule anything without the user ticking it, send the text off the device,
invent deadlines, keep ideas the writer cancelled, or turn feelings into tasks.

Success criteria were written on November 30, before any test output existed (`PREREG.md`). Each one ties to a
user need:

| Criterion | Pass if | User need |
|---|---|---|
| Invented tasks ÷ proposed tasks | ≤ 5% | the list stays trustworthy |
| Missed tasks ÷ expected tasks | ≤ 10% | nothing is forgotten |
| Dumps with a merged or split task | ≤ 10% | one task per action |
| Deadline accuracy | ≥ 90% | no missed due dates |
| Clean dumps (no error at all) | ≥ 60% | most dumps need no fixing |
| Warm p95 time per dump | ≤ 10 s | feels responsive |
| Peak memory / installed size | ≤ 1.5 GB / ≤ 600 MB | runs on an 8 GB student laptop |

Each dump is scored **correct** (clean), **incorrect** (usable output with at least one error), or **invalid**
(no usable output: broken JSON or a cut-off answer). A rate whose 95% confidence interval crosses its threshold is
reported as *inconclusive*, not as a pass.

# 3. Prototype, baseline and AI concepts

**Baseline (no AI).** `baseline.py` splits the dump into clauses and keeps those that start with an action verb
("call", "buy"), skipping feeling words. A cancel phrase ("scratch that", "nah") removes the task it mentions; a
clause repeating an earlier task's key word updates that task. `dates.py` applies calendar rules ("tomorrow" is
today plus one; a weekday is the next one after today).

**AI system.** Qwen3.5-0.8B is a small *language model*: a neural network trained to predict the next piece of
text, which can follow instructions in a prompt. It has about 0.8 billion weights. A *quantized* copy (weights
stored in about 4 bits) fits in 533 MB and runs on a laptop processor through llama.cpp. *Temperature 0* always
picks the most likely next token, so the same input gives the same output. *Constrained decoding* forces the output
into a JSON schema the app can read.

**Input-to-output flow (final version):**

| Stage | Input | Output |
|---|---|---|
| 1. Capture | the user's typed dump | dump text + today's date |
| 2. Model (prompt v3) | prompt + dump | per task: title, `when` (exact deadline words or null), source quote |
| 3. Date code | `when` + today's date | a calendar date or none |
| 4. Safeguard S1–S3 (Section 5) | tasks + dump | tasks shown ticked, shown unticked with a reason, or withheld |
| 5. Review screen | proposed tasks | only the tasks the user ticks are saved |

**Why this design.** Running on the device keeps private plans off any server and costs nothing per use. We tried
the stock model with a prompt first, as the cheapest option.

| Component | Key specification (full text in Appendix B) |
|---|---|
| AI prompt v1 (original) | "deadline: a date as YYYY-MM-DD only when a specific day is given… A weekday means the next one after today." Today's date is given in the prompt. |
| AI prompt v3 (final) | "when: copy the exact words that say which day the task is due. If the writer changes the day, copy the newest words. Most tasks have no day: then null. Never write a date yourself." |
| Other prompt rules (all versions) | one task per action, even if mentioned twice; leave out cancelled ideas; feelings are not tasks; a shopping list is one task; copy the exact source words |
| Model settings | Qwen3.5-0.8B Q4_K_M, llama.cpp b12844, temperature 0, seed 42, JSON schema, 512 output tokens (v3) |
| Baseline rules | ~90 action verbs; cancel phrases ("forget it", "scratch that", "nah", "never mind", "can wait"); feeling words ("tired", "stressed", "wish", "ugh"); key-word match for revisits |
| Date code | today/tonight = today; tomorrow = +1; weekday = next one after today; "december 15", "the 1st" = that date; the last day named wins |

**Implemented, simulated, proposed.** The baseline, the AI pipeline, the safeguard, the scoring and a side-by-side
demo page (`demo.py`) are implemented; no results are simulated. The brain-dump screen inside the app is
*proposed*; it exists only in the design prototype. Appendix A explains how to open and run the prototype.

# 4. Evaluation method and results

**Cases.** Each dump is tagged with the conditions it tests:

| Condition | Example |
|---|---|
| Ordinary use | "fix the bike tire" |
| Relative dates | "pay the water bill by december 10" |
| Conflicting instructions | "by friday… no wait, the tutor wants it thursday" |
| Cancelled ideas | "maybe learn guitar… nah guitar can wait" |
| Feelings, not tasks | "stressed about money again" |
| Revisits (one task mentioned twice) | "update my resume… for the resume add the internship" |
| Several actions in one sentence | "fold the laundry and put away the dishes" |

| Set | Dumps | Role |
|---|---|---|
| Dev | 15 | building and tuning both systems |
| Test | 40 | the stock run's failures here shaped the revision, so this is **not** a held-out set; one run of each final system |
| Fresh (reserved) | 20 | committed to git before any system ran on it; one run each; the only clean held-out evidence |

Expected outputs, scoring rules (`score.py`) and the decision rule (`PREREG-2.md`) were committed before the fresh
run: *Proceed* if the AI met every criterion and beat the baseline, *Modify* if it only beat the baseline, *Decline*
otherwise. Both systems got identical inputs and the same scorer. Every case, expected result and raw output is in
Appendices D–F.

**Worked example: tracing the conflicting-instruction case f16 through both systems.**

| Step | What happens |
|---|---|
| Input (Monday Dec 7) | "book the restaurant for wednesday. maybe a movie after, eh skip the movie. actually make the restaurant booking for thursday instead" |
| Expected | one task, *Book the restaurant*, due **Thu Dec 10**; "maybe a movie after" was cancelled |
| Baseline | finds "book the restaurant for wednesday"; "skip the movie" is a cancel phrase, so the movie is dropped; the third clause shares "restaurant", so it updates the date to Thursday → **Thu Dec 10. Correct.** |
| AI v1 raw | `{"title":"Book restaurant for Thursday","deadline":"2026-12-07"}`, `{"title":"Skip the movie","deadline":"2026-12-07"}` → wrong date, cancelled idea kept. **Incorrect.** |
| AI v3 raw | `{"title":"Book restaurant for Thursday","when":"Thursday","source_quote":"book the restaurant for thursday instead"}`; date code → Thu Dec 10 |
| Safeguard S3 | the quote is a paraphrase; its closest match is the *first* sentence, which does not contain "Thursday", so the date is removed → **no date. Incorrect.** |
| Score reasoning | the task is linked to the expected task (its quote overlaps the evidence), so it is not missed or invented; the only error is the date (expected 2026-12-10, got none), so the dump is not clean |

**Results on the reserved fresh set (20 dumps):**

| System | Correct | Incorrect | Invalid | Deadline accuracy | Invented tasks |
|---|---|---|---|---|---|
| Baseline (rules) | **17/20** | 3/20 | 0/20 | 100% (42/42) | 0/46 |
| AI, original prompt | 0/20 | 20/20 | 0/20 | 10% (4/40) | 4/51 |
| AI, revised, no safeguard | 4/20 | 16/20 | 0/20 | 44% (17/39) | 3/48 |
| AI, revised + safeguard | 11/20 | 9/20 | 0/20 | 92% (36/39) | 2/47 |

On the test set, which is not held out and so favours the revised AI: baseline 19/40 correct, final AI 9/40 (1 invalid). The AI missed fewer tasks (13/100 against
20/100) but invented far more (20/115 against 4/84). It took 6.5 s per dump (95th percentile 8.6 s) and 1.0–1.4 GB
of memory; the baseline took under 2 ms.

**Interpretation.** The rules were clearly better on our data, within limits. All dumps are synthetic (written with
Claude, checked by the team), and the rules were tuned on dev dumps in the same style as the fresh set, which favours
rules. The intervals are wide: 64–95% correct for the baseline, 34–74% for the AI. We do not know how either would
do on real users' longer, messier dumps, where the AI's lower miss rate might matter.

# 5. Failure and safeguard

**Failure A.** Deadlines were wrong in 89% of cases (stock run, test case t01). For "pay the electric bill by
thursday", written on Monday November 30, the model answered 2026-11-30, today's date, and it put the same date
on tasks with no deadline at all. The trace shows it copies the one date it can see in the prompt instead of
calculating. *Revision:* the model now copies the deadline words, and code does the calendar arithmetic.

**Failure B.** The model invented deadline words (dev case d01). For "fix the leaking tap" it returned
`when: "by thursday"`, words that appear in our prompt's examples but not in the dump.

*Safeguard:* code checks every task before the user sees it. We also removed the example words from the prompt (v3).

| Check | Rule | Effect |
|---|---|---|
| S1 | the task's quote is not in the dump | task withheld |
| S2 | a cancel word follows the quote in the same sentence | task shown unticked, "possibly cancelled" |
| S3 | the deadline words are not in the task's own sentence | deadline removed |

*Tested change:* on the fresh set, deadline accuracy rose from 44% to 92%. S3 removed 25 made-up deadlines and
S2 correctly flagged one cancelled idea. Our first version of S2 also checked the next sentence; on dev case d11 it
hid real tasks, so we narrowed it.

| AI v3, same raw outputs | Correct without safeguard | Correct with safeguard | Dumps fixed | Dumps broken |
|---|---|---|---|---|
| Dev (15) | 4 | 5 | 1 (d11) | 0 |
| Test (40) | 8 | 9 | 4 | 3 (t20, t22, t35) |
| Fresh (20) | 4 | 11 | 8 | 1 (f16) |

**Human authority.** Only the user can save a task. The system proposes and explains; it never schedules on its
own.

**Privacy and accessibility.** The model runs on the device, so dumps naming other people never leave it, and no
extra permissions are needed. The review screen must work with a keyboard and screen reader, use plain-language
flags, and show progress during the 7-second wait.

**Remaining risks.**

- S3 also removes *real* deadlines when the writer corrects the date in a later sentence. The AI was correct on
  0 of 4 fresh conflicting-instruction dumps; the baseline on 2.
- Split tasks and invented tasks still get through.
- We found that llama.cpp changes its output slightly when two requests run at the same time, so the app must
  send one at a time.

# 6. Recommendation: Decline

The pre-registered rule gives **Decline**: the AI was correct on 11/20 fresh dumps against the rules' 17/20, while
costing 587 MB of disk, about 1 GB of memory and several seconds per dump.

| Condition | Rule |
|---|---|
| Default | the rules convert every dump |
| Reconsider AI only if | it beats the rules on a fresh set of *real*, consented user dumps, with invented tasks ≤ 5% |
| Stop the AI if | invented tasks exceed 5% of user corrections; any task is saved without a tick; memory exceeds 1.5 GB on an 8 GB machine |
| When it fails | the user unticks or edits the task; the rules' output stays available |

**A belief the evidence changed:** we expected a language model to handle casual writing far better than
hand-written rules. On short dumps, rules plus good date code won, and the model's main contribution was new
kinds of errors.

**Unresolved limitation:** we have not tested real users' dumps, a larger model, or fine-tuning.

# 7. Limitations, constraints and costs

One test laptop (i7-8665U, 8 GB RAM, no GPU); short synthetic dumps, all written with Claude; one model size; a prepared
LoRA fine-tuning notebook was not run. There is no per-use fee; the costs are disk, memory, battery and waiting time.

# 8. Tools, sources and disclosure

- **System under test:** Qwen3.5-0.8B (Qwen team), Q4_K_M GGUF file by unsloth, run with llama.cpp release b12844.
- **Claude (Anthropic), through Claude Code:** helped write the benchmark, baseline, date code, safeguard, demo and
  scoring scripts; wrote the synthetic test cases (checked by the team); ran the evaluations; and drafted the
  evidence appendix and this report, which the team reviewed and edited.
- **Other tools:** Python with psutil; headless Chrome for screenshots; git for timestamps.

All AI outputs are real runs. Nothing is simulated or illustrative except the in-app screen, which is a design
prototype.

**Material reused:** the Follow-Through app and its design prototype, and the November 30 plan and 40-dump test set,
from an earlier project by [TEAM: member name].

**Added for this course:** the baseline, the date code, prompts v2 and v3, the safeguard, the dev and fresh sets,
all comparison runs, and the demo.

**References**

- Qwen Team. *Qwen3.5-0.8B model card.* Hugging Face. https://huggingface.co/Qwen/Qwen3.5-0.8B
- Gerganov, G., et al. *llama.cpp* (release b12844). https://github.com/ggml-org/llama.cpp
- Wilson, E. B. (1927). Probable inference, the law of succession, and statistical inference.
  *Journal of the American Statistical Association, 22*(158), 209–212.

# 9. Contributions and reflections

[TEAM: the rest of the report is ~1,330 words, so reflections can total ~450 (about 140 each for three members,
or 200 each for two) and stay under 1,800. Each member writes in their own words: their role in preparing test
cases, building the workflow, checking results and developing safeguards (including shared work); one thing a
specific result taught them; and what they would improve.]

**[Member 1]:** Contribution: … Reflection: …

**[Member 2]:** Contribution: … Reflection: …

**[Member 3, if any]:** Contribution: … Reflection: …

**Appendices** (submitted as separate documents): **A.** Evidence appendix: plan, checkpoints, failure record,
revision, results. **B.** System specifications: settings, prompts, schemas, full source code, plans as written.
**C.** Result totals. **D–F.** Every fresh, test and dev case with its expected result, every system's raw output,
and its score and explanation. **Screenshots 01–05.**
