/**
 * The service client.
 *
 * Every type here comes from api-types.ts, which is generated from
 * contracts/openapi.yaml. Nothing is hand-declared, so the UI cannot drift from
 * the backend without the compiler noticing.
 *
 * No credentials appear anywhere in this file. The dev server attaches the
 * bearer token, and the Tauri shell will do the same, so the UI never holds it.
 */
import type { components } from "./api-types";
import { invoke, isTauri } from "@tauri-apps/api/core";

type S = components["schemas"];

export type BreakStatus = S["BreakStatus"];
export type BreakSettings = S["BreakSettings"];
export type PlannedBreak = S["PlannedBreak"];
export const getBreaks = () => call<BreakStatus>("/api/breaks");
export const requestBreak = (body: S["BreakRequest"]) => call<BreakStatus>("/api/breaks", json(body));
export const cancelBreak = () => call<void>("/api/breaks/current", { method: "DELETE" });
export const getPlannedBreaks = () => call<PlannedBreak[]>("/api/breaks/planned");
export const planBreak = (body: S["PlannedBreakInput"]) => call<PlannedBreak>("/api/breaks/planned", json(body));
export const cancelPlannedBreak = (id: string) => call<void>(`/api/breaks/planned/${encodeURIComponent(id)}`, { method: "DELETE" });
export const saveBreakSettings = (body: BreakSettings) => call<S["BreakSettingsResult"]>("/api/breaks/settings", { method: "PUT", body: JSON.stringify(body) });

export type Status = S["Status"];
export type Rule = S["Rule"];
export type RuleSetSnapshot = S["RuleSetSnapshot"];
export type ChangeClassification = S["ChangeClassification"];
export type ChangeReason = S["ChangeReason"];
export type UnlockRequest = S["UnlockRequest"];
export type LockState = S["LockState"];
export type Task = S["Task"];
export type PomodoroSession = S["PomodoroSession"];
export type CalendarEvent = S["CalendarEvent"];
export type InsightDay = S["InsightDay"];
export type InsightTrends = S["InsightTrends"];
export type TimeWindow = S["TimeWindow"];
export type UninstallStatus = S["UninstallStatus"];

/** The service is not running, or refused the call. Carries enough to show why. */
export class ServiceError extends Error {
  readonly status: number | null;
  readonly detail?: string;

  constructor(message: string, status: number | null, detail?: string) {
    super(message);
    this.name = "ServiceError";
    this.status = status;
    this.detail = detail;
  }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response;

  try {
    response = isTauri() ? await desktopRequest(path, init) : await fetch(path, {
      ...init,
      headers: { "Content-Type": "application/json", ...(init?.headers ?? {}) },
    });
  } catch {
    // The service is not running at all. This is an ordinary state for a desktop
    // app whose backend is a separate process, not an exception to shout about.
    throw new ServiceError("The Focus Tool service is not running.", null);
  }

  if (response.status === 204) return undefined as T;

  const body = await response.text();
  const parsed = body ? safeJson(body) : undefined;

  if (!response.ok) {
    const problem = parsed as { title?: string; detail?: string } | undefined;
    throw new ServiceError(
      problem?.title ?? `Request failed (${response.status}).`,
      response.status,
      problem?.detail,
    );
  }

  return parsed as T;
}

async function desktopRequest(path: string, init?: RequestInit): Promise<Response> {
  const result = await invoke<{ status: number; body: string }>("service_request", {
    path,
    method: init?.method ?? "GET",
    body: typeof init?.body === "string" ? init.body : null,
  });
  return new Response(result.status === 204 ? null : result.body, { status: result.status });
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}

const json = (body: unknown): RequestInit => ({
  method: "POST",
  body: JSON.stringify(body),
});

/* ── Status ──────────────────────────────────────────────────────────────── */

export const getStatus = () => call<Status>("/api/status");
export type Focus = S["Focus"];
export const getFocus = () => call<Focus>("/api/focus");
export const setFocusList = (patterns: string[]) =>
  call<Focus>("/api/focus/list", { method: "PUT", body: JSON.stringify({ patterns }) });
export const setBlocking = (enabled: boolean) =>
  call<S["EnforcementSwitch"]>("/api/enforcement", { method: "PUT", body: JSON.stringify({ enabled }) });

/* ── Rules ───────────────────────────────────────────────────────────────── */

export const getRules = () => call<RuleSetSnapshot>("/api/rules");

/**
 * Asks what a change would cost, changing nothing.
 *
 * This is what the rule editor calls as you type. It records nothing at all, so
 * opening the editor and closing it can never reset a countdown you are days into.
 */
export const classify = (rules: Rule[], baseVersion: string) =>
  call<ChangeClassification>("/api/rules/classify", json({ rules, baseVersion }));

export type ProposalOutcome =
  | { status: "applied"; classification: ChangeClassification; snapshot: RuleSetSnapshot }
  | { status: "pending"; classification: ChangeClassification; request: UnlockRequest }
  | { status: "rejected"; classification: ChangeClassification }
  | { status: "conflict"; message: string };

/**
 * The only way rules ever change.
 *
 * The caller does not get to say what should happen. A proposal that permits
 * nothing new applies at once; one that permits something new becomes a pending
 * request with a wait until the next morning; one touching the permanent tier is refused.
 */
export async function propose(rules: Rule[], baseVersion: string): Promise<ProposalOutcome> {
  try {
    const applied = await call<{ status: "applied"; classification: ChangeClassification; snapshot: RuleSetSnapshot }>(
      "/api/rules/proposal",
      json({ rules, baseVersion }),
    );
    // 202 also lands here; the body's own status field is what distinguishes them.
    return applied as unknown as ProposalOutcome;
  } catch (error) {
    if (error instanceof ServiceError && error.status === 409) {
      return { status: "conflict", message: error.detail ?? error.message };
    }
    throw error;
  }
}

