# How to inspect and reproduce

Everything lives in `ml/brain-dump/`. Raw outputs are already saved in `runs/`, so you can check the scores
without running a model.

## 1. Check the scores from the saved raw outputs (no model needed, ~1 s)
```
pip install psutil
python score.py runs/baseline-fresh.json --data data/fresh.json
python score.py runs/v3-fresh.json --data data/fresh.json
python make_appendix.py            # rebuilds course/records.md (appendices B-F)
```
`runs/<name>.json` holds each system's raw output for every case. `score.py` turns it into `runs/<name>.score.json`
and a readable `runs/<name>.report.md`.

## 2. Re-run the baseline (no model needed, deterministic)
```
python baseline.py --name baseline-fresh --data data/fresh.json
```

## 3. Re-run the AI (Windows, ~5 minutes for 20 cases on a 4-core laptop)
1. Download llama.cpp release `b12844` (Windows x64 CPU build) and unzip it into `vendor/llama.cpp/`.
2. Download `Qwen3.5-0.8B-Q4_K_M.gguf` from the unsloth Qwen3.5-0.8B GGUF repository on Hugging Face into
   `vendor/models/`. Check sha256 `bd258782e35f7f458f8aced1adc053e6e92e89bc735ba3be89d38a06121dc517`.
3. Run:
   ```
   python run_bench.py --model vendor/models/Qwen3.5-0.8B-Q4_K_M.gguf --name v3-fresh --data data/fresh.json --prompt v3
   ```
   Settings: temperature 0, seed 42, JSON-schema-constrained output, thinking off, 4 threads, 4096 context.
   The output should match `runs/v3-fresh.json` apart from timings.

## 4. Try your own brain dump
```
python demo.py        # then open http://127.0.0.1:8000
```
The demo shows the rule baseline and the AI side by side, with the safeguard's flags.

## Where each piece is
| What | File |
|---|---|
| Original plan and pass criteria (checkpoint 1) | `PREREG.md` (2026-11-30), `PREREG-2.md` (2026-12-11, before any fresh run) |
| Test cases and expected outputs | `data/dev.json` (15, development), `data/test.json` (40), `data/fresh.json` (20, reserved) |
| Scoring rules | `score.py` |
| Baseline rules | `baseline.py` (rules version b2), `dates.py` |
| AI prompts v1, v2, v3, and settings | `run_bench.py` |
| Safeguard | `safeguard.py` (s1 = first version, s2 = revised) |
| Recorded failure (checkpoint 2) | `runs/stock-q4.report.md` (dates), `runs/v2-dev.json` (invented "when" words) |
| Revision results (checkpoint 3) | `runs/v2-dev-nosafe`, `v2-dev-s1`, `v2-dev`, `v3-dev` (`.report.md` for each) |
| Fresh evaluation | `runs/baseline-fresh`, `v1-fresh`, `v3-fresh-nosafe`, `v3-fresh` |
| Git history (shows the order things were done in) | `git log -- ml/brain-dump` |
