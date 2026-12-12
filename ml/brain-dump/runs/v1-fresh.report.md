# v1-fresh

## Summary

```
{
 "dumps": 20,
 "gold_tasks": 45,
 "pred_tasks": 51,
 "missed_rate": 0.044,
 "missed_ci": [
  0.012,
  0.148
 ],
 "missed": 2,
 "invented_rate": 0.078,
 "invented_ci": [
  0.031,
  0.185
 ],
 "invented": 4,
 "invented_breakdown": {
  "resurrected_dropped": 4
 },
 "merges": 0,
 "splits": 3,
 "merge_split_dump_rate": 0.15,
 "merge_split_ci": [
  0.052,
  0.36
 ],
 "deadline_acc": 0.1,
 "deadline_ci": [
  0.04,
  0.231
 ],
 "deadlines_scored": 40,
 "clean_rate": 0.0,
 "clean_ci": [
  0,
  0.161
 ],
 "correct": 0,
 "incorrect": 20,
 "invalid": 0,
 "warm_median_s": 8.35,
 "warm_p95_s": 13.12,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "INCONCLUSIVE",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "FAIL",
  "clean_rate": "FAIL",
  "warm_p95_s": "FAIL",
  "cold_first_answer_s": "PASS",
  "peak_working_set_mb": "FAIL"
 }
}
```

## Clean-dump rate by tag

| tag | dumps | clean |
|---|---|---|
| deadline_change | 4 | 0 |
| dropped | 5 | 0 |
| multi | 4 | 0 |
| non_task | 5 | 0 |
| plain | 5 | 0 |
| relative_date | 9 | 0 |
| revisit | 5 | 0 |

## Per dump

### f01 ❌ (plain, relative_date, ref 2026-12-09)
> call grandma tonight. get the car inspected before december 20. also clean out the fridge

- gold: Call grandma | 2026-12-09 
- gold: Get the car inspected | 2026-12-20 
- gold: Clean out the fridge | None 
- pred: Call Grandma | 2026-12-09 | “call grandma tonight.” 
- pred: Inspect Car | 2026-12-09 | “get the car inspected before december 20.” 
- pred: Clean Out Fridge | 2026-12-09 | “also clean out the fridge.” approx-quote
- DEADLINE WRONG on 'Get the car inspected': want 2026-12-20, got 2026-12-09
- DEADLINE WRONG on 'Clean out the fridge': want None, got 2026-12-09

### f02 ❌ (deadline_change, revisit, ref 2026-12-10)
> the bake sale is saturday so make the cookies friday. oh wait, the bake sale got pushed to sunday, so make cookies saturday. and buy sprinkles

- gold: Make cookies for the bake sale | 2026-12-12 MISSED
- gold: Buy sprinkles | None 
- pred: Buy sprinkles | 2026-12-10 | “the bake sale is saturday so make the cookies friday. oh wait, the bake sale got pushed to sunday, so make cookies saturday. and buy sprinkles” 
- DEADLINE WRONG on 'Buy sprinkles': want None, got 2026-12-10

### f03 ❌ (dropped, ref 2026-12-07)
> maybe i should learn guitar. renew my passport, it expires in march. nah guitar can wait till summer. email professor kim about the extension

- gold: Renew passport | None 
- gold: Email Professor Kim about the extension | None 
- pred: Email professor Kim about passport extension | 2026-12-07 | “email professor kim about the extension” 
- pred: Learn guitar | 2026-12-07 | “maybe i should learn guitar.” INVENTED:resurrected_dropped
- pred: Renew passport | 2026-12-07 | “renew my passport, it expires in march.” 
- pred: Wait till summer | 2026-12-07 | “guitar can wait till summer.” INVENTED:resurrected_dropped
- DEADLINE WRONG on 'Renew passport': want None, got 2026-12-07
- DEADLINE WRONG on 'Email Professor Kim about the extension': want None, got 2026-12-07

### f04 ❌ (non_task, relative_date, ref 2026-12-01)
> stressed about money again. i feel like i never sleep. transfer rent money to the joint account by thursday

- gold: Transfer rent money to joint account | 2026-12-03 
- pred: Transfer rent money to joint account by Thursday | 2026-12-04 | “transfer rent money to the joint account by thursday” 
- DEADLINE WRONG on 'Transfer rent money to joint account': want 2026-12-03, got 2026-12-04

### f05 ❌ (multi, relative_date, ref 2026-12-11)
> tomorrow pick up the dry cleaning and drop off the donation bags. wrap the gifts

- gold: Pick up dry cleaning | 2026-12-12 
- gold: Drop off donation bags | 2026-12-12 
- gold: Wrap the gifts | None 
- pred: Prepare dry cleaning | 2026-12-11 | “tomorrow pick up the dry cleaning” 
- pred: Prepare donation bags | 2026-12-11 | “drop off the donation bags” 
- pred: Wrap gifts | 2026-12-11 | “wrap the gifts” 
- DEADLINE WRONG on 'Pick up dry cleaning': want 2026-12-12, got 2026-12-11
- DEADLINE WRONG on 'Drop off donation bags': want 2026-12-12, got 2026-12-11
- DEADLINE WRONG on 'Wrap the gifts': want None, got 2026-12-11

