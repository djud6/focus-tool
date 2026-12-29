"""Generate template-based training dumps with exact gold answers.

The test set is hand-written; this generator uses its own task pool and phrasings so the two do not overlap.
Usage: python gen_train.py --n 400 --seed 1 --out data/train.jsonl
"""
import argparse
import calendar
import datetime as dt
import json
import random

from run_bench import SYSTEM_PROMPT_V3

# (phrase as written in the dump, title, short name used when the writer comes back to it)
TASKS = [
    ("book a haircut", "Book a haircut", "haircut"),
    ("fix the wobbly chair", "Fix the wobbly chair", "chair"),
    ("renew my bus pass", "Renew bus pass", "bus pass"),
    ("email the recruiter back", "Email the recruiter back", "recruiter"),
    ("defrost the freezer", "Defrost the freezer", "freezer"),
    ("send the thank you note to aunt mei", "Send thank you note to Aunt Mei", "thank you note"),
    ("upload the lab report", "Upload the lab report", "lab report"),
    ("call the council about the bins", "Call the council about the bins", "bins"),
    ("hang the new curtains", "Hang the new curtains", "curtains"),
    ("back up my laptop", "Back up laptop", "backup"),
    ("pay the phone bill", "Pay the phone bill", "phone bill"),
    ("sign the permission slip for ella", "Sign Ella's permission slip", "permission slip"),
    ("order a new charger", "Order a new charger", "charger"),
    ("take the recycling out", "Take the recycling out", "recycling"),
    ("finish the code review for omar", "Finish Omar's code review", "code review"),
    ("book the physio appointment", "Book physio appointment", "physio"),
    ("write the project proposal", "Write the project proposal", "proposal"),
    ("cancel the streaming trial", "Cancel the streaming trial", "streaming trial"),
    ("vacuum the stairs", "Vacuum the stairs", "stairs"),
    ("print the boarding passes", "Print boarding passes", "boarding passes"),
    ("message the group chat about the trip", "Message group chat about the trip", "trip"),
    ("replace the smoke alarm battery", "Replace smoke alarm battery", "smoke alarm"),
    ("submit the reimbursement form", "Submit the reimbursement form", "reimbursement"),
    ("buy a gift for the secret santa", "Buy secret santa gift", "secret santa"),
    ("prep the agenda for standup", "Prep the standup agenda", "agenda"),
    ("collect the parcel from the locker", "Collect parcel from the locker", "parcel"),
    ("study chapter 7 for biology", "Study biology chapter 7", "biology"),
    ("clean the oven", "Clean the oven", "oven"),
    ("book the mot for the car", "Book the car's MOT", "mot"),
    ("reply to the school newsletter survey", "Reply to the school survey", "survey"),
    ("organise the shared drive", "Organise the shared drive", "shared drive"),
    ("pick up the photo prints", "Pick up photo prints", "photo prints"),
    ("transfer money to savings", "Transfer money to savings", "savings"),
    ("fill in the visa form", "Fill in the visa form", "visa form"),
    ("descale the kettle", "Descale the kettle", "kettle"),
    ("ring grandad", "Ring grandad", "grandad"),
    ("update the team spreadsheet", "Update the team spreadsheet", "spreadsheet"),
    ("return the rental skis", "Return the rental skis", "skis"),
    ("book tickets for the concert", "Book concert tickets", "concert"),
    ("trim the hedge", "Trim the hedge", "hedge"),
    ("send my portfolio to the agency", "Send portfolio to the agency", "portfolio"),
    ("get the bike serviced", "Get the bike serviced", "bike"),
    ("write up the meeting notes", "Write up the meeting notes", "meeting notes"),
    ("buy new running shoes", "Buy new running shoes", "running shoes"),
    ("sort the tax receipts", "Sort the tax receipts", "receipts"),
    ("check the boiler pressure", "Check the boiler pressure", "boiler"),
    ("confirm the venue booking", "Confirm the venue booking", "venue"),
    ("practice the piano piece", "Practice the piano piece", "piano"),
    ("mail the signed lease", "Mail the signed lease", "lease"),
    ("donate the old clothes", "Donate the old clothes", "old clothes"),
    ("set up the new router", "Set up the new router", "router"),
    ("book a table for dinner with sam", "Book dinner table with Sam", "table"),
    ("schedule the 1:1 with my manager", "Schedule 1:1 with manager", "1:1"),
    ("renew the car insurance", "Renew the car insurance", "car insurance"),
    ("tidy the desk", "Tidy the desk", "desk"),
    ("make the dentist referral call", "Make the dentist referral call", "referral"),
    ("finish the online safety course", "Finish the online safety course", "safety course"),
    ("water the balcony herbs", "Water the balcony herbs", "herbs"),
    ("send the deposit to the landlord", "Send the deposit to the landlord", "deposit"),
    ("label the moving boxes", "Label the moving boxes", "moving boxes"),
]
SHOPPING = [
    "shopping: rice, onions, washing up liquid",
    "need to grab bananas, oat milk and bin bags",
    "shopping list - pasta, tomatoes, cheese, coffee",
    "buy toothpaste, shampoo and plasters",
]
DROPS = [
    ("maybe learn to knit", "knitting", ["nah forget the knitting", "knitting is not happening", "scratch the knitting idea"]),
    ("could start a blog", "blog", ["the blog idea is silly, skip it", "no blog, not now", "forget the blog"]),
    ("thinking of redoing the kitchen", "kitchen", ["kitchen redo can wait, not doing it", "forget the kitchen thing"]),
    ("maybe get a cat?", "cat", ["no cat, landlord says no", "cat idea is off"]),
    ("should i try a marathon", "marathon", ["marathon is not realistic, drop it", "no marathon lol"]),
    ("maybe sell my old camera", "camera", ["keeping the camera actually", "forget selling the camera"]),
    ("could join a choir", "choir", ["choir is too much right now, no", "skip the choir"]),
    ("maybe repaint the fence", "fence", ["fence can stay as it is, not doing it", "forget the fence"]),
]
VENTS = [
    "my head is all over the place", "i hate how much i procrastinate", "everything feels like too much",
    "im so tired today", "why am i like this", "i feel guilty about everything i havent done",
    "wish i was more organised", "feeling a bit better than yesterday", "honestly so stressed",
    "i never get anything done on mondays", "my brain wont shut up", "ugh",
]
FILLERS = ["ok", "right", "um", "so", "anyway", "also", "and", "oh"]
REVISIT = ["oh and the {s}, dont forget", "the {s} is really important", "back to the {s}, need to actually do it",
           "the {s} still needs doing", "re the {s}, that one first"]
