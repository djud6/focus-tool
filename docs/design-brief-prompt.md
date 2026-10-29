# Design prompt: Follow-Through desktop app

Paste everything below the line into Claude Design (or another design model). It is
self-contained.

---

You are designing the complete desktop UI for **Follow-Through**, a Windows
productivity app. I want a cohesive, production-quality design: an information
architecture, a visual system, and high-fidelity screens for every view listed below,
in light and dark mode. Read the whole brief before designing anything.

## 1. What the app is for

Follow-Through helps a person **actually do what they planned**. Most productivity
apps help you *organise* work; this one helps you *start* it and *keep going*.

It combines three things that are usually separate apps:

1. **Planning.** You dump everything on your mind into one box. The app turns it into
   tasks with time estimates, fits them around your classes and events, and lays out a
   realistic day of focus blocks (pomodoros) with breaks built in.
2. **Doing.** A friendly mini timer with a cartoon dinosaur lives in the corner of the
   screen. It tells you what's next and starts it in one click. Starting a focus block
   also blocks your distracting sites and apps until the block ends.
3. **Protecting.** Rule-based website and app blocking (e.g. "YouTube blocked 12-1pm and
   3-5pm, with recommendations hidden the rest of the day"). Making rules stricter is
   instant; loosening them waits until the next morning, so you can't undo your own
   plan in a weak moment.

The long-term goal is that the user needs *less* restriction over time. The app should
feel like a supportive coach, never a jailer and never a guilt machine.

**Primary user:** a university student, and later young professionals, who struggle
to start tasks and lose hours to YouTube, social media and games. Many have ADHD traits:
easily overwhelmed by busy screens, put off by friction, motivated by small wins.

## 2. The core design problem

The app has a lot of capability, and the current UI shows all of it at once: eight
equal tabs (NOW, TIMER, CALENDAR, RULES, NEW RULE, LOCK, INSIGHT, BREAKS), dense
monospace panels, and jargon like "tightening asymmetry" and "loosening". Users
couldn't tell where to go to schedule something or block a site, and many buttons gave
no feedback.

**Your job:** design it so that on any given day the user sees only what they need
right now, *and* always knows where to find anything else within one or two clicks.
Calm by default, powerful on demand.

## 3. Principles to design by

Study what makes these products work and apply the ideas, not their looks:

- **Notion: the interface disappears until you need it.** A clean page by default;
  power arrives through a slash command or a hover menu. Beginners see simplicity,
  experts find depth. Two layers: one for creating, one for changing what exists.
- **Linear: speed and restraint.** A command palette (Ctrl+K) reaches every action and
  every screen. Keyboard shortcuts everywhere. Few colours, used with meaning. Instant
  feedback on every action.
- **Things 3: a curated Today.** "Today" is short, calm and digestible, not a database
  dump. Lots of whitespace, gentle hierarchy, satisfying completion.
- **Structured / Tiimo: the day as a visual timeline.** Blocks you can see and drag.
  Soft, friendly, non-judgmental visuals that work for ADHD brains.
- **Sunsama: a short daily ritual.** A guided 2-minute "plan my day" flow beats a blank
  page.

Concretely:

1. **One home screen, one main action.** On opening, the user sees *what to do now*
   and a big button to start it. Everything else is secondary.
2. **Progressive disclosure.** Advanced settings (break wait tables, YouTube taming,
   per-day schedules, uninstall) live one level down, behind clear labels, never on
   the main surfaces.
3. **Plain language.** "Blocked 12:00-13:00 and 15:00-17:00", not "scheduled tier,
   permitted windows". "Changes that make blocking looser take effect tomorrow at 6am",
   not "loosening asymmetry".
4. **Every action gives feedback.** Loading, success and error states for everything.
   Never a button that silently does nothing. If the background service is offline,
   say so once, kindly, with what to do.
5. **No guilt.** No streaks, scores, red failure counts or shaming copy. Show what
   happened neutrally and celebrate completions.
6. **Commitment made visible, not scary.** When something is locked until tomorrow, show
   when it unlocks and why, calmly. Locks should feel like a promise you made, not a
   punishment.

## 4. Everything the app does (all of it must have a home)

Group these into a small number of destinations. Do not give each one its own tab.

**Planning**
- Brain dump: one large text box, one task per line or free text. Later an AI reads it
  and returns tasks with estimates; the user reviews and edits the list before
  accepting.
- Upload a PDF (e.g. a class timetable). Classes become recurring calendar events.
- "Plan my day": generates a timeline of focus blocks and breaks around fixed events.
  The user can drag, resize and remove blocks before accepting.
- Tasks: today's list, done/not done, carry-over to tomorrow. Each task keeps three
  numbers apart: the original estimate, the work tracked so far, and the remaining
  effort the user confirms ("about 30 minutes left?"). Done is the user's call, never
  inferred from time spent.
- Replan the rest of today: after an interruption, one action re-lays out what's left
  from now, keeping finished work and scheduling only remaining effort.
- Work that doesn't fit: shown plainly with choices (tomorrow, drop, shorten), not
  silently squeezed in.
- Deadlines: "Essay due Friday, about 4 hours" is scheduled against the real free time
  before Friday, not split evenly by calendar day. If it can't fit, say so early and
  offer choices (start sooner, reduce scope, move other work).
- Calendar: week view, local events, recurring events (classes).
- Quick capture: a global hotkey (e.g. Ctrl+Shift+Space) opens a tiny floating input
  over whatever the user is doing; type a thought, press Enter, and it lands in the next
  brain dump without leaving the current work.

**Doing**
- "What now?": the next planned block, with a one-click start.
- Before any focus session starts, show exactly what it blocks and until when
  ("Blocks Social media until 14:25"). Stopping early stops the timer but not the
  blocking, so that end time must be visible up front.
- Pomodoro timer: work 25/50 or custom, short and long breaks, attach a task.
  Countdown, stop early (the focus blocks stay until the planned end), session history.
- Reminders: 5 minutes before a block; a gentle nudge if a block's start passes unused.
- "Just start": for a task that feels too big, a 5-minute focus session with a tiny
  first step ("just open the document"). It is a real focus session (it blocks for 5
  minutes, and says so). When it ends, offer an explicit "keep going" choice. Offered
  when a block is skipped or a task has been carried over before.
- Mini timer window (designed separately, see section 6). Optional: it can be turned
  off, and reminders and animations each have their own settings.

**Protecting**
- Master switch: blocking on/off. Instant in both directions for now; any delay on
  turning it off belongs to the optional commitment mode (see Settings).
- Focus list: the sites/apps a focus block blocks.
- Block packs: ready-made lists (Social media, Video, Games, News, Shopping) that a new
  user turns on with one tap instead of typing domains. Each pack can be applied always,
  on a schedule, or during focus sessions only, and can be edited ("Social media, but
  keep WhatsApp Web"). Adult content is a fixed, built-in pack.
- Rules: per site/app: always blocked, or blocked during chosen hours on chosen days
  (multiple time ranges per day). Option: "tame YouTube" (hide recommendations, Shorts
  and autoplay) when it isn't blocked.
- Adult-content blocking is built in and cannot be removed (show it as a fixed,
  reassuring line, not a control).
- Breaks from blocking: request a break that lifts your scheduled and always-on rules
  for a fixed time (e.g. 30 min), with a wait before it starts that grows if you take
  many; book planned breaks for tomorrow or later with no wait; settings for length and
  waits. A break does not lift an active focus session's blocks or adult-content
  blocking; say so on the break screen.
- Pending changes: loosening requests waiting for tomorrow 6am, with the option to
  cancel.
- Browser extension status (Edge, Chrome): installed or missing, with setup steps.
- The block page: what a user sees in the browser when a site is blocked. It shows the
  site, when it opens again, and how many times they've hit it today. No button to
  bypass, no countdown, no guilt.

**Suggestions (smart defaults)**
The app suggests; the user accepts with one tap. It never changes blocking or plans on
its own. Each suggestion is a small card with Accept / Not now / Never, shown where it is
relevant (after adding a timetable, on Today, in Insights), never as a pile of popups.
- After a timetable is added: "You have a 2-hour gap Tue/Thu 13:00-15:00. Make it a
  study block?"; "Your gaps are mostly about 50 minutes, so use 50-minute focus
  blocks?"; "Block Social media during your classes?" (class mode); "Block Video after
  22:00?"
- Class mode, precisely: accepting it creates a blocking schedule from the classes as
  they are then, reviewed before saving. Later edits to the timetable change the
  calendar at once but do not silently change blocking; the app offers a separate
  change to the blocking schedule, showing any part that waits until tomorrow. Support
  a semester end date so class-mode rules don't outlive the timetable.
- From estimates (later, once tracking is reliable): "Your tracked work usually runs
  about 1.4x your estimates. Plan with adjusted estimates?" Original estimates stay
  visible next to adjusted ones.
- Suggestions have a lifecycle: dismissing one is remembered, a dismissed suggestion has
  a cooldown before it can return, and a stale card (its classes or rules changed)
  disappears or is re-checked before it can be accepted.

**Together (later, needs accounts; deferred)**
- Study buddy: a friend can see that you're in a focus block right now, with no chat, no
  scores, no history and no comparison. Sharing is explicit per friend and revocable
  instantly. Design only a placeholder so the layout can grow into it.

**Reflecting**
- Insights: the headline is follow-through, not volume: how much planned work was
  started, and how often a day recovered after an interruption. Then focus time,
  sessions completed, planned vs done, estimate accuracy, and blocked visits over time.
  Blocked visits are a neutral observation ("YouTube was blocked 12 times this week,
  mostly mid-afternoon"); the app does not turn them into new restrictions unless the
  user asks for help with it. No verdicts.
- End-of-day review (2 minutes): what got done, what carries over.

**Settings and account**
- Break settings, reminder preferences, pomodoro lengths, mini timer on/off, reduced
  motion, start with Windows.
- Commitment mode (optional, off by default): when switched on by the user, turning
  blocking off and uninstalling wait until the next day, cancellable. Explain plainly
  what it does before it's switched on.
- Uninstall: instant by default from Windows Settings > Apps; with commitment mode on,
  a request that completes after a one-day wait, cancellable. Calm, honest copy.

## 5. Information architecture I'd suggest (improve it if you can)

- A narrow left sidebar with 4 destinations: **Today**, **Plan**, **Focus**
  (blocking), **Insights**. Settings at the bottom. Collapsible.
- **Today:** "What now?" hero card with Start; today's timeline; today's tasks;
  a small status line ("Blocking on · 3 sites on focus list").
- **Plan:** brain dump, then review tasks, then plan-the-day timeline; a week calendar
  tab; PDF import; deadlines.
- **Focus:** the blocking switch, block packs and focus list at the top; rules list;
  breaks; pending changes; extension status.
- **Suggestions** appear inline where they're relevant, plus a quiet "Suggestions (2)"
  entry on Today; never a separate destination.
- **Insights:** charts and the end-of-day review history.
- **Ctrl+K command palette:** "block reddit 9-5", "start focus 50", "add task…",
  "plan my day", "open break settings".
- Slash-style quick add in the brain dump and task list.

## 6. The mini timer (separate small window)

A frameless, always-on-top widget about 230 x 300 px in the bottom-right corner of the
desktop. This is the app's personality: **vibrant, playful, cartoonish**, with a
**friendly cartoon dinosaur** mascot, in deliberate contrast to the calm main app.

- States: idle (dino bobs, "Ready?", shows the next planned block and a Start button),
  focus (dino runs, warm gradient, big countdown, "3 sites blocked"), break (dino naps
  with floating Zs, cool gradient), done (dino jumps with confetti, chime,
  "Nice work!", button to start the break), offline (grey, dino asleep).
- Controls: drag by the top bar, open main app, hide. Maximum two buttons at a time.
- Design all five states. Make the dino a consistent character (simple shapes, thick
  rounded forms, big eye, blush) that could become the brand mascot.

## 7. Visual direction for the main app

- Calm, warm, modern. Generous whitespace, soft neutrals, one friendly accent colour,
  plus a secondary accent for "focus/blocked" states. Rounded corners (8-12 px), subtle
  shadows or borders, never both heavily.
- Typography: a clean humanist sans (e.g. Inter, Geist or similar). Tabular numerals
  for times. Monospace only for code-like things such as URL patterns.
- The dino may appear in small, subtle moments in the main app (empty states,
  celebrations), never as decoration on busy screens.
- Light and dark mode, both first-class.
- Windows 11 feel: works with Mica or acrylic, native-feeling title bar.
- Accessible: WCAG AA contrast, visible focus states, full keyboard use, reduced-motion
  support.

## 8. Deliverables

1. Information architecture: sitemap with every feature from section 4 placed.
2. Design tokens: colour (light and dark), type scale, spacing, radii, shadows, motion.
3. Components: sidebar, command palette, cards, timeline blocks, task row, time-range
   picker (multiple ranges per day), toggle, chips, toasts, empty states, confirmation
   and "takes effect tomorrow" dialog, offline banner, suggestion card (Accept / Not
   now / Never), block-pack tile, quick-capture overlay.
4. High-fidelity screens, light and dark: Today (morning before planning; mid-day
   during a focus block), Plan (brain dump, review tasks, plan timeline, week
   calendar, PDF import), Focus (overview, rule editor, breaks, pending changes,
   extension setup), Insights, Settings (including uninstall), the browser block page,
   first-run onboarding (install, then extension setup, then a first focus list, then
   a first plan, in 4 steps or fewer, with block packs as the way to choose what to
   block, and plain consent for anything strong: closing other browsers, the "Managed
   by your organization" notice browsers will show, and the optional commitment mode),
   the suggestion cards after a timetable is added, the "replan the rest of today" flow
   after an interruption, the pre-start confirmation that shows what a focus session
   blocks and until when, the quick-capture overlay, and the mini timer in all 5 states.
5. For each screen, one sentence on what the user should notice first and why.

Before designing, write out your IA and the 3-5 decisions you think matter most, then
design.
