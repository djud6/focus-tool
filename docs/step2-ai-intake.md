# Step 2: AI intake

Step 1 shipped the planner with a line reader. Step 2 adds an AI reader for free-form
brain dumps, assignment briefs and timetable PDFs. Nothing downstream changes: it
still only produces drafts, which the person reviews before anything is saved.

## Turning it on

AI reading is off until a key is set. **Groq is the free default**; Anthropic is the
option for better PDF and table reading.

| Provider | Cost | Get a key | Key starts with | Default model | PDFs |
|---|---|---|---|---|---|
| `groq` | Free tier, no card | [console.groq.com](https://console.groq.com) → API Keys | `gsk_` | `openai/gpt-oss-120b` | Text is pulled out on this PC and sent; scans cannot be read |
| `anthropic` | Paid, per use | [console.anthropic.com](https://console.anthropic.com) → API Keys | `sk-ant-` | `claude-haiku-5-5` | The PDF itself is sent; layout and scans are read |

Set it from the app's settings, or directly against the service:

```powershell
$token = (Get-Content C:\ProgramData\FocusTool\api-token -Raw).Trim()
$headers = @{ Authorization = "Bearer $token" }

# Groq, default model
Invoke-RestMethod -Method Put -Uri http://127.0.0.1:47810/api/intake/ai -Headers $headers `
  -ContentType application/json -Body '{"provider":"groq","apiKey":"gsk_..."}'

# Anthropic, or another model: add "model": "..."
Invoke-RestMethod -Method Put -Uri http://127.0.0.1:47810/api/intake/ai -Headers $headers `
  -ContentType application/json -Body '{"provider":"anthropic","apiKey":"sk-ant-..."}'

Invoke-RestMethod -Uri http://127.0.0.1:47810/api/intake/ai -Headers $headers      # status
Invoke-RestMethod -Method Delete -Uri http://127.0.0.1:47810/api/intake/ai -Headers $headers  # off
```

The key is checked only for its prefix, not by calling the provider, so saving spends
nothing. A wrong key shows on the first intake: the line reader answers and the
notice says the key was refused.

### Where the key lives

`C:\ProgramData\FocusTool\ai-intake.json` (beside the personal database; a trial or
test that moves the database moves this file with it, and `FocusTool:AiIntakePath`
overrides it). It holds the provider and model in plain text and the key encrypted
with DPAPI in machine scope, because the service runs as LocalSystem. Machine scope
means any account on the PC could decrypt it, so the file is also created with an ACL
that admits only SYSTEM, Administrators and the account that wrote it. The key is
never logged and never returned by any endpoint.

## How it plugs in

`ITaskExtractor` in `src/FocusTool.Personal/Planning.cs` is unchanged in shape:
`CanRead(IntakeRequest)` and `ExtractAsync(IntakeRequest)` returning
`IntakeResult(Source, Tasks, Events, Notice)`. `TaskDraft` gained `DueDate`.

`POST /api/intake` asks each registered extractor in order and uses the first that can
read the request. `src/FocusTool.Service/Program.cs` registers:

1. `AiTaskExtractor` (`src/FocusTool.Personal.Ai`), which can read only once a
   provider and key are stored;
2. `LineTaskExtractor`, which reads anything: one task per line, and for attachments a
   notice that PDFs need AI reading turned on.

`FocusTool.Personal.Ai` is personal-data code. It has its own `BannedSymbols.txt` and
is listed with the personal assemblies in `tests/FocusTool.Architecture.Tests`, so it
can never reference blocker code. It is the only assembly that references the
Anthropic SDK, PdfPig and DPAPI.

### The request

`POST /api/intake` takes JSON: `{ text, attachments?: [{ name, mediaType, dataBase64 }] }`.
At most three attachments, PDFs only (checked by media type and the `%PDF-` header),
10 MB each once decoded (413 over that). The body limit is raised to 45 MB on this
route alone. `text` may be empty when there are attachments. JSON with base64 rather
than multipart, so the UI and the desktop bridge speak one format.

### The AI reader

- Today's date and weekday go in the prompt, so "due Friday" becomes a date.
- **Groq** (`GroqProvider`): OpenAI-compatible chat completions over plain HttpClient.
  Models with strict structured outputs (`openai/gpt-oss-20b`, `openai/gpt-oss-120b`
  and Groq's preview models that support it) get the draft schema enforced with
  `response_format: json_schema, strict: true`. Any other model, such as
  `llama-3.3-70b-versatile`, gets JSON mode with the schema in its instructions.
  PDFs are turned into text locally by `PdfText` (PdfPig, Apache-2.0): words are put
  back into printed lines by their height on the page, and wide gaps become ` | `, so
  a timetable row stays a row. A PDF with almost no text is taken to be a scan and
  gets the notice "This PDF looks like a scanned image, which can't be read yet. Add
  classes by hand in Week."
- **Anthropic** (`AnthropicProvider`): the official `Anthropic` SDK, PDFs sent as
  document blocks, structured outputs via `output_config.format`, effort low for text
  and medium with PDFs.
- Every draft is checked before it is returned: title present, estimate 5 to 480
  minutes, due date a real `yyyy-MM-dd`, event day a weekday, times `HH:mm` with the
  end after the start. Failures are dropped, not repaired, and counted in the notice.

### Fallback

Any failure falls back to the line reader, with `source: "lines"` and a notice:

| What happened | Notice |
|---|---|
| Network error, 5xx, other 4xx | AI reading is not available right now, so each line became a task. |
| 429 (Groq's free tier limits) | AI reading is busy right now, so each line became a task. Try again in a minute. |
| 401/403 | The AI key was refused (check it in settings), so each line became a task. |
| No answer within 30 s (90 s with PDFs) | AI reading took too long, so each line became a task. |
| Refusal, cut-off or unusable reply | AI reading gave an answer that could not be used, so each line became a task. |

With PDFs attached, the notice adds "The attached PDFs were not read." Cancelling the
request cancels; it does not fall back.

## Still to do

- **Events in the review step** (UI): the Plan screen receives `events`; review them
  like task drafts and save through `POST /api/calendar/recurring`.
- **A commercial build** should not ship a user-supplied key at all: a small hosted
  endpoint the service calls, metered per account, as a third provider behind the
  same `IAiProvider` seam.
- Scanned timetables on Groq: reading them needs a provider that reads images.
