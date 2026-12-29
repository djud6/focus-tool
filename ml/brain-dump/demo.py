"""Side-by-side demo: the app's "Plan · Brain dump → Review tasks" step, rule baseline vs AI (prompt v3 + safeguard).

Usage: python demo.py            then open http://127.0.0.1:8000
Starts its own llama-server on port 8092 if the model and llama.cpp are in vendor/; without them, the rules
work and the AI panel says the model is missing. Uses the same code as the benchmark (baseline.py, run_bench.py,
safeguard.py), so what the demo shows is what was scored.

On the page: "Show" switches between both systems, rules only and AI only; "Safeguard" turns s2 on or off
for the AI; "Load a saved case" fills in the text and date of any case from data/.
"""
import datetime as dt
import html
import http.server
import json
import pathlib
import subprocess
import threading
import time
import urllib.parse
import urllib.request

import baseline
import run_bench
from safeguard import safeguard

HERE = pathlib.Path(__file__).parent
MODEL = HERE / "vendor" / "models" / "Qwen3.5-0.8B-Q4_K_M.gguf"
LLAMA_PORT, PORT = 8092, 8000
# One model call at a time: llama.cpp batches parallel requests, which changes its output slightly.
MODEL_LOCK = threading.Lock()
CASES = {c["id"]: c for f in ("dev", "test", "fresh") for c in json.loads((HERE / "data" / f"{f}.json").read_text(encoding="utf-8"))}
MODES = {"both": "Both side by side", "rules": "Rules only (no AI)", "ai": "AI only"}
EXAMPLE = ("maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic "
           "right now, no. actually the salon is full saturday so book it for tuesday")

CSS = """
:root{--bg:#f7f7f3;--surface:#fffefa;--surface2:#f0f2ec;--text:#26352e;--muted:#718078;--line:#e1e7de;
--accent:#5d8669;--accentWash:#e6f0e8;--warning:#bb8a50;--warningWash:#f8efe2;--r:12px}
body{margin:0;background:var(--bg);color:var(--text);font:14px 'Segoe UI Variable','Segoe UI',system-ui,sans-serif}
main{max-width:1180px;margin:0 auto;padding:28px 16px}
h1{font-size:26px;margin:0 0 4px}h2{font-size:16px;margin:0 0 4px}
.sub,.muted{color:var(--muted)}.small{font-size:12px}
.card{background:var(--surface);border:1px solid var(--line);border-radius:var(--r);padding:20px;margin-top:14px}
textarea{width:100%;box-sizing:border-box;min-height:90px;font:15px inherit;font-family:inherit;padding:12px;
border:1px solid var(--line);border-radius:9px;background:#fff;color:var(--text)}
.row{display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin-top:12px}
select,input[type=date]{padding:8px;border:1px solid var(--line);border-radius:8px;font-family:inherit}
button{background:var(--accent);color:#fff;border:0;border-radius:9px;padding:10px 16px;font-weight:650;cursor:pointer}
.cols{display:grid;grid-template-columns:1fr 1fr;gap:14px}@media(max-width:800px){.cols{grid-template-columns:1fr}}
.task{display:grid;grid-template-columns:22px 1fr auto;gap:10px;padding:11px 0;border-bottom:1px solid var(--line)}
.task:last-child{border-bottom:0}.due{font-weight:600;white-space:nowrap}
.quote{color:var(--muted);font-size:12px;margin-top:3px}
.flag{background:var(--warningWash);border-radius:8px;padding:2px 8px;margin-top:5px;font-size:12px;color:#7a5626;display:inline-block}
.badge{font-size:11px;background:var(--accentWash);border-radius:20px;padding:3px 9px;margin-left:6px;font-weight:600}
.withheld{opacity:.55;text-decoration:line-through}
"""


def llama_ready():
    try:
        with urllib.request.urlopen(f"http://127.0.0.1:{LLAMA_PORT}/health", timeout=2) as r:
            return r.status == 200
    except Exception:
        return False


