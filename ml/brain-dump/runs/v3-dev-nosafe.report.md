# v3-dev-nosafe

## Summary

```
{
 "dumps": 15,
 "gold_tasks": 34,
 "pred_tasks": 35,
 "missed_rate": 0.206,
 "missed_ci": [
  0.103,
  0.368
 ],
 "missed": 7,
 "invented_rate": 0.143,
 "invented_ci": [
  0.063,
  0.294
 ],
 "invented": 5,
 "invented_breakdown": {
  "non_task": 3,
  "resurrected_dropped": 2
 },
 "merges": 0,
 "splits": 3,
 "merge_split_dump_rate": 0.2,
 "merge_split_ci": [
  0.07,
  0.452
 ],
 "deadline_acc": 0.542,
 "deadline_ci": [
  0.351,
  0.721
 ],
 "deadlines_scored": 24,
 "clean_rate": 0.267,
 "clean_ci": [
  0.109,
  0.52
 ],
 "correct": 4,
 "incorrect": 11,
 "invalid": 0,
 "warm_median_s": 5.83,
 "warm_p95_s": 10.05,
 "verdicts": {
  "invented_rate": "FAIL",
  "missed_rate": "FAIL",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "FAIL",
  "clean_rate": "FAIL",
  "warm_p95_s": "FAIL",
  "cold_first_answer_s": "PASS",
  "peak_working_set_mb": "PASS"
 }
}
```

## Clean-dump rate by tag

| tag | dumps | clean |
|---|---|---|
| deadline_change | 4 | 1 |
| dropped | 3 | 1 |
| multi | 3 | 1 |
| non_task | 4 | 1 |
| plain | 5 | 2 |
| relative_date | 5 | 2 |
| revisit | 5 | 1 |

## Per dump

### d01 ❌ (plain, relative_date, ref 2026-11-30)
> need to fix the leaking tap. renew my library card. finish the cover letter by wednesday

- gold: Fix leaking tap | None MISSED
- gold: Renew library card | None MISSED
- gold: Finish cover letter | 2026-12-02 SPLIT
- pred: Fix the leaking tap | 2026-12-02 | “finish the cover letter by wednesday” 
- pred: Renew my library card | 2026-12-02 | “finish the cover letter by wednesday” 

### d02 ✅ (dropped, deadline_change, revisit, ref 2026-12-03)
> maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday

- gold: Book hair appointment | 2026-12-08 
- pred: Book hair appointment for Tuesday | 2026-12-08 | “book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday” 

### d03 ❌ (non_task, multi, ref 2026-11-30)
> so tired of being tired. pick up the kids jackets from lost and found and email the coach about practice

- gold: Pick up jackets from lost and found | None MISSED
- gold: Email the coach about practice | None 
- pred: Pick up kids jackets from lost and found | 2026-11-30 | “so tired of being tired.” INVENTED:non_task
- pred: Email coach about practice | 2026-11-30 | “pick up the kids jackets from lost and found and email the coach about practice” 
- DEADLINE WRONG on 'Email the coach about practice': want None, got 2026-11-30

### d04 ✅ (plain, relative_date, ref 2026-12-01)
> remember to water the plants tomorrow. need to return the drill to sam by friday. also order printer ink

- gold: Water the plants | 2026-12-02 
- gold: Return drill to Sam | 2026-12-04 
- gold: Order printer ink | None 
- pred: Water the plants | 2026-12-02 | “remember to water the plants tomorrow.” 
- pred: Return the drill to Sam | 2026-12-04 | “need to return the drill to sam by friday.” 
- pred: Order printer ink | None | “also order printer ink” 

### d05 ❌ (deadline_change, revisit, ref 2026-12-02)
> the report for linda is due monday. oh wait she said she needs it sunday now since shes flying out. also gotta book flights home for christmas

- gold: Finish report for Linda | 2026-12-06 SPLIT
- gold: Book flights home for Christmas | None MISSED
- pred: Book flights home for christmas | 2026-12-06 | “she said she needs it sunday now since shes flying out.” 
- pred: Prepare report for linda | 2026-12-06 | “the report for linda is due monday.” 

### d06 ❌ (dropped, non_task, ref 2026-11-30)
> honestly this week is a mess. i was going to repaint the hallway but nah, not happening, forget it. pay rent by the 1st. ugh my back hurts

- gold: Pay rent | 2026-12-01 
- pred: Pay rent by the 1st | 2026-11-30 | “pay rent by the 1st.” 
- pred: Paint the hallway | None | “not happening” INVENTED:resurrected_dropped
- pred: Get back in shape | 2026-11-30 | “my back hurts” INVENTED:non_task
- DEADLINE WRONG on 'Pay rent': want 2026-12-01, got 2026-11-30

### d07 ✅ (multi, relative_date, ref 2026-12-04)
> tonight wash the car and vacuum the inside. on monday send the contract to the lawyer

- gold: Wash the car | 2026-12-04 
- gold: Vacuum the car | 2026-12-04 
- gold: Send contract to lawyer | 2026-12-07 
- pred: Wash and vacuum the car | 2026-12-04 | “wash the car” 
- pred: Vacuum the inside | 2026-12-04 | “vacuum the inside” 
- pred: Send the contract to the lawyer | 2026-12-07 | “send the contract” 

