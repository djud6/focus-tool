# Pre-registration addendum: baseline comparison and revision

Written 2026-12-11, **before any system was run on `data/fresh.json`**, and before the rule-based baseline
or the revised AI design were built. The original plan in `PREREG.md` (2026-11-30) still holds; this adds to it.

## Why an addendum
The stock model failed every quality criterion on `data/test.json` (`runs/stock-q4.report.md`). Those failures were
read to find the cause, so the test set is no longer unseen. A new reserved set, `data/fresh.json` (20 dumps,
45 gold tasks, same tags and scoring), is the final evaluation. Like the other sets, it was written by Claude (an LLM)
and checked by the project author.

## Case sets
| Set | Dumps | Use |
|---|---|---|
| `dev.json` | 15 | Building and tuning both the baseline and the revised AI. Can be looked at freely. |
| `test.json` | 40 | Stock run 1 (done, used to find the failure). One more run of each final system (prereg run 2). |
| `fresh.json` | 20 | Reserved. Each final system runs on it once. No changes after that run. |

## Systems compared (same inputs, same scorer)
1. **Baseline (no AI)**, `baseline.py`: split the dump into clauses, keep clauses that look like actions
   (a verb list and "need to / have to" cues), drop clauses with cancel words ("forget", "scratch that", "never mind"),
   and drop clauses with feeling words. Deadlines come from `dates.py`.
2. **AI v1 (stock)**: `run_bench.py` with prompt v1. The model writes the date itself.
3. **AI v2 (revised)**: the model copies the deadline words (`when`, e.g. "by thursday", or null) and `dates.py`
   turns them into a date. Output is capped at 512 tokens.
   **Safeguard**: a task is withheld when its source quote is not found in the dump. A task is flagged
   "check this" when a cancel word appears after its quote. Every task goes to the review screen, where the user
   must tick it before it is saved.

## Scoring
Task-level metrics and pass criteria are unchanged (`score.py`). Per dump, the outcome is:
- **Correct**: a clean dump, meaning no missed, invented, merged or split task and every matched deadline right.
- **Incorrect**: valid output, but not clean.
- **Invalid**: no usable output (unparseable JSON, schema violation, server error or timeout).

Totals are reported as counts over the number of dumps, for example 12/20.

## Decision rule for the recommendation
- **Proceed**: AI v2 meets every pass criterion on `fresh.json` *and* beats the baseline on clean-dump rate.
- **Modify**: AI v2 beats the baseline on clean-dump rate but misses at least one pass criterion.
- **Decline**: AI v2 does not beat the baseline on clean-dump rate.