def ai_tasks(text, ref, guard=True):
    body = {"messages": run_bench.messages({"text": text, "ref": ref.isoformat()}, "v3"), "temperature": 0,
            "seed": 42, "max_tokens": 512,
            "response_format": {"type": "json_schema", "json_schema": {"name": "tasks", "schema": run_bench.SCHEMA_V2}}}
    req = urllib.request.Request(f"http://127.0.0.1:{LLAMA_PORT}/v1/chat/completions", data=json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"})
    with MODEL_LOCK:
        start = time.perf_counter()
        with urllib.request.urlopen(req, timeout=120) as r:
            content = json.loads(r.read())["choices"][0]["message"].get("content") or ""
        secs = time.perf_counter() - start
    try:
        parsed = json.loads(content)
    except json.JSONDecodeError:
        return None, content, secs
    tasks = run_bench.resolve_dates(parsed.get("tasks", []), ref)
    return (safeguard(text, tasks, ref) if guard else (tasks, [], [])), content, secs


def fmt_due(d):
    return dt.date.fromisoformat(d).strftime("%a %b %d").replace(" 0", " ") if d else "No date"


def task_rows(tasks, ticked=True, extra=""):
    out = []
    for t in tasks:
        note = t.get("reason") or t.get("note")
        out.append(f"""<div class="task {extra}"><input type="checkbox" {'checked' if ticked else ''} aria-label="Include task">
<div><b>{html.escape(t['title'])}</b><div class="quote">“{html.escape(t['source_quote'])}”</div>
{f'<span class="flag">{html.escape(note)}</span>' if note else ''}</div><span class="due">{fmt_due(t['deadline'])}</span></div>""")
    return "".join(out) or '<p class="muted">No tasks.</p>'


def options(choices, current):
    return "".join(f'<option value="{k}"{" selected" * (k == current)}>{html.escape(v)}</option>' for k, v in choices.items())


def page(text, ref, run, mode="both", guard=True, case=""):
    panels = []
    if run and mode in ("both", "rules"):
        start = time.perf_counter()
        b = baseline.extract(text, ref)
        b_ms = (time.perf_counter() - start) * 1000
        panels.append(f'<h2>Rules (no AI)<span class="badge">{b_ms:.1f} ms</span></h2><p class="small muted">baseline.py · rules b2</p>' + task_rows(b))
    if run and mode in ("both", "ai"):
        if not MODEL.exists() or not run_bench.SERVER.exists():
            panels.append(f"<h2>AI</h2><p>The model is not installed, so only the rules can run. See README-INSPECT.md, step 3, to add {MODEL.name} and llama.cpp.</p>")
        elif not llama_ready():
            panels.append("<h2>AI</h2><p>The model is still loading. Refresh in a few seconds.</p>")
        else:
            result, raw, secs = ai_tasks(text, ref, guard)
            label = "safeguard s2" if guard else "no safeguard"
            head = f'<h2>AI: Qwen3.5-0.8B{" + safeguard" * guard}<span class="badge">{secs:.1f} s</span></h2><p class="small muted">prompt v3 · {label} · runs on this PC</p>'
            if result is None:
                panels.append(head + f'<p class="flag">Invalid output, nothing shown. Raw: {html.escape(raw[:200])}</p>')
            else:
                keep, flagged, withheld = result
                panels.append(head + task_rows(keep) + task_rows(flagged, ticked=False) * bool(flagged) + task_rows(withheld, False, "withheld") * bool(withheld))
    cols = "cols" if len(panels) > 1 else ""
    results = f'<div class="{cols}">' + "".join(f'<div class="card">{p}</div>' for p in panels) + "</div>" if panels else ""
    case_opts = options({"": "Custom (type your own)", **{k: f"{k} · {' '.join(c['tags'])}" for k, c in CASES.items()}}, case)
    return f"""<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Brain Dump Demo</title><style>{CSS}</style></head><body><main>
<h1>Get it out of your head.</h1><p class="sub">Follow-Through · Plan · Brain dump → Review tasks. Nothing is saved until you tick it.</p>
<form class="card" method="get"><div class="row" style="margin-top:0"><label>Load a saved case <select name="case" onchange="this.form.submit()">{case_opts}</select></label></div>
<label for="t"><b>Everything on your mind</b></label>
<textarea id="t" name="text">{html.escape(text)}</textarea>
<div class="row"><label>Today is <input type="date" name="ref" value="{ref.isoformat()}"></label><span class="muted small">{ref.strftime('%A')}</span>
<label>Show <select name="mode">{options(MODES, mode)}</select></label>
<label>Safeguard <select name="guard">{options({"on": "On (s2)", "off": "Off"}, "on" if guard else "off")}</select></label>
<button type="submit" name="run" value="1">✦ Turn into tasks</button></div></form>{results}
<p class="small muted">Unticked tasks were flagged by the safeguard; struck-through ones were withheld. You decide what is kept.</p>
</main></body></html>"""


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        q = urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query)
        if urllib.parse.urlparse(self.path).path != "/":
            self.send_error(404)
            return
        case = q.get("case", [""])[0]
        if case in CASES and "run" not in q:  # picking a case fills in its text and date
            text, ref = CASES[case]["text"], dt.date.fromisoformat(CASES[case]["ref"])
        else:
            text = q.get("text", [EXAMPLE])[0]
            ref = dt.date.fromisoformat(q.get("ref", ["2026-12-03"])[0])
        mode = q.get("mode", ["both"])[0]
        body = page(text, ref, "run" in q, mode if mode in MODES else "both", q.get("guard", ["on"])[0] != "off",
                    case if case in CASES else "").encode()
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.end_headers()
        self.wfile.write(body)


def main():
    cmd = [str(run_bench.SERVER), "-m", str(MODEL), "-c", "4096", "-t", "4", "--temp", "0", "--seed", "42",
           "--port", str(LLAMA_PORT), "--jinja", "--reasoning", "off"]
    proc = None
    if MODEL.exists() and run_bench.SERVER.exists():
        proc = subprocess.Popen(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        print(f"open http://127.0.0.1:{PORT}  (model loading in the background)")
    else:
        print(f"open http://127.0.0.1:{PORT}  (model not found in vendor/: rules only)")
    try:
        http.server.ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
    finally:
        if proc:
            proc.terminate()


if __name__ == "__main__":
    main()
