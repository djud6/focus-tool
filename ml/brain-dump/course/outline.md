# Report and presentation outline (facts to write from, not finished text)

The report has to be in your team's own words (1,200–1,800 words). This maps each required section to the evidence
and gives a word budget. Numbers are from `evidence-appendix.md`.

## Report sections

| # | Section (rubric) | Words | Facts and evidence to use |
|---|---|---|---|
| 1 | Problem, users, stakeholders (C1) | 150 | Users: students and people who stall at planning. Stakeholders: the user; people whose names and plans appear in dumps (privacy); the app maker (support load if tasks are wrong); instructors and employers (missed deadlines). |
| 2 | Task boundary, excluded uses, success criteria (C1) | 150 | Does: propose tasks, deadline, quote. Doesn't: save or schedule without a tick, send text off the device, invent dates, keep feelings or cancelled ideas. The 9 pass criteria, and correct/incorrect/invalid per dump. |
| 3 | Prototype, baseline, AI concepts, flow (C2) | 300 | Flow: dump → model (JSON schema) → date code → safeguard → review screen → user ticks. Concepts to explain in your own words: small language model, quantisation (533 MB), temperature 0, constrained (schema) decoding, why a 0.8B model is bad at calendar arithmetic, hallucination (the made-up "when" words). Baseline: clause rules, cancel words, shared date code. Implemented: everything in `ml/brain-dump`, plus the demo. Proposed: the real app screen (design prototype only). |
| 4 | Method, results, interpretation (C3) | 350 | Three case sets and their roles; pre-registered before each run (commit dates). Fresh results table: baseline 17/20, AI 11/20, AI v1 0/20. Results by failure condition. Invalid outputs: 0 on fresh, 1 on test. Uncertainty: synthetic data, same writer, wide intervals. |
| 5 | Failure and safeguard (C4) | 250 | Failure A (dates, t01 trace) → fix (code does dates). Failure B (copied prompt examples, d01) → S3, plus prompt v3. Safeguard before/after: 44% → 92% deadlines, 4 → 11 correct dumps. Human authority: the user ticks every task. Remaining risks: S3 removes real changed dates (f07, f16); split tasks; batching changed outputs. Privacy: runs on the device, nothing uploaded. Accessibility: the review screen needs keyboard and screen-reader support; reading speed; 7 s wait. |
| 6 | Recommendation (C5) | 200 | Pre-registered rule gives **Decline** (11/20 < 17/20). Costs: +587 MB install, ~1–1.4 GB RAM, 6–9 s per dump vs <2 ms. Stop conditions, for example: invented rate above 5% on real dumps, or any task saved without a tick. When it fails: the user edits or unticks; the rules stay the default. Possible future use: a "suggest more" fallback where the AI's lower miss rate on the test set might help. |
| 7 | Limitations, constraints, costs (C5) | 100 | 8 GB laptop, no GPU; synthetic short dumps; 20 fresh cases; one model size tested; LoRA not tried. |
| 8 | References and tool disclosure (C6) | refs excluded | See below. |
| 9 | Contributions and reflections (C7) | 100–150 each | Each member writes their own: what the evidence taught them, and what they'd improve. Belief changed by the evidence: candidates are "AI would beat rules on messy text" and "a safeguard fixes the model". |
| 10 | Reused material | 50 | Reused: the app and its design prototype (earlier personal project), the original prereg and test set (2026-11-30). New for this course: baseline, date code, prompts v2/v3, safeguard, dev and fresh sets, all evaluation runs, demo. |

## Tool disclosure (facts)
- **System under test:** Qwen3.5-0.8B (Alibaba Qwen team), Q4_K_M GGUF by unsloth, run with llama.cpp b12844.
- **Claude (Anthropic) in Claude Code:** wrote the benchmark, baseline, date code, safeguard, demo and scripts;
  wrote the synthetic test cases; ran the evaluations; drafted the evidence appendix. *Check your course's AI-use
  policy and state this exactly.*
- Python 3.14, psutil; headless Chrome for screenshots; git for timestamps.

## References to cite
- Qwen3.5 model card (Hugging Face, Qwen/Qwen3.5-0.8B) and the unsloth GGUF page.
- llama.cpp (github.com/ggml-org/llama.cpp), release b12844; its JSON-schema/grammar docs for constrained output.
- Wilson score interval (Wilson, 1927, *JASA* 22:209–212).

## Recording plan (6–7 min, everyone on camera, one computer)
| Time | Who | Content | Show |
|---|---|---|---|
| 0:00–0:45 | A | Problem, users, what it must not do | design prototype brain-dump screen |
| 0:45–2:00 | A | Trace one case through both systems (f08) | `demo.py` live, or screenshot 04 |
| 2:00–3:00 | B | Fair comparison: case sets, pre-registration, scoring rule; explain one score (f16: why "no date" is wrong, and how deadline accuracy is calculated) | `runs/v3-fresh.report.md` |
| 3:00–4:30 | B | Failures A and B and the safeguard, before/after numbers | t01 and d01 traces; dev table |
| 4:30–5:30 | C | **Conflicting case** f16: both systems' answers; then the one-detail change (screenshot 03) | screenshots 02, 03 |
| 5:30–6:45 | C | Fresh results, Decline, costs, stop conditions, what would change your mind | results table |

**Practise the instructor question** ("change one detail, predict, explain"). Prepared example: move the
correction into the first sentence of f16. Prediction: S3 keeps "Thursday", so the AI gets the date right.
What really happened: the date was right, but the AI split the task and turned "skip the movie" into a task
(screenshot 03). The baseline didn't change. That supports Decline: fixing one weakness exposed another.
Have a second one ready, for example adding "by friday" to a task with no date.
