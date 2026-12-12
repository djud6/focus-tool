"""Run a GGUF model over the brain-dump test set with llama-server and record outputs, latency and memory.

Usage: python run_bench.py --model vendor/models/Qwen3.5-0.8B-Q4_K_M.gguf --name stock-q4
       python run_bench.py --model ... --name v2-dev --data data/dev.json --prompt v2

Prompt v2 (PREREG-2.md) also writes runs/<name>-nosafe.json: the same model output with dates resolved
but without the safeguard, so the safeguard's effect can be scored on its own.
"""
import argparse
import datetime as dt
import hashlib
import json
import pathlib
import subprocess
import time
import urllib.request

import psutil

import dates
from safeguard import SAFEGUARD_VERSION, safeguard

HERE = pathlib.Path(__file__).parent
SERVER = HERE / "vendor" / "llama.cpp" / "llama-server.exe"
PORT = 8091
PROMPT_VERSION = "v1"

SYSTEM_PROMPT = """You turn a messy brain dump into a clean task list.
Today is {weekday}, {date}.

Rules:
- One task per distinct action. If the writer mentions the same task again later, it is still one task.
- If the writer drops or cancels an idea, leave it out.
- Feelings, complaints and wishes are not tasks.
- A shopping list is one task.
- deadline: a date as YYYY-MM-DD only when a specific day is given (today, tonight, tomorrow, a weekday, or a date). A weekday means the next one after today. If the deadline changes, use the latest one. Otherwise null.
- title: a short imperative phrase.
- source_quote: copy the exact words from the brain dump where the task is mentioned."""

SCHEMA = {
    "type": "object",
    "properties": {
        "tasks": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "title": {"type": "string"},
                    "deadline": {"anyOf": [{"type": "string", "pattern": "^[0-9]{4}-[0-9]{2}-[0-9]{2}$"}, {"type": "null"}]},
                    "source_quote": {"type": "string"},
                },
                "required": ["title", "deadline", "source_quote"],
            },
        }
    },
    "required": ["tasks"],
}

# v2: the model copies the deadline words; dates.py turns them into a date (the v1 failure was date arithmetic).
SYSTEM_PROMPT_V2 = """You turn a messy brain dump into a clean task list.

Rules:
- One task per distinct action. If the writer mentions the same task again later, it is still one task.
- If the writer drops or cancels an idea ("forget it", "scratch that", "never mind", "nah"), leave it out.
- Feelings, complaints and wishes are not tasks.
- A shopping list is one task.
- title: a short imperative phrase.
- when: copy the exact words that say which day the task is due, for example "by thursday", "tomorrow", "december 15". If the writer changes the day, copy the newest words. If no day is given, null. Never write a date yourself.
- source_quote: copy the exact words from the brain dump where the task is mentioned."""

# v3: v2 without the example day words, which v2 copied into tasks that had no day (runs/v2-dev.json).
SYSTEM_PROMPT_V3 = SYSTEM_PROMPT_V2.replace(
    ', for example "by thursday", "tomorrow", "december 15"', "").replace(
    "If no day is given, null.", "Most tasks have no day: then null.")

SCHEMA_V2 = {
    "type": "object",
    "properties": {
        "tasks": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "title": {"type": "string"},
                    "when": {"anyOf": [{"type": "string"}, {"type": "null"}]},
                    "source_quote": {"type": "string"},
                },
                "required": ["title", "when", "source_quote"],
            },
        }
    },
    "required": ["tasks"],
}

def resolve_dates(tasks, ref):
    out = []
    for t in tasks:
        when = t.get("when")
        out.append({"title": t.get("title", ""), "deadline": dates.resolve(when, ref), "when": when,
                    "source_quote": t.get("source_quote", "")})
    return out


