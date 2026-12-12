"""Run a GGUF model over the brain-dump test set with llama-server and record outputs, latency and memory.

Usage: python run_bench.py --model vendor/models/Qwen3.5-0.8B-Q4_K_M.gguf --name stock-q4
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


def messages(case):
    ref = dt.date.fromisoformat(case["ref"])
    system = SYSTEM_PROMPT.format(weekday=ref.strftime("%A"), date=ref.isoformat())
    return [{"role": "system", "content": system}, {"role": "user", "content": case["text"]}]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", required=True)
    ap.add_argument("--name", required=True)
    ap.add_argument("--data", default=str(HERE / "data" / "test.json"))
    ap.add_argument("--threads", type=int, default=4)
    ap.add_argument("--limit", type=int, default=0)
    args = ap.parse_args()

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
                "messages": messages(case),
                "temperature": 0,
                "seed": 42,
                "max_tokens": 1024,
                "response_format": {"type": "json_schema", "json_schema": {"name": "tasks", "schema": SCHEMA}},
            }
            start = time.perf_counter()
            resp = post("/v1/chat/completions", body)
            wall_s = time.perf_counter() - start
            content = resp["choices"][0]["message"].get("content") or ""
            try:
                parsed = json.loads(content)
            except json.JSONDecodeError:
                parsed = None
            results.append({
                "id": case["id"],
                "raw": content,
                "parsed": parsed,
                "wall_s": round(wall_s, 3),
                "timings": resp.get("timings"),
                "usage": resp.get("usage"),
            })
            n = len(parsed["tasks"]) if parsed else "PARSE-FAIL"
            print(f"{case['id']}: {wall_s:5.2f}s  tasks={n}", flush=True)

        mem = ps.memory_info()
        meta = {
            "name": args.name,
            "model": args.model,
            "model_sha256": sha256(args.model),
            "model_bytes": pathlib.Path(args.model).stat().st_size,
            "llama_version": (version.stdout + version.stderr).strip().splitlines()[-2:],
            "command": cmd,
            "prompt_version": PROMPT_VERSION,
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
    print(json.dumps(meta, indent=1))
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