/* ── Unlock requests ─────────────────────────────────────────────────────── */

export const getUnlockRequests = () => call<UnlockRequest[]>("/api/unlock-requests");

export const abandonRequest = (id: string) =>
  call<void>(`/api/unlock-requests/${id}`, { method: "DELETE" });

/* ── Uninstall ───────────────────────────────────────────────────────────── */

export const getUninstall = () => call<UninstallStatus>("/api/uninstall");

/** Opens the one-day wait. An open request comes back unchanged, never restarted. */
export const requestUninstall = () => call<UninstallStatus>("/api/uninstall", { method: "POST" });

export const cancelUninstall = () => call<void>("/api/uninstall", { method: "DELETE" });

/* ── Tasks ───────────────────────────────────────────────────────────────── */

export const getTasks = (date: string) => call<Task[]>(`/api/tasks?date=${date}`);

export const addTask = (date: string, title: string, estimateMinutes?: number | null, dueDate?: string | null) =>
  call<Task>("/api/tasks", json({ date, title, estimateMinutes: estimateMinutes ?? null, dueDate: dueDate ?? null }));

/** `dueDate: ""` clears a due date; leaving it out keeps it. */
export const patchTask = (id: string, patch: { title?: string; status?: Task["status"]; estimateMinutes?: number; dueDate?: string }) =>
  call<Task>(`/api/tasks/${id}`, { method: "PATCH", body: JSON.stringify(patch) });

export const deleteTask = (id: string) => call<void>(`/api/tasks/${id}`, { method: "DELETE" });

/* ── Pomodoro ────────────────────────────────────────────────────────────── */

export const getSessions = (from: string, to: string) =>
  call<PomodoroSession[]>(`/api/pomodoro/sessions?from=${from}&to=${to}`);

export const startSession = (plannedMinutes: number, phase: "work" | "break", taskId?: string) =>
  call<PomodoroSession>("/api/pomodoro/sessions", json({ plannedMinutes, phase, taskId: taskId ?? null }));

export const finishSession = (id: string, outcome: "completed" | "abandoned") =>
  call<PomodoroSession>(`/api/pomodoro/sessions/${id}`, {
    method: "PATCH",
    body: JSON.stringify({ outcome }),
  });

/* ── Calendar ────────────────────────────────────────────────────────────── */

export const getEvents = (from: string, to: string) =>
  call<CalendarEvent[]>(`/api/calendar/events?from=${from}&to=${to}`);

export const addEvent = (event: {
  title: string;
  startsAt: string;
  endsAt: string;
  allDay?: boolean;
}) => call<CalendarEvent>("/api/calendar/events", json(event));

export const deleteEvent = (id: string) =>
  call<void>(`/api/calendar/events/${id}`, { method: "DELETE" });

/* ── Insight ─────────────────────────────────────────────────────────────── */

export const getInsightDaily = (from: string, to: string) =>
  call<InsightDay[]>(`/api/insight/daily?from=${from}&to=${to}`);

export const getInsightTrends = (from: string, to: string) =>
  call<InsightTrends>(`/api/insight/trends?from=${from}&to=${to}`);

/* ── The extension's own view, used by the Now screen ────────────────────── */

export type EnforcementView = { blockedWebsites: string[]; safeSearchWebsites: string[] };

export const getEnforcementPlan = () => call<EnforcementView>("/ext/plan");

/* ── Planning ────────────────────────────────────────────────────────────── */

export type TaskDraft = S["TaskDraft"];
export type IntakeResult = S["IntakeResult"];
export type RecurringEvent = S["RecurringEvent"];
export type RecurringEventInput = S["RecurringEventInput"];
export type PlanBlock = S["PlanBlock"];
export type PlanSettings = S["PlanSettings"];
export type PlanDraft = S["PlanDraft"];

export type EventDraft = S["EventDraft"];
export type IntakeAttachment = S["IntakeAttachmentInput"];
export type AiIntakeStatus = S["AiIntakeStatus"];

/**
 * Reads a brain dump, and any PDFs with it, into drafts. Saves nothing.
 * `source` says which reader answered; `notice` says why, when it wasn't the AI.
 */
export const readDump = (text: string, attachments: IntakeAttachment[] = []) =>
  call<IntakeResult>("/api/intake", json({ text, attachments }));

export const getAiStatus = () => call<AiIntakeStatus>("/api/intake/ai");
export type AiProvider = "groq" | "anthropic";
export const setAiKey = (provider: AiProvider, apiKey: string, model?: string | null) =>
  call<AiIntakeStatus>("/api/intake/ai", { method: "PUT", body: JSON.stringify({ provider, apiKey, model: model ?? null }) });
export const clearAiKey = () => call<void>("/api/intake/ai", { method: "DELETE" });

export const getRecurring = () => call<RecurringEvent[]>("/api/calendar/recurring");
export const addRecurring = (input: RecurringEventInput) => call<RecurringEvent>("/api/calendar/recurring", json(input));
export const deleteRecurring = (id: string) =>
  call<void>(`/api/calendar/recurring/${encodeURIComponent(id)}`, { method: "DELETE" });

/** Lays out a day. Saves nothing. */
export const draftPlan = (date: string, settings?: PlanSettings) =>
  call<PlanDraft>("/api/plan/draft", json({ date, settings: settings ?? null }));
export const getPlan = (date: string) => call<PlanBlock[]>(`/api/plan?date=${date}`);
export const savePlan = (date: string, blocks: PlanBlock[]) =>
  call<PlanBlock[]>(`/api/plan?date=${date}`, { method: "PUT", body: JSON.stringify(blocks) });
