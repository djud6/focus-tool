# %% [markdown]
# # LoRA fine-tune: Qwen3.5-0.8B for brain dump → tasks
# **Colab:** Runtime → Change runtime type → **T4 GPU**. Upload `train.jsonl` to the Files panel (left sidebar).
# **Kaggle:** Accelerator **GPU T4 x2**, Internet **on**, add the dataset holding `train.jsonl` with "+ Add Input".

# %%
!pip install -q -U transformers peft trl accelerate
!nvidia-smi --query-gpu=name,memory.total --format=csv

# %%
import glob, json, os, shutil, torch
from datasets import Dataset
from transformers import AutoTokenizer
from huggingface_hub import snapshot_download

BASE = "Qwen/Qwen3.5-0.8B"
ON_KAGGLE = os.path.isdir("/kaggle/working") and not os.path.isdir("/content")
OUT = "/kaggle/working" if ON_KAGGLE else "/content"
TRAIN = (glob.glob("/kaggle/input/**/train.jsonl", recursive=True) + glob.glob("/content/**/train.jsonl", recursive=True))[0]
rows = [json.loads(l) for l in open(TRAIN)]
tok = AutoTokenizer.from_pretrained(BASE)

def to_text(r):
    prompt = tok.apply_chat_template(r["prompt"], tokenize=False, add_generation_prompt=True, enable_thinking=False)
    return {"prompt": prompt, "completion": r["completion"][0]["content"] + "<|im_end|>\n"}

ds = Dataset.from_list([to_text(r) for r in rows]).shuffle(seed=0)
print(len(ds), "examples")
print(ds[0]["prompt"] + ds[0]["completion"])

# %%
from transformers import AutoModelForImageTextToText, AutoModelForCausalLM
try:
    model = AutoModelForImageTextToText.from_pretrained(BASE, dtype=torch.float32)
except Exception as e:
    print("falling back to AutoModelForCausalLM:", e)
    model = AutoModelForCausalLM.from_pretrained(BASE, dtype=torch.float32)
model.to("cuda")

# %%
from peft import LoraConfig
from trl import SFTConfig, SFTTrainer

lora = LoraConfig(r=16, lora_alpha=32, lora_dropout=0.05, target_modules="all-linear", task_type="CAUSAL_LM")
cfg = SFTConfig(
    output_dir="out", num_train_epochs=2, per_device_train_batch_size=8, gradient_accumulation_steps=2,
    learning_rate=2e-4, lr_scheduler_type="cosine", warmup_steps=4, logging_steps=5,
    fp16=True, max_length=1024, completion_only_loss=True, report_to="none", save_strategy="no", seed=0,
)
trainer = SFTTrainer(model=model, args=cfg, train_dataset=ds, processing_class=tok, peft_config=lora)
trainer.train()

# %%
# Quick look at two training prompts before merging
m = trainer.model.eval()
for r in rows[:2]:
    p = to_text(r)["prompt"]
    ids = tok(p, return_tensors="pt").to("cuda")
    with torch.no_grad(), torch.autocast("cuda", dtype=torch.float16):
        out = m.generate(**ids, max_new_tokens=300, do_sample=False)
    print(tok.decode(out[0][ids["input_ids"].shape[1]:], skip_special_tokens=True))
    print("want:", r["completion"][0]["content"], "\n")

# %%
merged = trainer.model.merge_and_unload().to(torch.bfloat16)
merged.save_pretrained("merged", safe_serialization=True)
tok.save_pretrained("merged")
# Copy the processor and template files the converter expects, without overwriting the merged weights.
src = snapshot_download(BASE, allow_patterns=["*.json", "*.jinja", "*.txt"])
for f in os.listdir(src):
    if not os.path.exists(os.path.join("merged", f)):
        shutil.copy(os.path.join(src, f), "merged")
print(os.listdir("merged"))

# %%
!git clone -q --depth 1 --branch b12844 https://github.com/ggml-org/llama.cpp
!pip install -q ./llama.cpp/gguf-py
!python llama.cpp/convert_hf_to_gguf.py merged --outtype bf16 --outfile {OUT}/tuned-bf16.gguf
!ls -la {OUT}/*.gguf

# %%
# Colab: copy the file to Google Drive (a browser download of 1.5 GB often fails). Kaggle: use the Output panel.
if not ON_KAGGLE:
    from google.colab import drive
    drive.mount("/content/drive")
    shutil.copy(f"{OUT}/tuned-bf16.gguf", "/content/drive/MyDrive/tuned-bf16.gguf")
    print("saved to My Drive/tuned-bf16.gguf")
