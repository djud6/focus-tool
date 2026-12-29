# Fine-tune and evaluate deadline extraction

This experiment starts from Qwen3.5-0.8B and trains it to copy deadline words instead of calculating dates. It uses the same v3 prompt and schema as `run_bench.py --prompt v3`. The synthetic training set is generated from templates; it is not a substitute for diverse, reviewed real-world examples.

## Train in Colab

1. Upload `train_v3_colab.ipynb` to Colab and select a T4 GPU runtime.
2. Upload `data/train-v3.jsonl` to `/content` using the Files panel.
3. Run the cells in order. The final cell copies `tuned-v3-bf16.gguf` and `tuned-v3-q4_k_m.gguf` to Google Drive. The notebook checks that the Q4 file is below 1,000,000,000 bytes. The BF16 file is kept for comparison and will be larger.
4. Copy the two files into `vendor/models/` on the Windows PC. Do not overwrite existing model files.

To regenerate the same dataset, install `psutil` and run from this folder:

```powershell
python gen_train.py --n 1500 --seed 12 --out data/train-v3.jsonl
```

## Evaluate on the development set

From this folder, with `psutil` installed and `vendor/llama.cpp/llama-server.exe` present:

```powershell
python run_bench.py --model vendor/models/tuned-v3-bf16.gguf --name tuned-v3-bf16-dev --data data/dev.json --prompt v3
python score.py runs/tuned-v3-bf16-dev.json --data data/dev.json
python run_bench.py --model vendor/models/tuned-v3-q4_k_m.gguf --name tuned-v3-q4-dev --data data/dev.json --prompt v3
python score.py runs/tuned-v3-q4-dev.json --data data/dev.json
```

Compare the reports with `runs/v3-dev.report.md` (stock Q4 with the same prompt and safeguards) and `runs/baseline-dev.report.md` (rules). Compare the two tuned runs to assess quantization, including file size, accuracy, latency, and memory. The dev set has been used for development, so it is not a final independent evaluation. Use a newly collected, independently reviewed holdout after selecting the final design; the existing test and fresh sets have already been inspected in earlier experiments.

The current safeguard can discard a correct deadline correction in a different sentence from the task's source quote. Inspect both `*-nosafe.json` and the safeguarded results when diagnosing errors. Training does not remove the need for user review before tasks are saved.
