# tuned-v3fix-q4-dev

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
 "deadline_acc": 0.853,
 "deadline_ci": [
  0.699,
  0.936
 ],
 "deadlines_scored": 34,
 "clean_rate": 0.667,
 "clean_ci": [
  0.417,
  0.848
 ],
 "correct": 10,
 "incorrect": 5,
 "invalid": 0,
 "warm_median_s": 4.31,
 "warm_p95_s": 8.47,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "INCONCLUSIVE",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "INCONCLUSIVE",
  "clean_rate": "INCONCLUSIVE",
  "warm_p95_s": "PASS",
  "cold_first_answer_s": "PASS",
  "peak_working_set_mb": "PASS"
 }
}
```

## Clean-dump rate by tag

| tag | dumps | clean |
|---|---|---|
| deadline_change | 4 | 0 |
| dropped | 3 | 2 |
| multi | 3 | 2 |
| non_task | 4 | 4 |
| plain | 5 | 5 |
| relative_date | 5 | 3 |
| revisit | 5 | 2 |

## Per dump

### d01 ✅ (plain, relative_date, ref 2026-11-30)
> need to fix the leaking tap. renew my library card. finish the cover letter by wednesday

- gold: Fix leaking tap | None 
- gold: Renew library card | None 
- gold: Finish cover letter | 2026-12-02 
- pred: Fix the leaking tap | None | “need to fix the leaking tap” 
- pred: Renew library card | None | “renew my library card” 
- pred: Finish the cover letter | 2026-12-02 | “finish the cover letter by wednesday” 

### d02 ❌ (dropped, deadline_change, revisit, ref 2026-12-03)
> maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday

- gold: Book hair appointment | 2026-12-08 
- pred: Book the hair appointment | None | “book the hair appointment for saturday” 
- DEADLINE WRONG on 'Book hair appointment': want 2026-12-08, got None

### d03 ✅ (non_task, multi, ref 2026-11-30)
> so tired of being tired. pick up the kids jackets from lost and found and email the coach about practice

- gold: Pick up jackets from lost and found | None 
- gold: Email the coach about practice | None 
- pred: Pick up kids jackets from lost and found | None | “pick up the kids jackets from lost and found” 
- pred: Email the coach about practice | None | “email the coach about practice” 

### d04 ✅ (plain, relative_date, ref 2026-12-01)
> remember to water the plants tomorrow. need to return the drill to sam by friday. also order printer ink

- gold: Water the plants | 2026-12-02 
- gold: Return drill to Sam | 2026-12-04 
- gold: Order printer ink | None 
- pred: Water the plants | 2026-12-02 | “water the plants tomorrow” 
- pred: Return the drill to Sam | 2026-12-04 | “return the drill to sam by friday” 
- pred: Order printer ink | None | “order printer ink” 

### d05 ❌ (deadline_change, revisit, ref 2026-12-02)
> the report for linda is due monday. oh wait she said she needs it sunday now since shes flying out. also gotta book flights home for christmas

- gold: Finish report for Linda | 2026-12-06 
- gold: Book flights home for Christmas | None 
- pred: Finish Linda's report | None | “the report for linda is due monday” 
- pred: Book flights home | None | “book flights home for christmas” 
- DEADLINE WRONG on 'Finish report for Linda': want 2026-12-06, got None

### d06 ✅ (dropped, non_task, ref 2026-11-30)
> honestly this week is a mess. i was going to repaint the hallway but nah, not happening, forget it. pay rent by the 1st. ugh my back hurts

- gold: Pay rent | 2026-12-01 
- pred: Pay the rent | 2026-12-01 | “pay rent by the 1st” 

### d07 ❌ (multi, relative_date, ref 2026-12-04)
> tonight wash the car and vacuum the inside. on monday send the contract to the lawyer

- gold: Wash the car | 2026-12-04 
- gold: Vacuum the car | 2026-12-04 
- gold: Send contract to lawyer | 2026-12-07 
- pred: Wash the car | 2026-12-04 | “tonight wash the car” 
- pred: Vacuum the inside | None | “vacuum the inside” 
- pred: Send the contract to the lawyer | 2026-12-07 | “monday send the contract to the lawyer” 
- DEADLINE WRONG on 'Vacuum the car': want 2026-12-04, got None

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
- pred: Write the group project cover page | None | “have to write the cover page for the group project” 
- pred: Text Jordan about rides | None | “text jordan about rides” 
- pred: Buy groceries | None | “groceries too” 

### d10 ❌ (deadline_change, relative_date, ref 2026-12-07)
> dentist checkup is thursday at 3. hmm actually i moved it to wednesday. need to print the tickets for saturday's show by friday

- gold: Go to dentist checkup | 2026-12-09 
- gold: Print show tickets | 2026-12-11 
- pred: Dentist checkup | None | “dentist checkup is thursday at 3” 
- pred: Print tickets for saturday's show | 2026-12-11 | “print the tickets for saturday's show by friday” 
- DEADLINE WRONG on 'Go to dentist checkup': want 2026-12-09, got None

### d11 ✅ (dropped, multi, ref 2026-12-02)
> cancel the gym membership and call the insurance people. i wanted to start a podcast but thats a dumb idea, scratch that

- gold: Cancel gym membership | None 
- gold: Call the insurance company | None 
- pred: Cancel the gym membership | None | “cancel the gym membership” 
- pred: Call the insurance people | None | “call the insurance people” 

### d12 ✅ (plain, relative_date, ref 2026-12-05)
> submit the timesheet by december 9. buy batteries for the remote. pick up mom from the airport tomorrow morning

- gold: Submit timesheet | 2026-12-09 
- gold: Buy batteries for the remote | None 
- gold: Pick up mom from the airport | 2026-12-06 
- pred: Submit the timesheet | 2026-12-09 | “submit the timesheet by december 9” 
- pred: Buy remote batteries | None | “buy batteries for the remote” 
- pred: Pick up mom from the airport | 2026-12-06 | “pick up mom from the airport tomorrow morning” 

### d13 ✅ (non_task, revisit, ref 2026-11-30)
> my inbox is a disaster lol. reply to the landlord about the heater. the heater thing is urgent actually, it's freezing. kind of want a vacation

- gold: Reply to landlord about the heater | None 
- pred: Reply to the landlord about the heater | None | “reply to the landlord about the heater” 

### d14 ❌ (deadline_change, revisit, ref 2026-12-08)
> by friday send the essay draft to the tutor. no wait the tutor wants it thursday. also renew the parking permit and book a table for anna's birthday

- gold: Send essay draft to tutor | 2026-12-10 
- gold: Renew parking permit | None 
- gold: Book a table for Anna's birthday | None 
- pred: Send the essay draft to the tutor | None | “by friday send the essay draft to the tutor” 
- pred: Renew the parking permit | None | “renew the parking permit” 
- pred: Book Annan's birthday table | None | “book a table for anna's birthday” 
- DEADLINE WRONG on 'Send essay draft to tutor': want 2026-12-10, got None

### d15 ✅ (plain, ref 2026-12-04)
> schedule the vet appointment for biscuit. look up flights for spring break. fix the bike tire

- gold: Schedule vet appointment for Biscuit | None 
- gold: Look up spring break flights | None 
- gold: Fix the bike tire | None 
- pred: Schedule the vet appointment | None | “schedule the vet appointment for biscuit” 
- pred: Look up flights for spring break | None | “look up flights for spring break” 
- pred: Fix the bike tire | None | “fix the bike tire” 
