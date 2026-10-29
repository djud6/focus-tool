# Step 2: AI intake (how it plugs in)

Step 1 shipped the planner with a line reader. Step 2 adds an AI reader for free-form
brain dumps and timetable PDFs. Nothing downstream changes.

## The seam

`ITaskExtractor` in `src/FocusTool.Personal/Planning.cs`:

- `CanRead(IntakeRequest)`: whether it can handle this request (text, attachments).
- `ExtractAsync(IntakeRequest)` returns `IntakeResult(Source, Tasks, Events)`:
  `TaskDraft` (title, estimate) and `EventDraft` (weekly event: title, day, start, end).

`POST /api/intake` asks each registered extractor in order and uses the first that can
read the request (`src/FocusTool.Api.Personal/PlanningEndpoints.cs`). The line reader is
registered last in `src/FocusTool.Service/Program.cs`, so it stays the offline fallback.

Extractors only read. They never save and never schedule. The person reviews the drafts
on the Plan screen, then tasks are saved through `POST /api/tasks` and events through
`POST /api/calendar/recurring`. The deterministic `DayPlanner` does all the scheduling.

## What Step 2 adds

1. **`AiTaskExtractor`** (Claude Haiku 5.5 or another model): `CanRead` returns true
   when a key or endpoint is configured; it reads text and PDF attachments and returns
   drafts. Register it above `LineTaskExtractor`. Use structured outputs so the reply
   always matches the draft shape, and validate every draft (times, days, estimate
   range) before returning it.
2. **Attachments on intake**: extend `POST /api/intake` to accept `multipart/form-data`
   (text plus files) and pass them in `IntakeRequest.Attachments`. Cap the size.
3. **Events in the review step**: the Plan screen already receives `events`; add a
   review list for them, like the task drafts, that saves through `addRecurring`.
4. **Where the key lives**: for a personal build, a key in ProgramData read by the
   service. For a commercial build, a small hosted endpoint the service calls, so no
   key ships in the app and usage can be metered per account.
5. **Fallback**: if the AI call fails, fall back to the line reader and say so in the
   UI (`source` tells the UI which reader answered).
