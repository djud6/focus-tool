# Pre-registration: brain dump → tasks benchmark

Written 2026-11-30, **before any model output on `data/test.json` was seen.**

## What is tested
- Feature: turn a messy text brain dump into a list of editable tasks (title, deadline or null, source quote).
- Model: Qwen3.5-0.8B, unsloth `Qwen3.5-0.8B-Q4_K_M.gguf`
  (sha256 `bd258782e35f7f458f8aced1adc053e6e92e89bc735ba3be89d38a06121dc517`, 532,517,120 bytes).
- Runtime: llama.cpp `b12844`, CPU x64 build, `llama-server`, temperature 0, seed 42, thinking disabled,
  JSON-schema constrained output.
- Machine: i7-8665U (4 cores / 8 threads), 7.8 GB RAM, no discrete GPU, Windows 11.
- Prompt: `PROMPT_VERSION = "v1"` in `run_bench.py`, fixed before the first test run.

## Test set
40 dumps in `data/test.json`, 100 gold tasks, written by Claude (an LLM) and checked by the project author.
Tags: `revisit`, `deadline_change`, `dropped`, `multi`, `non_task`, `relative_date`, `plain`.
The test set is never used for training or for prompt tuning; prompt changes are made on a separate dev set.

**Limitation:** the dumps are synthetic. Results are provisional until checked on real dumps.

## Metrics (defined in `score.py`)
- **Missed rate**: gold tasks with no linked prediction ÷ gold tasks.
- **Invented rate**: predictions linked to no gold task (includes ungrounded quotes, dropped ideas, venting) ÷ predictions.
- **Merge errors**: predictions linked to 2+ gold tasks. **Split errors**: gold tasks linked to 2+ predictions.
- **Deadline accuracy**: exact date match (null = null counts) over 1:1 matched tasks.
- **Clean-dump rate**: dumps with no missed, invented, merge or split error and every matched deadline correct.
- **Latency**: warm median and p95 per dump; cold = server start → first answer.
- **Peak memory**: peak working set of `llama-server`.
- **Size**: model file + the runtime files needed to run it.

## Pass criteria
| Metric | Pass if |
|---|---|
| Invented rate | ≤ 5% |
| Missed rate | ≤ 10% |
| Merge + split errors | ≤ 10% of dumps |
| Deadline accuracy | ≥ 90% |
| Clean-dump rate | ≥ 60% |
| Warm p95 latency | ≤ 10 s |
| Cold start to first answer | ≤ 30 s |
| Peak working set | ≤ 1.5 GB |
| Installed size | ≤ 600 MB |

Rates are reported with Wilson 95% intervals. With 40 dumps the intervals are wide, so a metric whose
interval crosses its threshold is reported as **inconclusive**, not as a pass.

## Decision rule
1. Stock passes everything → ship stock, no fine-tuning.
2. Stock fails → fix the prompt using the dev set only, then run the test set again (at most 3 test runs in total).
3. Still fails with one recurring error type (≥ 40% of failed dumps) → LoRA fine-tune on separate training data,
   export to the same Q4_K_M, and compare on this same test set.
