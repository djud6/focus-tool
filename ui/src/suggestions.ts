/**
 * Suggestions: the app noticing something and offering, never doing.
 *
 * Each one is Accept / Not now / Never. Accepting calls the same endpoints a
 * person would, so a suggestion has no powers of its own; "Never" is remembered
 * and that suggestion does not come back. At most one shows at a time.
 */
import type { Focus, RecurringEvent, Rule } from "./api";
import { PACKS, entriesOf } from "./packs";
import { parseTime, windowsForBlockedSlots, type Day } from "./schedule";

export type SuggestionKind = "focus-list" | "class-mode";

export type Suggestion = {
  id: string;
  kind: SuggestionKind;
  text: string;
  why: string;
  accept: string;
};

const SOCIAL = PACKS.find(p => p.id === "social")!;

/** What to offer on Today, given what the service says. The first one that applies wins. */
export function suggestionsFor({ focus, rules, recurring }: {
  focus: Focus | null; rules: Rule[] | null; recurring: RecurringEvent[] | null;
}): Suggestion[] {
  const out: Suggestion[] = [];

  if (focus && focus.patterns.length === 0) {
    out.push({
      id: "focus-list-empty",
      kind: "focus-list",
      text: "Choose what a focus block should block?",
      why: "Your focus list is empty, so starting a block only starts a timer.",
      accept: "Choose packs",
    });
  }

  if (rules && recurring && recurring.length > 0 && classModeRules(rules, recurring)) {
    out.push({
      id: "class-mode-social",
      kind: "class-mode",
      text: "Block Social media during your classes?",
      why: `Uses the ${recurring.length} weekly event${recurring.length === 1 ? "" : "s"} in your week. Blocking more is instant; undoing it waits until morning.`,
      accept: "Block during classes",
    });
  }

  return out;
}

/**
 * The rule set with Social media blocked during every weekly event, or null when
 * there is nothing to add. Only sites with no rule at all get one, so accepting can
 * never replace (and so never loosen) a rule the person already wrote.
 */
export function classModeRules(rules: Rule[], recurring: RecurringEvent[], now = new Date()): Rule[] | null {
  const taken = new Set(rules.map(r => r.pattern.toLowerCase()));
  const free = entriesOf(SOCIAL).filter(e => !taken.has(e));
  if (free.length === 0) return null;

  const slots = recurring
    .map(r => ({ day: r.day as Day, start: parseTime(r.start), end: parseTime(r.end) }))
    .filter((s): s is { day: Day; start: number; end: number } => s.start !== null && s.end !== null && s.end > s.start);
  if (slots.length === 0) return null;

  const windows = windowsForBlockedSlots(slots);
  return [
    ...rules,
    ...free.map<Rule>(pattern => ({
      id: `class-${pattern}`,
      kind: "website",
      pattern,
      tier: "scheduled",
      windows,
      safeSearch: false,
      tameYouTube: false,
      budgetMinutes: null,
      createdAtUtc: now.toISOString(),
    })),
  ];
}

/**
 * How tracked work compares with estimates, over tasks with both. Null until there
 * are at least three to go on, because two is an anecdote.
 */
export function estimateRatio(pairs: { estimate: number; tracked: number }[]): number | null {
  const usable = pairs.filter(p => p.estimate > 0 && p.tracked > 0);
  if (usable.length < 3) return null;
  const estimated = usable.reduce((s, p) => s + p.estimate, 0);
  const tracked = usable.reduce((s, p) => s + p.tracked, 0);
  return Math.round((tracked / estimated) * 10) / 10;
}