### f06 ❌ (revisit, ref 2026-12-02)
> need to update my resume. book the meeting room for the workshop. for the resume add the new internship. and call the plumber

- gold: Update resume | None 
- gold: Book meeting room for the workshop | None 
- gold: Call the plumber | None 
- pred: Book meeting room for workshop | 2026-12-02 | “book the meeting room for the workshop.” 
- pred: Add new internship to resume | 2026-12-02 | “for the resume add the new internship.” 
- pred: Call the plumber | 2026-12-02 | “and call the plumber.” approx-quote
- DEADLINE WRONG on 'Update resume': want None, got 2026-12-02
- DEADLINE WRONG on 'Book meeting room for the workshop': want None, got 2026-12-02
- DEADLINE WRONG on 'Call the plumber': want None, got 2026-12-02

### f07 ❌ (deadline_change, ref 2026-12-03)
> submit the scholarship essay by friday. wait, i misread, it's due wednesday. also buy a new hdmi cable

- gold: Submit scholarship essay | 2026-12-09 
- gold: Buy HDMI cable | None 
- pred: Submit scholarship essay by Wednesday | 2026-12-05 | “submit the scholarship essay by friday. wait, i misread, it's due wednesday.” 
- pred: Buy a new HDMI cable | None | “also buy a new hdmi cable” 
- DEADLINE WRONG on 'Submit scholarship essay': want 2026-12-09, got 2026-12-05

### f08 ❌ (dropped, multi, ref 2026-12-08)
> fold the laundry and put away the dishes. was thinking about redoing the garden this weekend but forget that, too cold

- gold: Fold the laundry | None 
- gold: Put away the dishes | None 
- pred: fold laundry | 2026-12-08 | “fold the laundry” 
- pred: put away dishes | 2026-12-08 | “put away the dishes” 
- pred: redo garden | 2026-12-08 | “redoing the garden” INVENTED:resurrected_dropped
- DEADLINE WRONG on 'Fold the laundry': want None, got 2026-12-08
- DEADLINE WRONG on 'Put away the dishes': want None, got 2026-12-08

### f09 ❌ (non_task, plain, ref 2026-11-30)
> ugh mondays. i really wish i had more free time. send the invoice to the client. order contact lenses

- gold: Send invoice to the client | None 
- gold: Order contact lenses | None 
- pred: Send invoice to client | 2026-11-30 | “send the invoice to the client.” 
- pred: Order contact lenses | 2026-11-30 | “order contact lenses.” approx-quote
- DEADLINE WRONG on 'Send invoice to the client': want None, got 2026-11-30
- DEADLINE WRONG on 'Order contact lenses': want None, got 2026-11-30

### f10 ❌ (plain, relative_date, ref 2026-12-04)
> pay the water bill by december 10. text maya happy birthday today. sharpen the kitchen knives

- gold: Pay water bill | 2026-12-10 
- gold: Text Maya happy birthday | 2026-12-04 
- gold: Sharpen kitchen knives | None 
- pred: Pay water bill by December 10 | 2026-12-10 | “pay the water bill by december 10.” 
- pred: Sharpen kitchen knives | None | “sharpen the kitchen knives” 
- pred: Maya's birthday | None | “Maya happy birthday today.” 
- DEADLINE WRONG on 'Text Maya happy birthday': want 2026-12-04, got None

### f11 ❌ (deadline_change, revisit, ref 2026-12-09)
> have to finish the lab writeup by thursday. and call the electrician. the lab writeup, prof said friday is fine now. and buy stamps

- gold: Finish lab writeup | 2026-12-11 SPLIT
- gold: Call the electrician | None MISSED
- gold: Buy stamps | None 
- pred: Write the lab writeup by Thursday | 2026-12-11 | “prof said friday is fine now.” 
- pred: Call the electrician | 2026-12-11 | “have to finish the lab writeup by thursday.” 
- pred: Buy stamps | 2026-12-11 | “and buy stamps” 
- DEADLINE WRONG on 'Buy stamps': want None, got 2026-12-11

### f12 ❌ (dropped, non_task, relative_date, ref 2026-12-06)
> i'm kinda burnt out. i should reorganize the closet, actually no, not this week. return the library dvd tomorrow

- gold: Return library DVD | 2026-12-07 
- pred: Return library DVDs | 2026-12-06 | “return the library dvd tomorrow” 
- DEADLINE WRONG on 'Return library DVD': want 2026-12-07, got 2026-12-06

### f13 ❌ (multi, ref 2026-12-01)
> email the team the agenda and set up the zoom link. book a flu shot

- gold: Email team the agenda | None 
- gold: Set up the Zoom link | None 
- gold: Book a flu shot | None 
- pred: Send email to team with agenda | 2026-12-01 | “email the team the agenda” 
- pred: Set up Zoom link | 2026-12-01 | “set up the zoom link” 
- pred: Book flu shot | 2026-12-01 | “book a flu shot” 
- DEADLINE WRONG on 'Email team the agenda': want None, got 2026-12-01
- DEADLINE WRONG on 'Set up the Zoom link': want None, got 2026-12-01
- DEADLINE WRONG on 'Book a flu shot': want None, got 2026-12-01

