# baseline-dev

## Summary

```
{
 "dumps": 15,
 "gold_tasks": 34,
 "pred_tasks": 34,
 "missed_rate": 0.0,
 "missed_ci": [
  0,
  0.102
 ],
 "missed": 0,
 "invented_rate": 0.0,
 "invented_ci": [
  0,
  0.102
 ],
 "invented": 0,
 "invented_breakdown": {},
 "merges": 0,
 "splits": 0,
 "merge_split_dump_rate": 0.0,
 "merge_split_ci": [
  0,
  0.204
 ],
 "deadline_acc": 1.0,
 "deadline_ci": [
  0.898,
  1
 ],
 "deadlines_scored": 34,
 "clean_rate": 1.0,
 "clean_ci": [
  0.796,
  1
 ],
 "correct": 15,
 "incorrect": 0,
 "invalid": 0,
 "warm_median_s": 0.0,
 "warm_p95_s": 0.0,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "INCONCLUSIVE",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "INCONCLUSIVE",
  "clean_rate": "PASS",
  "warm_p95_s": "PASS",
  "cold_first_answer_s": "PASS",
  "peak_working_set_mb": "PASS"
 }
}
```

## Clean-dump rate by tag

| tag | dumps | clean |
|---|---|---|
| deadline_change | 4 | 4 |
| dropped | 3 | 3 |
| multi | 3 | 3 |
| non_task | 4 | 4 |
| plain | 5 | 5 |
| relative_date | 5 | 5 |
| revisit | 5 | 5 |

## Per dump

### d01 ✅ (plain, relative_date, ref 2026-11-30)
> need to fix the leaking tap. renew my library card. finish the cover letter by wednesday

- gold: Fix leaking tap | None 
- gold: Renew library card | None 
- gold: Finish cover letter | 2026-12-02 
- pred: Fix the leaking tap | None | “need to fix the leaking tap” 
- pred: Renew my library card | None | “renew my library card” 
- pred: Finish the cover letter by wednesday | 2026-12-02 | “finish the cover letter by wednesday” 

### d02 ✅ (dropped, deadline_change, revisit, ref 2026-12-03)
> maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday

- gold: Book hair appointment | 2026-12-08 
- pred: Book the hair appointment for saturday | 2026-12-08 | “book the hair appointment for saturday” 

### d03 ✅ (non_task, multi, ref 2026-11-30)
> so tired of being tired. pick up the kids jackets from lost and found and email the coach about practice

- gold: Pick up jackets from lost and found | None 
- gold: Email the coach about practice | None 
- pred: Pick up the kids jackets from lost and found | None | “pick up the kids jackets from lost and found” 
- pred: Email the coach about practice | None | “and email the coach about practice” 

### d04 ✅ (plain, relative_date, ref 2026-12-01)
> remember to water the plants tomorrow. need to return the drill to sam by friday. also order printer ink

- gold: Water the plants | 2026-12-02 
- gold: Return drill to Sam | 2026-12-04 
- gold: Order printer ink | None 
- pred: Water the plants tomorrow | 2026-12-02 | “remember to water the plants tomorrow” 
- pred: Return the drill to sam by friday | 2026-12-04 | “need to return the drill to sam by friday” 
- pred: Order printer ink | None | “also order printer ink” 

### d05 ✅ (deadline_change, revisit, ref 2026-12-02)
> the report for linda is due monday. oh wait she said she needs it sunday now since shes flying out. also gotta book flights home for christmas

- gold: Finish report for Linda | 2026-12-06 
- gold: Book flights home for Christmas | None 
- pred: The report for linda is due monday | 2026-12-06 | “the report for linda is due monday” 
- pred: Book flights home for christmas | None | “also gotta book flights home for christmas” 

### d06 ✅ (dropped, non_task, ref 2026-11-30)
> honestly this week is a mess. i was going to repaint the hallway but nah, not happening, forget it. pay rent by the 1st. ugh my back hurts

- gold: Pay rent | 2026-12-01 
- pred: Pay rent by the 1st | 2026-12-01 | “pay rent by the 1st” 

### d07 ✅ (multi, relative_date, ref 2026-12-04)
> tonight wash the car and vacuum the inside. on monday send the contract to the lawyer

