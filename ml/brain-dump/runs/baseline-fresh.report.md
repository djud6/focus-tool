# baseline-fresh

## Summary

```
{
 "dumps": 20,
 "gold_tasks": 45,
 "pred_tasks": 46,
 "missed_rate": 0.022,
 "missed_ci": [
  0.004,
  0.116
 ],
 "missed": 1,
 "invented_rate": 0.0,
 "invented_ci": [
  0,
  0.077
 ],
 "invented": 0,
 "invented_breakdown": {},
 "merges": 0,
 "splits": 2,
 "merge_split_dump_rate": 0.1,
 "merge_split_ci": [
  0.028,
  0.301
 ],
 "deadline_acc": 1.0,
 "deadline_ci": [
  0.916,
  1
 ],
 "deadlines_scored": 42,
 "clean_rate": 0.85,
 "clean_ci": [
  0.64,
  0.948
 ],
 "correct": 17,
 "incorrect": 3,
 "invalid": 0,
 "warm_median_s": 0.0,
 "warm_p95_s": 0.0,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "INCONCLUSIVE",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "PASS",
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
| deadline_change | 4 | 2 |
| dropped | 5 | 5 |
| multi | 4 | 4 |
| non_task | 5 | 5 |
| plain | 5 | 5 |
| relative_date | 9 | 8 |
| revisit | 5 | 3 |

## Per dump

### f01 ✅ (plain, relative_date, ref 2026-12-09)
> call grandma tonight. get the car inspected before december 20. also clean out the fridge

- gold: Call grandma | 2026-12-09 
- gold: Get the car inspected | 2026-12-20 
- gold: Clean out the fridge | None 
- pred: Call grandma tonight | 2026-12-09 | “call grandma tonight” 
- pred: Get the car inspected before december 20 | 2026-12-20 | “get the car inspected before december 20” 
- pred: Clean out the fridge | None | “also clean out the fridge” 

### f02 ❌ (deadline_change, revisit, ref 2026-12-10)
> the bake sale is saturday so make the cookies friday. oh wait, the bake sale got pushed to sunday, so make cookies saturday. and buy sprinkles

- gold: Make cookies for the bake sale | 2026-12-12 MISSED
- gold: Buy sprinkles | None 
- pred: Buy sprinkles | None | “and buy sprinkles” 

### f03 ✅ (dropped, ref 2026-12-07)
> maybe i should learn guitar. renew my passport, it expires in march. nah guitar can wait till summer. email professor kim about the extension

- gold: Renew passport | None 
- gold: Email Professor Kim about the extension | None 
- pred: Renew my passport, it expires in march | None | “renew my passport, it expires in march” 
- pred: Email professor kim about the extension | None | “email professor kim about the extension” 

### f04 ✅ (non_task, relative_date, ref 2026-12-01)
> stressed about money again. i feel like i never sleep. transfer rent money to the joint account by thursday

- gold: Transfer rent money to joint account | 2026-12-03 
- pred: Transfer rent money to the joint account by thursday | 2026-12-03 | “transfer rent money to the joint account by thursday” 

### f05 ✅ (multi, relative_date, ref 2026-12-11)
> tomorrow pick up the dry cleaning and drop off the donation bags. wrap the gifts

- gold: Pick up dry cleaning | 2026-12-12 
- gold: Drop off donation bags | 2026-12-12 
- gold: Wrap the gifts | None 
- pred: Tomorrow pick up the dry cleaning | 2026-12-12 | “tomorrow pick up the dry cleaning” 
- pred: Drop off the donation bags | 2026-12-12 | “and drop off the donation bags” 
- pred: Wrap the gifts | None | “wrap the gifts” 

### f06 ✅ (revisit, ref 2026-12-02)
> need to update my resume. book the meeting room for the workshop. for the resume add the new internship. and call the plumber

- gold: Update resume | None 
- gold: Book meeting room for the workshop | None 
- gold: Call the plumber | None 
- pred: Update my resume | None | “need to update my resume” 
- pred: Book the meeting room for the workshop | None | “book the meeting room for the workshop” 
- pred: Call the plumber | None | “and call the plumber” 

### f07 ❌ (deadline_change, ref 2026-12-03)
> submit the scholarship essay by friday. wait, i misread, it's due wednesday. also buy a new hdmi cable

- gold: Submit scholarship essay | 2026-12-09 SPLIT
- gold: Buy HDMI cable | None 
- pred: Submit the scholarship essay by friday | 2026-12-04 | “submit the scholarship essay by friday” 
- pred: Wait, i misread, it's due wednesday | 2026-12-09 | “wait, i misread, it's due wednesday” 
- pred: Buy a new hdmi cable | None | “also buy a new hdmi cable” 

### f08 ✅ (dropped, multi, ref 2026-12-08)
> fold the laundry and put away the dishes. was thinking about redoing the garden this weekend but forget that, too cold

- gold: Fold the laundry | None 
- gold: Put away the dishes | None 
- pred: Fold the laundry | None | “fold the laundry” 
- pred: Put away the dishes | None | “and put away the dishes” 

### f09 ✅ (non_task, plain, ref 2026-11-30)
> ugh mondays. i really wish i had more free time. send the invoice to the client. order contact lenses

- gold: Send invoice to the client | None 
- gold: Order contact lenses | None 
- pred: Send the invoice to the client | None | “send the invoice to the client” 
- pred: Order contact lenses | None | “order contact lenses” 

### f10 ✅ (plain, relative_date, ref 2026-12-04)
> pay the water bill by december 10. text maya happy birthday today. sharpen the kitchen knives

- gold: Pay water bill | 2026-12-10 
- gold: Text Maya happy birthday | 2026-12-04 
- gold: Sharpen kitchen knives | None 
- pred: Pay the water bill by december 10 | 2026-12-10 | “pay the water bill by december 10” 
- pred: Text maya happy birthday today | 2026-12-04 | “text maya happy birthday today” 
- pred: Sharpen the kitchen knives | None | “sharpen the kitchen knives” 

### f11 ✅ (deadline_change, revisit, ref 2026-12-09)
> have to finish the lab writeup by thursday. and call the electrician. the lab writeup, prof said friday is fine now. and buy stamps

- gold: Finish lab writeup | 2026-12-11 
- gold: Call the electrician | None 
- gold: Buy stamps | None 
- pred: Finish the lab writeup by thursday | 2026-12-11 | “have to finish the lab writeup by thursday” 
- pred: Call the electrician | None | “and call the electrician” 
- pred: Buy stamps | None | “and buy stamps” 

### f12 ✅ (dropped, non_task, relative_date, ref 2026-12-06)
> i'm kinda burnt out. i should reorganize the closet, actually no, not this week. return the library dvd tomorrow

- gold: Return library DVD | 2026-12-07 
- pred: Return the library dvd tomorrow | 2026-12-07 | “return the library dvd tomorrow” 

### f13 ✅ (multi, ref 2026-12-01)
> email the team the agenda and set up the zoom link. book a flu shot

- gold: Email team the agenda | None 
- gold: Set up the Zoom link | None 
- gold: Book a flu shot | None 
- pred: Email the team the agenda | None | “email the team the agenda” 
- pred: Set up the zoom link | None | “and set up the zoom link” 
- pred: Book a flu shot | None | “book a flu shot” 

### f14 ✅ (plain, relative_date, ref 2026-12-10)
> get a haircut before saturday. on monday register for the winter classes. mail the tax documents

- gold: Get a haircut | 2026-12-12 
- gold: Register for winter classes | 2026-12-14 
- gold: Mail the tax documents | None 
- pred: Get a haircut before saturday | 2026-12-12 | “get a haircut before saturday” 
- pred: On monday register for the winter classes | 2026-12-14 | “on monday register for the winter classes” 
- pred: Mail the tax documents | None | “mail the tax documents” 

### f15 ✅ (non_task, revisit, ref 2026-12-02)
> feeling pretty unmotivated. need to study for the stats exam. oh and the stats studying should cover chapter 4 too. take out the trash

- gold: Study for stats exam | None 
- gold: Take out the trash | None 
- pred: Study for the stats exam | None | “need to study for the stats exam” 
- pred: Take out the trash | None | “take out the trash” 

### f16 ✅ (deadline_change, dropped, ref 2026-12-07)
> book the restaurant for wednesday. maybe a movie after, eh skip the movie. actually make the restaurant booking for thursday instead

- gold: Book the restaurant | 2026-12-10 
- pred: Book the restaurant for wednesday | 2026-12-10 | “book the restaurant for wednesday” 

### f17 ✅ (plain, ref 2026-12-05)
> replace the bathroom lightbulb. sign up for the 5k. ask nina for her notes

- gold: Replace bathroom lightbulb | None 
- gold: Sign up for the 5k | None 
- gold: Ask Nina for her notes | None 
- pred: Replace the bathroom lightbulb | None | “replace the bathroom lightbulb” 
- pred: Sign up for the 5k | None | “sign up for the 5k” 
- pred: Ask nina for her notes | None | “ask nina for her notes” 

### f18 ✅ (multi, relative_date, ref 2026-12-11)
> by monday finish the slides and email them to the manager. water the plants

- gold: Finish the slides | 2026-12-14 
- gold: Email slides to the manager | 2026-12-14 
- gold: Water the plants | None 
- pred: By monday finish the slides | 2026-12-14 | “by monday finish the slides” 
- pred: Email them to the manager | 2026-12-14 | “and email them to the manager” 
- pred: Water the plants | None | “water the plants” 

### f19 ✅ (non_task, dropped, relative_date, ref 2026-12-03)
> my neighbours are so loud lol. i was gonna bake bread but never mind. pick up the prescription on friday

- gold: Pick up the prescription | 2026-12-04 
- pred: Pick up the prescription on friday | 2026-12-04 | “pick up the prescription on friday” 

### f20 ❌ (revisit, relative_date, ref 2026-12-08)
> tomorrow call the vet about rex's shots. also write the thank you cards. oh the vet, ask about the flea meds too

- gold: Call the vet about Rex | 2026-12-09 SPLIT
- gold: Write thank you cards | None 
- pred: Tomorrow call the vet about rex's shots | 2026-12-09 | “tomorrow call the vet about rex's shots” 
- pred: Write the thank you cards | None | “also write the thank you cards” 
- pred: Ask about the flea meds too | None | “ask about the flea meds too” 