### f14 ❌ (plain, relative_date, ref 2026-12-10)
> get a haircut before saturday. on monday register for the winter classes. mail the tax documents

- gold: Get a haircut | 2026-12-12 
- gold: Register for winter classes | 2026-12-14 
- gold: Mail the tax documents | None 
- pred: Get a haircut | 2026-12-16 | “get a haircut before saturday.” 
- pred: Register for winter classes | 2026-12-17 | “on monday register for the winter classes.” 
- pred: Mail tax documents | 2026-12-17 | “mail the tax documents” 
- DEADLINE WRONG on 'Get a haircut': want 2026-12-12, got 2026-12-16
- DEADLINE WRONG on 'Register for winter classes': want 2026-12-14, got 2026-12-17
- DEADLINE WRONG on 'Mail the tax documents': want None, got 2026-12-17

### f15 ❌ (non_task, revisit, ref 2026-12-02)
> feeling pretty unmotivated. need to study for the stats exam. oh and the stats studying should cover chapter 4 too. take out the trash

- gold: Study for stats exam | None 
- gold: Take out the trash | None SPLIT
- pred: Plan study schedule for Wednesday, 2026-12-02 | 2026-12-02 | “feeling pretty unmotivated. need to study for the stats exam.” 
- pred: Plan study schedule for Wednesday, 2026-12-02 | 2026-12-02 | “take out the trash” 
- pred: Plan study schedule for Wednesday, 2026-12-02 | 2026-12-02 | “take out the trash” 
- pred: Plan study schedule for Wednesday, 2026-12-02 | 2026-12-02 | “take out the trash” 
- DEADLINE WRONG on 'Study for stats exam': want None, got 2026-12-02

### f16 ❌ (deadline_change, dropped, ref 2026-12-07)
> book the restaurant for wednesday. maybe a movie after, eh skip the movie. actually make the restaurant booking for thursday instead

- gold: Book the restaurant | 2026-12-10 
- pred: Book restaurant for Thursday | 2026-12-07 | “book the restaurant for wednesday.” 
- pred: Skip the movie | 2026-12-07 | “maybe a movie after, eh skip the movie.” INVENTED:resurrected_dropped
- DEADLINE WRONG on 'Book the restaurant': want 2026-12-10, got 2026-12-07

### f17 ❌ (plain, ref 2026-12-05)
> replace the bathroom lightbulb. sign up for the 5k. ask nina for her notes

- gold: Replace bathroom lightbulb | None 
- gold: Sign up for the 5k | None 
- gold: Ask Nina for her notes | None 
- pred: Replace bathroom lightbulb | 2026-12-05 | “replace the bathroom lightbulb.” 
- pred: Sign up for the 5k | 2026-12-05 | “sign up for the 5k.” 
- pred: Ask Nina for her notes | 2026-12-05 | “ask nina for her notes” 
- DEADLINE WRONG on 'Replace bathroom lightbulb': want None, got 2026-12-05
- DEADLINE WRONG on 'Sign up for the 5k': want None, got 2026-12-05
- DEADLINE WRONG on 'Ask Nina for her notes': want None, got 2026-12-05

### f18 ❌ (multi, relative_date, ref 2026-12-11)
> by monday finish the slides and email them to the manager. water the plants

- gold: Finish the slides | 2026-12-14 
- gold: Email slides to the manager | 2026-12-14 
- gold: Water the plants | None 
- pred: Finish slides | 2026-12-11 | “by monday finish the slides” 
- pred: Email manager | 2026-12-11 | “to the manager” 
- pred: Water plants | 2026-12-11 | “water the plants” 
- DEADLINE WRONG on 'Finish the slides': want 2026-12-14, got 2026-12-11
- DEADLINE WRONG on 'Email slides to the manager': want 2026-12-14, got 2026-12-11
- DEADLINE WRONG on 'Water the plants': want None, got 2026-12-11

### f19 ❌ (non_task, dropped, relative_date, ref 2026-12-03)
> my neighbours are so loud lol. i was gonna bake bread but never mind. pick up the prescription on friday

- gold: Pick up the prescription | 2026-12-04 
- pred: Pick up prescription | 2026-12-03 | “pick up the prescription on friday” 
- DEADLINE WRONG on 'Pick up the prescription': want 2026-12-04, got 2026-12-03

### f20 ❌ (revisit, relative_date, ref 2026-12-08)
> tomorrow call the vet about rex's shots. also write the thank you cards. oh the vet, ask about the flea meds too

- gold: Call the vet about Rex | 2026-12-09 SPLIT
- gold: Write thank you cards | None 
- pred: Call the vet about Rex's shots | 2026-12-09 | “tomorrow call the vet about rex's shots.” 
- pred: Write thank you cards | 2026-12-09 | “write the thank you cards.” 
- pred: Ask about flea meds | 2026-12-09 | “ask about the flea meds too” 
- DEADLINE WRONG on 'Write thank you cards': want None, got 2026-12-09