- gold: Wash the car | 2026-12-04 
- gold: Vacuum the car | 2026-12-04 
- gold: Send contract to lawyer | 2026-12-07 
- pred: Tonight wash the car | 2026-12-04 | “tonight wash the car” 
- pred: Vacuum the inside | 2026-12-04 | “and vacuum the inside” 
- pred: On monday send the contract to the lawyer | 2026-12-07 | “on monday send the contract to the lawyer” 

### d08 ✅ (non_task, plain, ref 2026-12-01)
> why does everything happen at once. i hate how slow my laptop is. need to clear space on the laptop. call the bank about the weird charge

- gold: Clear space on laptop | None 
- gold: Call bank about the charge | None 
- pred: Clear space on the laptop | None | “need to clear space on the laptop” 
- pred: Call the bank about the weird charge | None | “call the bank about the weird charge” 

### d09 ✅ (revisit, ref 2026-12-03)
> have to write the cover page for the group project. and text jordan about rides. oh and the cover page needs the logo from the website, dont forget that. groceries too

- gold: Write cover page for group project | None 
- gold: Text Jordan about rides | None 
- gold: Buy groceries | None 
- pred: Write the cover page for the group project | None | “have to write the cover page for the group project” 
- pred: Text jordan about rides | None | “and text jordan about rides” 
- pred: Groceries too | None | “groceries too” 

### d10 ✅ (deadline_change, relative_date, ref 2026-12-07)
> dentist checkup is thursday at 3. hmm actually i moved it to wednesday. need to print the tickets for saturday's show by friday

- gold: Go to dentist checkup | 2026-12-09 
- gold: Print show tickets | 2026-12-11 
- pred: Dentist checkup is thursday at 3 | 2026-12-09 | “dentist checkup is thursday at 3” 
- pred: Print the tickets for saturday's show by friday | 2026-12-11 | “need to print the tickets for saturday's show by friday” 

### d11 ✅ (dropped, multi, ref 2026-12-02)
> cancel the gym membership and call the insurance people. i wanted to start a podcast but thats a dumb idea, scratch that

- gold: Cancel gym membership | None 
- gold: Call the insurance company | None 
- pred: Cancel the gym membership | None | “cancel the gym membership” 
- pred: Call the insurance people | None | “and call the insurance people” 

### d12 ✅ (plain, relative_date, ref 2026-12-05)
> submit the timesheet by december 9. buy batteries for the remote. pick up mom from the airport tomorrow morning

- gold: Submit timesheet | 2026-12-09 
- gold: Buy batteries for the remote | None 
- gold: Pick up mom from the airport | 2026-12-06 
- pred: Submit the timesheet by december 9 | 2026-12-09 | “submit the timesheet by december 9” 
- pred: Buy batteries for the remote | None | “buy batteries for the remote” 
- pred: Pick up mom from the airport tomorrow morning | 2026-12-06 | “pick up mom from the airport tomorrow morning” 

### d13 ✅ (non_task, revisit, ref 2026-11-30)
> my inbox is a disaster lol. reply to the landlord about the heater. the heater thing is urgent actually, it's freezing. kind of want a vacation

- gold: Reply to landlord about the heater | None 
- pred: Reply to the landlord about the heater | None | “reply to the landlord about the heater” 

### d14 ✅ (deadline_change, revisit, ref 2026-12-08)
> by friday send the essay draft to the tutor. no wait the tutor wants it thursday. also renew the parking permit and book a table for anna's birthday

- gold: Send essay draft to tutor | 2026-12-10 
- gold: Renew parking permit | None 
- gold: Book a table for Anna's birthday | None 
- pred: By friday send the essay draft to the tutor | 2026-12-10 | “by friday send the essay draft to the tutor” 
- pred: Renew the parking permit | None | “also renew the parking permit” 
- pred: Book a table for anna's birthday | None | “and book a table for anna's birthday” 

### d15 ✅ (plain, ref 2026-12-04)
> schedule the vet appointment for biscuit. look up flights for spring break. fix the bike tire

- gold: Schedule vet appointment for Biscuit | None 
- gold: Look up spring break flights | None 
- gold: Fix the bike tire | None 
- pred: Schedule the vet appointment for biscuit | None | “schedule the vet appointment for biscuit” 
- pred: Look up flights for spring break | None | “look up flights for spring break” 
- pred: Fix the bike tire | None | “fix the bike tire” 
