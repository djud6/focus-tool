# v2-dev-nosafe

## Summary

```
{
 "dumps": 15,
 "gold_tasks": 34,
 "pred_tasks": 33,
 "missed_rate": 0.206,
 "missed_ci": [
  0.103,
  0.368
 ],
 "missed": 7,
 "invented_rate": 0.121,
 "invented_ci": [
  0.048,
  0.273
 ],
 "invented": 4,
 "invented_breakdown": {
  "resurrected_dropped": 2,
  "non_task": 2
 },
 "merges": 0,
 "splits": 2,
 "merge_split_dump_rate": 0.133,
 "merge_split_ci": [
  0.037,
  0.379
 ],
 "deadline_acc": 0.4,
 "deadline_ci": [
  0.234,
  0.593
 ],
 "deadlines_scored": 25,
 "clean_rate": 0.133,
 "clean_ci": [
  0.037,
  0.379
 ],
 "correct": 2,
 "incorrect": 12,
 "invalid": 1,
 "warm_median_s": 5.92,
 "warm_p95_s": 25.96,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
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
| deadline_change | 4 | 0 |
| dropped | 3 | 0 |
| multi | 3 | 1 |
| non_task | 4 | 0 |
| plain | 5 | 1 |
| relative_date | 5 | 2 |
| revisit | 5 | 0 |

## Per dump

### d01 ❌ (plain, relative_date, ref 2026-11-30)
> need to fix the leaking tap. renew my library card. finish the cover letter by wednesday

- gold: Fix leaking tap | None 
- gold: Renew library card | None 
- gold: Finish cover letter | 2026-12-02 
- pred: Fix the leaking tap | 2026-12-03 | “need to fix the leaking tap” 
- pred: Renew my library card | 2026-12-03 | “need to renew my library card” approx-quote
- pred: Finish the cover letter | 2026-12-02 | “finish the cover letter by wednesday” 
- DEADLINE WRONG on 'Fix leaking tap': want None, got 2026-12-03
- DEADLINE WRONG on 'Renew library card': want None, got 2026-12-03

### d02 ❌ (dropped, deadline_change, revisit, ref 2026-12-03)
> maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday

- gold: Book hair appointment | 2026-12-08 
- pred: Book hair appointment for Tuesday | 2026-12-04 | “book the hair appointment for saturday” 
- DEADLINE WRONG on 'Book hair appointment': want 2026-12-08, got 2026-12-04

### d03 ❌ (non_task, multi, ref 2026-11-30)
> so tired of being tired. pick up the kids jackets from lost and found and email the coach about practice

- gold: Pick up jackets from lost and found | None 
- gold: Email the coach about practice | None 
- pred: Pick up kids jackets from lost and found | None | “pick up the kids jackets from lost and found” 
- pred: Email the coach about practice | 2026-12-01 | “email the coach about practice” 
- DEADLINE WRONG on 'Email the coach about practice': want None, got 2026-12-01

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
- pred: Book flights home for christmas | 2026-12-03 | “she said she needs it sunday now since shes flying out.” 
- pred: Prepare report for linda | 2026-12-03 | “the report for linda is due monday.” 

### d06 ❌ (dropped, non_task, ref 2026-11-30)
> honestly this week is a mess. i was going to repaint the hallway but nah, not happening, forget it. pay rent by the 1st. ugh my back hurts

- gold: Pay rent | 2026-12-01 
- pred: Pay rent by the 1st | 2026-12-03 | “pay rent by the 1st.” 
- pred: Paint the hallway | 2026-12-03 | “not happening” INVENTED:resurrected_dropped
- pred: Get back in shape | 2026-12-01 | “my back hurts” INVENTED:non_task
- DEADLINE WRONG on 'Pay rent': want 2026-12-01, got 2026-12-03

### d07 ✅ (multi, relative_date, ref 2026-12-04)
> tonight wash the car and vacuum the inside. on monday send the contract to the lawyer

- gold: Wash the car | 2026-12-04 
- gold: Vacuum the car | 2026-12-04 
- gold: Send contract to lawyer | 2026-12-07 
- pred: Wash and vacuum the car | 2026-12-04 | “wash the car” 
- pred: Vacuum the inside | 2026-12-04 | “vacuum the inside” 
- pred: Send the contract to the lawyer | 2026-12-07 | “send the contract” 

### d08 ❌ (non_task, plain, ref 2026-12-01)
> why does everything happen at once. i hate how slow my laptop is. need to clear space on the laptop. call the bank about the weird charge

- gold: Clear space on laptop | None 
- gold: Call bank about the charge | None 
- pred: Clear space on laptop | 2026-12-02 | “need to clear space on the laptop” 
- pred: Call the bank about the weird charge | 2026-12-02 | “call the bank about the weird charge” 
- DEADLINE WRONG on 'Clear space on laptop': want None, got 2026-12-02
- DEADLINE WRONG on 'Call bank about the charge': want None, got 2026-12-02

### d09 ❌ (revisit, ref 2026-12-03)
> have to write the cover page for the group project. and text jordan about rides. oh and the cover page needs the logo from the website, dont forget that. groceries too

- gold: Write cover page for group project | None MISSED
- gold: Text Jordan about rides | None MISSED
- gold: Buy groceries | None MISSED

### d10 ❌ (deadline_change, relative_date, ref 2026-12-07)
> dentist checkup is thursday at 3. hmm actually i moved it to wednesday. need to print the tickets for saturday's show by friday

- gold: Go to dentist checkup | 2026-12-09 MISSED
- gold: Print show tickets | 2026-12-11 
- pred: Print tickets for Saturday's show by Friday | 2026-12-11 | “print the tickets for saturday's show by friday” 

### d11 ❌ (dropped, multi, ref 2026-12-02)
> cancel the gym membership and call the insurance people. i wanted to start a podcast but thats a dumb idea, scratch that

- gold: Cancel gym membership | None 
- gold: Call the insurance company | None 
- pred: cancel gym membership | 2026-12-02 | “cancel the gym membership” 
- pred: call insurance people | 2026-12-02 | “call the insurance people” 
- pred: start a podcast | 2026-12-03 | “start a podcast” INVENTED:resurrected_dropped
- DEADLINE WRONG on 'Cancel gym membership': want None, got 2026-12-02
- DEADLINE WRONG on 'Call the insurance company': want None, got 2026-12-02

### d12 ❌ (plain, relative_date, ref 2026-12-05)
> submit the timesheet by december 9. buy batteries for the remote. pick up mom from the airport tomorrow morning

- gold: Submit timesheet | 2026-12-09 MISSED
- gold: Buy batteries for the remote | None 
- gold: Pick up mom from the airport | 2026-12-06 
- pred: Buy batteries for the remote | 2026-12-09 | “buy batteries for the remote” 
- pred: Pick up mom from the airport tomorrow morning | 2026-12-06 | “pick up mom from the airport” 
- DEADLINE WRONG on 'Buy batteries for the remote': want None, got 2026-12-09

### d13 ❌ (non_task, revisit, ref 2026-11-30)
> my inbox is a disaster lol. reply to the landlord about the heater. the heater thing is urgent actually, it's freezing. kind of want a vacation

- gold: Reply to landlord about the heater | None SPLIT
- pred: Write a formal email to the landlord | 2026-12-01 | “reply to the landlord” 
- pred: Draft a message about the urgent heating situation | 2026-12-01 | “the heater thing is urgent actually” 
- pred: Plan a vacation itinerary | 2026-12-01 | “kind of want a vacation” INVENTED:non_task

### d14 ❌ (deadline_change, revisit, ref 2026-12-08)
> by friday send the essay draft to the tutor. no wait the tutor wants it thursday. also renew the parking permit and book a table for anna's birthday

- gold: Send essay draft to tutor | 2026-12-10 
- gold: Renew parking permit | None 
- gold: Book a table for Anna's birthday | None 
- pred: Send essay draft to tutor | 2026-12-11 | “send the essay draft to the tutor.” 
- pred: Renew parking permit | 2026-12-10 | “renew the parking permit” 
- pred: Book a table for anna's birthday | 2026-12-10 | “book a table for anna's birthday” 
- DEADLINE WRONG on 'Send essay draft to tutor': want 2026-12-10, got 2026-12-11
- DEADLINE WRONG on 'Renew parking permit': want None, got 2026-12-10
- DEADLINE WRONG on 'Book a table for Anna's birthday': want None, got 2026-12-10

### d15 ❌ (plain, ref 2026-12-04)
> schedule the vet appointment for biscuit. look up flights for spring break. fix the bike tire

- gold: Schedule vet appointment for Biscuit | None MISSED
- gold: Look up spring break flights | None 
- gold: Fix the bike tire | None 
- pred: Plan spring break flights | 2026-12-10 | “look up flights for spring break” 
- pred: Fix bike tire | 2026-12-05 | “fix the bike tire” 
- DEADLINE WRONG on 'Look up spring break flights': want None, got 2026-12-10
- DEADLINE WRONG on 'Fix the bike tire': want None, got 2026-12-05