CHANGE = ["actually the {s} is now due {d}", "wait the {s} moved to {d}", "update: {s} needs to be done {d} instead",
          "scratch that, {s} by {d}"]


def ordinal(n):
    return f"{n}{'th' if 11 <= n % 100 <= 13 else {1: 'st', 2: 'nd', 3: 'rd'}.get(n % 10, 'th')}"


def deadline_phrase(ref, rng):
    """Return (phrase, iso date) for a deadline relative to ref."""
    kind = rng.choice(["today", "tonight", "tomorrow", "weekday", "weekday", "nth", "month_day"])
    if kind in ("today", "tonight"):
        return kind, ref.isoformat()
    if kind == "tomorrow":
        return "tomorrow", (ref + dt.timedelta(days=1)).isoformat()
    if kind == "weekday":
        ahead = rng.randint(1, 7)
        d = ref + dt.timedelta(days=ahead)
        return d.strftime("%A").lower(), d.isoformat()
    if kind == "nth":
        d = ref + dt.timedelta(days=rng.randint(2, 25))
        return f"the {ordinal(d.day)}", d.isoformat()
    d = ref + dt.timedelta(days=rng.randint(5, 60))
    return f"{calendar.month_name[d.month].lower()} {d.day}", d.isoformat()


def attach(phrase, dl, rng):
    pre = rng.choice(["by ", "before ", "due ", "on ", ""]) if not dl[0].startswith(("today", "tonight", "tomorrow")) else ""
    if pre == "before ":
        pre = "by "  # "before X" is ambiguous about the date, so the generator never uses it
    return rng.choice([f"{phrase} {pre}{dl[0]}", f"{dl[0]}: {phrase}"])


def make_dump(rng):
    ref = dt.date(2026, 12, 1) + dt.timedelta(days=rng.randint(0, 120))
    n = rng.choice([0, 1, 1, 2, 2, 3, 3, 4, 5])
    picked = rng.sample(TASKS, n)
    gold, beats, later = [], [], []
    for phrase, title, short in picked:
        has_dl = rng.random() < 0.4
        dl = deadline_phrase(ref, rng) if has_dl else None
        quote = attach(phrase, dl, rng) if dl else phrase
        item = {"title": title, "when": dl[0] if dl else None, "source_quote": quote}
        gold.append(item)
        beats.append(quote)
        r = rng.random()
        if r < 0.2:
            later.append(rng.choice(REVISIT).format(s=short))
        elif r < 0.35:
            new = deadline_phrase(ref, rng)
            later.append(rng.choice(CHANGE).format(s=short, d=new[0]))
            item["when"] = new[0]
    if rng.random() < 0.25:
        quote = rng.choice(SHOPPING)
        gold.append({"title": "Buy groceries", "when": None, "source_quote": quote})
        beats.append(quote)
    if rng.random() < 0.35:
        idea, short, drops = rng.choice(DROPS)
        beats.insert(rng.randint(0, len(beats)), idea)
        later.append(rng.choice(drops))
    for _ in range(rng.choice([0, 0, 1, 2])):
        beats.insert(rng.randint(0, len(beats)), rng.choice(VENTS))
    if len(beats) >= 2 and rng.random() < 0.3:  # two tasks in one sentence
        i = rng.randrange(len(beats) - 1)
        beats[i:i + 2] = [f"{beats[i]} and {beats[i + 1]}"]
    beats += later
    beats = [f"{rng.choice(FILLERS)} {b}" if rng.random() < 0.2 else b for b in beats]
    sep = rng.choice([". ", ". ", ", ", "\n", " - "])
    text = sep.join(beats)
    if rng.random() < 0.15:
        text = "\n".join(f"{i + 1} {b}" for i, b in enumerate(beats))
    if not text:
        return None
    # Gold tasks are listed in order of first mention.
    gold.sort(key=lambda g: text.find(g["source_quote"]))
    return ref, text, gold


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--n", type=int, default=400)
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--out", default="data/train-v3.jsonl")
    args = ap.parse_args()
    rng = random.Random(args.seed)
    rows = []
    while len(rows) < args.n:
        made = make_dump(rng)
        if not made:
            continue
        ref, text, gold = made
        assert all(g["source_quote"] in text for g in gold)
        assert all(g["when"] is None or g["when"] in text for g in gold)
        system = SYSTEM_PROMPT_V3
        rows.append({
            "prompt": [{"role": "system", "content": system}, {"role": "user", "content": text}],
            "completion": [{"role": "assistant", "content": json.dumps({"tasks": gold}, separators=(",", ":"))}],
        })
    with open(args.out, "w", encoding="utf-8") as f:
        for r in rows:
            f.write(json.dumps(r) + "\n")
    print(f"wrote {len(rows)} examples to {args.out}")


if __name__ == "__main__":
    main()