def post(path, body, timeout=600):
    req = urllib.request.Request(
        f"http://127.0.0.1:{PORT}{path}",
        data=json.dumps(body).encode(),
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return json.loads(r.read())


def wait_healthy(proc, timeout=300):
    start = time.perf_counter()
    while time.perf_counter() - start < timeout:
        if proc.poll() is not None:
            raise RuntimeError("llama-server exited during startup; see the log")
        try:
            with urllib.request.urlopen(f"http://127.0.0.1:{PORT}/health", timeout=2) as r:
                if r.status == 200:
                    return
        except Exception:
            pass
        time.sleep(0.1)
    raise TimeoutError("llama-server did not become healthy")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def messages(case, prompt="v1"):
    ref = dt.date.fromisoformat(case["ref"])
    if prompt in ("v2", "v3"):
        system = SYSTEM_PROMPT_V2 if prompt == "v2" else SYSTEM_PROMPT_V3
    else:
        system = SYSTEM_PROMPT.format(weekday=ref.strftime("%A"), date=ref.isoformat())
    return [{"role": "system", "content": system}, {"role": "user", "content": case["text"]}]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", required=True)
    ap.add_argument("--name", required=True)
    ap.add_argument("--data", default=str(HERE / "data" / "test.json"))
    ap.add_argument("--threads", type=int, default=4)
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--prompt", choices=["v1", "v2", "v3"], default=PROMPT_VERSION)
    args = ap.parse_args()
    v2 = args.prompt in ("v2", "v3")  # copy-the-words prompts: dates resolved in code, then the safeguard

    cases = json.loads(pathlib.Path(args.data).read_text(encoding="utf-8"))
    if args.limit:
        cases = cases[: args.limit]
    runs = HERE / "runs"
    runs.mkdir(exist_ok=True)
    log = open(runs / f"{args.name}.server.log", "w", encoding="utf-8")

    version = subprocess.run([str(SERVER), "--version"], capture_output=True, text=True)
    cmd = [
        str(SERVER), "-m", args.model, "-c", "4096", "-t", str(args.threads),
        "--temp", "0", "--seed", "42", "--port", str(PORT), "--jinja", "--reasoning", "off",
    ]
    free_ram_mb = psutil.virtual_memory().available / 2**20

    t0 = time.perf_counter()
    proc = subprocess.Popen(cmd, stdout=log, stderr=subprocess.STDOUT)
    try:
        wait_healthy(proc)
        load_s = time.perf_counter() - t0
        ps = psutil.Process(proc.pid)

        results = []
        for i, case in enumerate(cases):
            body = {
                "messages": messages(case, args.prompt),
                "temperature": 0,
                "seed": 42,
                "max_tokens": 512 if v2 else 1024,
                "response_format": {"type": "json_schema", "json_schema": {
                    "name": "tasks", "schema": SCHEMA_V2 if v2 else SCHEMA}},
            }
            start = time.perf_counter()
            resp, error = {}, None
            try:
                resp = post("/v1/chat/completions", body, timeout=120)
            except Exception as e:  # a timeout or server error is an invalid output, not a crash
                error = repr(e)
            wall_s = time.perf_counter() - start
            content = (resp.get("choices") or [{}])[0].get("message", {}).get("content") or ""
            try:
                parsed = json.loads(content)
            except json.JSONDecodeError:
                parsed = None
            result = {
                "id": case["id"],
                "raw": content,
                "parsed": parsed,
                "error": error,
                "finish_reason": (resp.get("choices") or [{}])[0].get("finish_reason"),
                "wall_s": round(wall_s, 3),
                "timings": resp.get("timings"),
                "usage": resp.get("usage"),
            }
            if v2 and parsed:
                ref = dt.date.fromisoformat(case["ref"])
                resolved = resolve_dates(parsed.get("tasks", []), ref)
                keep, flagged, withheld = safeguard(case["text"], resolved, ref)
                result.update(model_tasks=resolved, parsed={"tasks": keep}, flagged=flagged, withheld=withheld)
            results.append(result)
            n = len(parsed["tasks"]) if parsed else f"INVALID {error or ''}"
            print(f"{case['id']}: {wall_s:5.2f}s  tasks={n}", flush=True)

        mem = ps.memory_info()
        meta = {
            "name": args.name,
            "model": args.model,
            "model_sha256": sha256(args.model),
            "model_bytes": pathlib.Path(args.model).stat().st_size,
            "llama_version": (version.stdout + version.stderr).strip().splitlines()[-2:],
            "command": cmd,
            "prompt_version": args.prompt,
            "safeguard": SAFEGUARD_VERSION if v2 else None,
            "data": args.data,
            "threads": args.threads,
            "free_ram_mb_at_start": round(free_ram_mb),
            "load_s": round(load_s, 3),
            "cold_first_answer_s": round(load_s + results[0]["wall_s"], 3),
            "peak_working_set_mb": round(mem.peak_wset / 2**20, 1),
            "peak_pagefile_mb": round(mem.peak_pagefile / 2**20, 1),
            "run_at": dt.datetime.now().isoformat(timespec="seconds"),
        }
    finally:
        proc.terminate()
        proc.wait(timeout=30)
        log.close()

    out = runs / f"{args.name}.json"
    out.write_text(json.dumps({"meta": meta, "results": results}, indent=1), encoding="utf-8")
    if v2:
        nosafe = [{**r, "parsed": {"tasks": r["model_tasks"]}} if r.get("model_tasks") is not None else r for r in results]
        (runs / f"{args.name}-nosafe.json").write_text(
            json.dumps({"meta": {**meta, "name": f"{args.name}-nosafe", "safeguard": False}, "results": nosafe}, indent=1),
            encoding="utf-8")
    print(json.dumps(meta, indent=1))
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
