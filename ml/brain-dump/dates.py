"""Turn deadline words ("by thursday", "tomorrow", "december 15", "the 1st") into a date.

Rules follow PREREG.md: only a specific day counts; a weekday means the next one after today;
if several days are named, the last one wins (the writer's latest word). Anything else is None.
"""
import datetime as dt
import re

WEEKDAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"]
MONTHS = ["january", "february", "march", "april", "may", "june", "july",
          "august", "september", "october", "november", "december"]
MONTH_RE = r"(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*"
DAY_RE = r"(\d{1,2})(?:st|nd|rd|th)?"

PATTERNS = [
    ("today", re.compile(r"\b(today|tonight|this (?:morning|afternoon|evening))\b")),
    ("tomorrow", re.compile(r"\btomorrow\b")),
    ("weekday", re.compile(r"\b(" + "|".join(WEEKDAYS) + r")(?:'s)?\b")),
    ("month_day", re.compile(r"\b" + MONTH_RE + r"\.? " + DAY_RE + r"\b")),
    ("day_month", re.compile(r"\b" + DAY_RE + r" (?:of )?" + MONTH_RE + r"\b")),
    ("the_nth", re.compile(r"\bthe (\d{1,2})(?:st|nd|rd|th)\b")),
]


def _month(prefix):
    return next(i for i, m in enumerate(MONTHS, 1) if m.startswith(prefix[:3]))


def _on_or_after(ref, month, day):
    for year in (ref.year, ref.year + 1):
        try:
            d = dt.date(year, month, day)
        except ValueError:
            return None
        if d >= ref:
            return d
    return None


def _resolve(kind, m, ref):
    if kind == "today":
        return ref
    if kind == "tomorrow":
        return ref + dt.timedelta(days=1)
    if kind == "weekday":
        ahead = (WEEKDAYS.index(m.group(1)) - ref.weekday()) % 7 or 7
        return ref + dt.timedelta(days=ahead)
    if kind == "month_day":
        return _on_or_after(ref, _month(m.group(1)), int(m.group(2)))
    if kind == "day_month":
        return _on_or_after(ref, _month(m.group(2)), int(m.group(1)))
    if kind == "the_nth":
        day = int(m.group(1))
        nxt = (ref.replace(day=1) + dt.timedelta(days=32)).replace(day=1)
        for month_start in (ref.replace(day=1), nxt):
            try:
                d = month_start.replace(day=day)
            except ValueError:
                continue
            if d > ref:
                return d
    return None


def find_dates(text, ref):
    """All (position, date) pairs named in the text, in reading order."""
    text = text.lower()
    found = []
    for kind, pat in PATTERNS:
        for m in pat.finditer(text):
            d = _resolve(kind, m, ref)
            if d:
                found.append((m.start(), d))
    return sorted(found)


def resolve(text, ref):
    """The last specific day named in the text, as YYYY-MM-DD, or None."""
    if not text:
        return None
    if isinstance(ref, str):
        ref = dt.date.fromisoformat(ref)
    found = find_dates(text, ref)
    return found[-1][1].isoformat() if found else None


if __name__ == "__main__":
    ref = dt.date(2026, 11, 30)  # a Monday
    checks = {
        "by thursday": "2026-12-03", "tonight": "2026-11-30", "tomorrow": "2026-12-01",
        "due december 15": "2026-12-15", "by the 1st": "2026-12-01", "monday": "2026-12-07",
        "wednesday. wait, its friday now": "2026-12-04", "at some point": None, "next week": None,
        "15 jan": "2027-01-15", "saturday's show by friday": "2026-12-04",
    }
    for text, want in checks.items():
        got = resolve(text, ref)
        print(("ok  " if got == want else "FAIL"), repr(text), got)