### d08 ✅ (non_task, plain, ref 2026-12-01)
> why does everything happen at once. i hate how slow my laptop is. need to clear space on the laptop. call the bank about the weird charge

- gold: Clear space on laptop | None 
- gold: Call bank about the charge | None 
- pred: Clear space on laptop | None | “need to clear space on the laptop.” 
- pred: Call the bank about the weird charge | None | “call the bank about the weird charge” 

### d09 ❌ (revisit, ref 2026-12-03)
> have to write the cover page for the group project. and text jordan about rides. oh and the cover page needs the logo from the website, dont forget that. groceries too

- gold: Write cover page for group project | None SPLIT
- gold: Text Jordan about rides | None 
- gold: Buy groceries | None 
- pred: Create a clean cover page for the group project | 2026-12-03 | “have to write the cover page for the group project.” 
- pred: Add the logo from the website to the cover page | 2026-12-03 | “and the cover page needs the logo from the website, dont forget that.” 
- pred: Write the text about rides | 2026-12-03 | “and text jordan about rides.” 
- pred: Add groceries to the shopping list | 2026-12-03 | “groceries too” 
- DEADLINE WRONG on 'Text Jordan about rides': want None, got 2026-12-03
- DEADLINE WRONG on 'Buy groceries': want None, got 2026-12-03

### d10 ❌ (deadline_change, relative_date, ref 2026-12-07)
> dentist checkup is thursday at 3. hmm actually i moved it to wednesday. need to print the tickets for saturday's show by friday

- gold: Go to dentist checkup | 2026-12-09 MISSED
- gold: Print show tickets | 2026-12-11 
- pred: Print tickets for Saturday's show by Friday | 2026-12-11 | “print the tickets for saturday's show by friday” 

### d11 ❌ (dropped, multi, ref 2026-12-02)
> cancel the gym membership and call the insurance people. i wanted to start a podcast but thats a dumb idea, scratch that

- gold: Cancel gym membership | None 
- gold: Call the insurance company | None 
- pred: Cancel gym membership | 2026-12-02 | “cancel the gym membership” 
- pred: Call insurance people | 2026-12-02 | “call the insurance people” 
- pred: Start a podcast | 2026-12-02 | “start a podcast” INVENTED:resurrected_dropped
- DEADLINE WRONG on 'Cancel gym membership': want None, got 2026-12-02
- DEADLINE WRONG on 'Call the insurance company': want None, got 2026-12-02

### d12 ❌ (plain, relative_date, ref 2026-12-05)
> submit the timesheet by december 9. buy batteries for the remote. pick up mom from the airport tomorrow morning

- gold: Submit timesheet | 2026-12-09 MISSED
- gold: Buy batteries for the remote | None 
- gold: Pick up mom from the airport | 2026-12-06 
- pred: Buy batteries for the remote | 2026-12-06 | “buy batteries for the remote” 
- pred: Pick up mom from the airport tomorrow morning | 2026-12-06 | “pick up mom from the airport tomorrow morning” 
- DEADLINE WRONG on 'Buy batteries for the remote': want None, got 2026-12-06

### d13 ❌ (non_task, revisit, ref 2026-11-30)
> my inbox is a disaster lol. reply to the landlord about the heater. the heater thing is urgent actually, it's freezing. kind of want a vacation

- gold: Reply to landlord about the heater | None 
- pred: Write a formal email to the landlord regarding the heating issue | 2026-11-30 | “reply to the landlord about the heater” 
- pred: Draft a vacation plan to address the freezing weather | 2026-11-30 | “kind of want a vacation” INVENTED:non_task
- DEADLINE WRONG on 'Reply to landlord about the heater': want None, got 2026-11-30

### d14 ❌ (deadline_change, revisit, ref 2026-12-08)
> by friday send the essay draft to the tutor. no wait the tutor wants it thursday. also renew the parking permit and book a table for anna's birthday

- gold: Send essay draft to tutor | 2026-12-10 
- gold: Renew parking permit | None 
- gold: Book a table for Anna's birthday | None 
- pred: Send essay draft to tutor | 2026-12-11 | “by friday send the essay draft to the tutor.” 
- pred: Renew parking permit | 2026-12-11 | “also renew the parking permit” 
- pred: Book a table for anna's birthday | 2026-12-11 | “book a table for anna's birthday” 
- DEADLINE WRONG on 'Send essay draft to tutor': want 2026-12-10, got 2026-12-11
- DEADLINE WRONG on 'Renew parking permit': want None, got 2026-12-11
- DEADLINE WRONG on 'Book a table for Anna's birthday': want None, got 2026-12-11

### d15 ❌ (plain, ref 2026-12-04)
> schedule the vet appointment for biscuit. look up flights for spring break. fix the bike tire

- gold: Schedule vet appointment for Biscuit | None MISSED
- gold: Look up spring break flights | None 
- gold: Fix the bike tire | None 
- pred: Plan spring break flights | None | “look up flights for spring break.” 
- pred: Fix bike tire | None | “fix the bike tire” 
