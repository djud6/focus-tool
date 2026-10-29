/**
 * Ctrl+K: every screen and every action, one keystroke away. Also reads a few
 * sentences directly ("block twitch 9-5"), and lists today's tasks so "start
 * essay" is two keys and Enter.
 */
import { useEffect, useMemo, useState } from "react";
import { getTasks, type Task } from "../api";
import { getPrefs, setPrefs } from "../prefs";
import { parseBlockCommand } from "../quick";
import { useNav, type Dest } from "../service";
import { today } from "../time";
import { Icon, type IconName } from "../ui";

type Command = { id: string; group: string; label: string; hint?: string; icon: IconName; keywords?: string; run: () => void };

export function Palette({ onClose }: { onClose: () => void }) {
  const nav = useNav();
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);
  const [tasks, setTasks] = useState<Task[]>([]);

  useEffect(() => {
    void getTasks(today()).then(setTasks).catch(() => undefined);
  }, []);

  const go = (dest: Dest, tab: string | null = null) => () => nav.go(dest, tab);
  const prefs = getPrefs();

  const commands = useMemo<Command[]>(() => {
    const block = parseBlockCommand(query);
    const list: Command[] = [];
    if (block) {
      list.push({
        id: "block", group: "Do", icon: "focus",
        label: block.from ? `Block ${block.pattern} ${block.from}–${block.to}` : `Block ${block.pattern}`,
        hint: "Opens the rule, ready to save", run: go("focus", `rule:${JSON.stringify(block)}`),
      });
    }
    list.push(
      { id: "start", group: "Do", icon: "play", label: `Start a ${prefs.focusMinutes}-minute focus block`, keywords: "focus pomodoro timer begin",
        run: () => nav.startFocus({ title: "Focus", minutes: prefs.focusMinutes }) },
      { id: "just", group: "Do", icon: "play", label: "Just start: 5 minutes on something", keywords: "tiny small begin",
        run: () => nav.startFocus({ title: "Five minutes on something", minutes: 5 }) },
      { id: "capture", group: "Do", icon: "plus", label: "Capture a thought", hint: "Ctrl ⇧ Space", keywords: "add task note", run: nav.openCapture },
      { id: "plan", group: "Do", icon: "sparkle", label: "Plan my day", keywords: "brain dump organise", run: go("plan", "day") },
      { id: "break", group: "Do", icon: "coffee", label: "Take a break", keywords: "rest pause", run: go("focus", "breaks") },
      { id: "rule", group: "Do", icon: "focus", label: "Add a blocking rule", keywords: "block site app schedule", run: go("focus", "rule:{}") },
      { id: "review", group: "Do", icon: "check", label: "End-of-day review", keywords: "wrap up evening", run: nav.openReview },
      { id: "theme", group: "Do", icon: "today", label: prefs.theme === "dark" ? "Switch to light mode" : "Switch to dark mode", keywords: "theme appearance",
        run: () => { setPrefs({ theme: getPrefs().theme === "dark" ? "light" : "dark" }); onClose(); } },
      { id: "g-today", group: "Go to", icon: "today", label: "Today", hint: "Ctrl 1", run: go("today") },
      { id: "g-plan", group: "Go to", icon: "plan", label: "Plan", hint: "Ctrl 2", run: go("plan") },
      { id: "g-week", group: "Go to", icon: "plan", label: "Week and classes", keywords: "calendar timetable recurring", run: go("plan", "week") },
      { id: "g-import", group: "Go to", icon: "file", label: "Import a timetable PDF", keywords: "upload pdf classes", run: go("plan", "import") },
      { id: "g-deadlines", group: "Go to", icon: "clock", label: "Deadlines", keywords: "due capacity", run: go("plan", "deadlines") },
      { id: "g-focus", group: "Go to", icon: "focus", label: "Focus", hint: "Ctrl 3", keywords: "blocking packs rules", run: go("focus") },
      { id: "g-changes", group: "Go to", icon: "clock", label: "Pending changes", keywords: "waiting tomorrow loosen", run: go("focus", "changes") },
      { id: "g-browsers", group: "Go to", icon: "globe", label: "Browser extensions", keywords: "edge chrome extension", run: go("focus", "browsers") },
      { id: "g-insights", group: "Go to", icon: "insights", label: "Insights", hint: "Ctrl 4", keywords: "history stats", run: go("insights") },
      { id: "g-settings", group: "Go to", icon: "settings", label: "Settings", hint: "Ctrl 5", keywords: "preferences uninstall", run: go("settings") },
    );
    for (const t of tasks.filter(t => t.status === "planned")) {
      list.push({ id: `t-${t.id}`, group: "Today's tasks", icon: "play", label: `Start: ${t.title}`,
        run: () => nav.startFocus({ title: t.title, minutes: Math.min(prefs.focusMinutes, t.estimateMinutes ?? prefs.focusMinutes), taskId: t.id }) });
    }
    return list;
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [query, tasks, prefs.focusMinutes, prefs.theme]);

  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  const shown = commands.filter(c => c.id === "block" || words.every(w => `${c.label} ${c.keywords ?? ""} ${c.group}`.toLowerCase().includes(w)));
  const index = Math.min(active, Math.max(0, shown.length - 1));

  function onKeyDown(e: React.KeyboardEvent) {
    if (e.key === "ArrowDown") { e.preventDefault(); setActive((index + 1) % Math.max(1, shown.length)); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setActive((index - 1 + shown.length) % Math.max(1, shown.length)); }
    else if (e.key === "Enter") { e.preventDefault(); shown[index]?.run(); }
    else if (e.key === "Escape") { e.preventDefault(); onClose(); }
  }

  let lastGroup = "";
  return (
    <div className="scrim" onMouseDown={e => { if (e.target === e.currentTarget) onClose(); }}>
      <div className="palette" role="dialog" aria-modal="true" aria-label="Command palette" onKeyDown={onKeyDown}>
        <input autoFocus aria-label="Search or type a command" placeholder={`Search, or try “block twitch 9-5”`}
          value={query} onChange={e => { setQuery(e.target.value); setActive(0); }}
          role="combobox" aria-expanded="true" aria-controls="palette-list" aria-activedescendant={shown[index] ? `cmd-${shown[index].id}` : undefined} />
        <ul id="palette-list" role="listbox">
          {shown.length === 0 && <li className="none">Nothing matches. Try “plan”, “break” or “block reddit”.</li>}
          {shown.map((c, i) => {
            const header = c.group !== lastGroup;
            lastGroup = c.group;
            return (
              <li key={c.id} role="presentation">
                {header && <div className="group">{c.group}</div>}
                <button type="button" id={`cmd-${c.id}`} role="option" aria-selected={i === index} data-active={i === index}
                  onMouseEnter={() => setActive(i)} onClick={c.run}>
                  <Icon name={c.icon} size={16} />
                  <span>{c.label}</span>
                  {c.hint && <span className="cmd-hint">{c.hint}</span>}
                </button>
              </li>
            );
          })}
        </ul>
        <div className="palette-foot"><span>↑↓ to move</span><span>Enter to run</span><span>Esc to close</span></div>
      </div>
    </div>
  );
}
