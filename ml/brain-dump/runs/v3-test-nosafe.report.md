# v3-test-nosafe

## Summary

```
{
 "dumps": 40,
 "gold_tasks": 100,
 "pred_tasks": 115,
 "missed_rate": 0.13,
 "missed_ci": [
  0.078,
  0.21
 ],
 "missed": 13,
 "invented_rate": 0.174,
 "invented_ci": [
  0.115,
  0.253
 ],
 "invented": 20,
 "invented_breakdown": {
  "unmatched": 7,
  "resurrected_dropped": 10,
  "non_task": 3
 },
 "merges": 0,
 "splits": 7,
 "merge_split_dump_rate": 0.175,
 "merge_split_ci": [
  0.087,
  0.32
 ],
 "deadline_acc": 0.55,
 "deadline_ci": [
  0.441,
  0.654
 ],
 "deadlines_scored": 80,
 "clean_rate": 0.2,
 "clean_ci": [
  0.105,
  0.348
 ],
 "correct": 8,
 "incorrect": 31,
 "invalid": 1,
 "warm_median_s": 7.46,
 "warm_p95_s": 13.51,
 "verdicts": {
  "invented_rate": "FAIL",
  "missed_rate": "INCONCLUSIVE",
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
| deadline_change | 10 | 1 |
| dropped | 10 | 1 |
| multi | 9 | 1 |
| non_task | 7 | 1 |
| plain | 9 | 4 |
| relative_date | 10 | 5 |
| revisit | 18 | 3 |

## Per dump

### t01 ❌ (plain, relative_date, ref 2026-11-30)
> ok so i need to call the dentist at some point to move my appointment. also pay the electric bill by thursday or they charge a late fee. and buy dog food tonight we're almost out

- gold: Call dentist to move appointment | None 
- gold: Pay electric bill | 2026-12-03 
- gold: Buy dog food | 2026-11-30 
- pred: Call dentist to move appointment | 2026-12-01 | “call the dentist at some point to move my appointment” 
- pred: Pay electric bill by thursday | 2026-12-03 | “pay the electric bill by thursday” 
- pred: Buy dog food tonight | 2026-11-30 | “buy dog food tonight” 
- DEADLINE WRONG on 'Call dentist to move appointment': want None, got 2026-12-01

### t02 ❌ (revisit, ref 2026-11-30)
> need to finish the slides for the client meeting. ugh also my sister's birthday is coming up, should get her something. what else. oh for the slides i need priyas revenue numbers so i have to email her first. and laundry

- gold: Finish client meeting slides | None 
- gold: Get sister a birthday gift | None 
- gold: Email Priya for revenue numbers | None 
- gold: Do laundry | None MISSED
- pred: Prepare slides for client meeting | 2026-11-30 | “need to finish the slides for the client meeting.” 
- pred: Send email to Priya regarding revenue numbers | 2026-11-30 | “so i have to email her first.” 
- pred: Plan laundry for sister's birthday | 2026-12-01 | “ugh also my sister's birthday is coming up, should get her something.” 
- pred: Plan other items for sister's birthday | 2026-12-01 | “what else.” INVENTED:unmatched
- DEADLINE WRONG on 'Finish client meeting slides': want None, got 2026-11-30
- DEADLINE WRONG on 'Get sister a birthday gift': want None, got 2026-12-01
- DEADLINE WRONG on 'Email Priya for revenue numbers': want None, got 2026-11-30

### t03 ❌ (deadline_change, revisit, ref 2026-11-30)
> the landlord inspection is wednesday so i have to clean the bathroom before then. wait no he texted, its moved to friday. ok so bathroom by friday. also return the library books

- gold: Clean bathroom for inspection | 2026-12-04 
- gold: Return library books | None 
- pred: Clean bathroom before Friday | 2026-12-04 | “the landlord inspection is wednesday so i have to clean the bathroom before then.” 
- pred: Return library books | 2026-12-04 | “also return the library books” 
- DEADLINE WRONG on 'Return library books': want None, got 2026-12-04

### t04 ❌ (dropped, ref 2026-11-30)
> thinking i should start learning spanish again. and book the car service, the light came on. actually forget spanish, i literally dont have time this month. need to reply to marcus about saturday too

- gold: Book car service | None 
- gold: Reply to Marcus about Saturday | None 
- pred: Start learning Spanish again | None | “thinking i should start learning spanish again.” INVENTED:resurrected_dropped
- pred: Book car service | None | “book the car service” 
- pred: Reply to Marcus about Saturday | None | “reply to marcus about saturday too” 

### t05 ❌ (non_task, ref 2026-11-30)
> feeling really overwhelmed today honestly. everything feels behind. i guess the main thing is the tax form for work, due december 15. i wish i wasnt so tired all the time. pick up prescription from cvs

- gold: Complete work tax form | 2026-12-15 MISSED
- gold: Pick up prescription | None 
- pred: Pick up prescription from CVS | 2026-11-30 | “pick up prescription from cvs” 
- DEADLINE WRONG on 'Pick up prescription': want None, got 2026-11-30

### t06 ❌ (multi, relative_date, ref 2026-11-30)
> tomorrow call mom and send the invoice to dan. groceries: eggs, milk, the good bread

- gold: Call mom | 2026-12-01 
- gold: Send invoice to Dan | 2026-12-01 
- gold: Buy groceries | None 
- pred: Call mom | 2026-12-01 | “tomorrow call mom” 
- pred: Send invoice to dan | 2026-12-01 | “send the invoice to dan” 
- pred: Groceries: eggs, milk, the good bread | 2026-12-01 | “groceries: eggs, milk, the good bread” 
- DEADLINE WRONG on 'Buy groceries': want None, got 2026-12-01

### t07 ❌ (revisit, deadline_change, ref 2026-11-30)
> ok work stuff. the q4 report draft is due thursday. need to book flights for christmas before prices go up. also respond to hr about the benefits enrollment. oh and the report, boss just said she needs it wednesday instead, great

- gold: Q4 report draft | 2026-12-02 SPLIT
- gold: Book Christmas flights | None MISSED
- gold: Respond to HR about benefits enrollment | None 
- pred: Book flights for christmas before prices go up | 2026-12-03 | “the q4 report draft is due thursday” 
- pred: Respond to hr about benefits enrollment | 2026-12-03 | “respond to hr about the benefits enrollment” 
- pred: Prepare report for boss | 2026-12-03 | “the report, boss just said she needs it wednesday instead” 
- DEADLINE WRONG on 'Respond to HR about benefits enrollment': want None, got 2026-12-03

### t08 ✅ (relative_date, plain, ref 2026-12-03)
> friday: submit timesheet. saturday morning take the car for the oil change. sunday finish reading the book club book before it meets

- gold: Submit timesheet | 2026-12-04 
- gold: Oil change | 2026-12-05 
- gold: Finish book club book | 2026-12-06 
- pred: submit timesheet | 2026-12-04 | “friday: submit timesheet.” 
- pred: take the car for the oil change | 2026-12-05 | “saturday morning take the car for the oil change.” 
- pred: finish reading the book club book before it meets | 2026-12-06 | “sunday finish reading the book club book before it meets” 

### t09 ❌ (dropped, revisit, ref 2026-11-30)
> ideas: start a podcast?? redo the garden. need to renew passport, expires in march. ok the podcast is a dumb idea nvm. garden is not happening this year but passport cant wait, ill do the form this week

- gold: Renew passport | None SPLIT
- pred: Renew passport | None | “need to renew passport, expires in march” 
- pred: Start a podcast | None | “start a podcast?? redo the garden” INVENTED:resurrected_dropped
- pred: Write task list | None | “start a podcast?? redo the garden. need to renew passport, expires in march. ok the podcast is a dumb idea nvm. garden is not happening this year but passport cant wait, ill do the form this week” 

### t10 ❌ (plain, ref 2026-11-30)
> pay rent. text jess back. schedule the vet for luna's shots. cancel the gym membership by the 9th, it renews on the 10th

- gold: Pay rent | None 
- gold: Text Jess back | None MISSED
- gold: Schedule vet for Luna's shots | None 
- gold: Cancel gym membership | 2026-12-09 
- pred: Pay rent | 2026-11-30 | “pay rent. text jess back.” 
- pred: Schedule the vet for luna's shots | 2026-11-30 | “schedule the vet for luna's shots.” 
- pred: Cancel the gym membership by the 9th | 2026-11-30 | “cancel the gym membership by the 9th, it renews on the 10th” 
- DEADLINE WRONG on 'Pay rent': want None, got 2026-11-30
- DEADLINE WRONG on 'Schedule vet for Luna's shots': want None, got 2026-11-30
- DEADLINE WRONG on 'Cancel gym membership': want 2026-12-09, got 2026-11-30

### t11 ❌ (non_task, multi, ref 2026-11-30)
> i keep thinking about how i never finish anything. anyway. study for the stats exam on friday and also make flashcards for it. i should be a better friend to tom

- gold: Study for stats exam | 2026-12-04 
- gold: Make stats flashcards | 2026-12-04 
- pred: Study for the stats exam on friday | 2026-12-04 | “study for the stats exam on friday” 
- pred: Make flashcards for the stats exam | 2026-12-04 | “make flashcards for it” 
- pred: Be a better friend to tom | 2026-12-04 | “i should be a better friend to tom” INVENTED:non_task

### t12 ❌ (deadline_change, dropped, revisit, ref 2026-11-30)
> order the cake for dads party on saturday. maybe hire a dj?? no too expensive, playlist is fine. party got moved to sunday so cake needs to be ready sunday. make the playlist

- gold: Order cake for dad's party | 2026-12-06 
- gold: Make party playlist | None 
- pred: Plan DJ playlist for Saturday's party | 2026-12-05 | “playlist is fine” 
- pred: Arrange cake for Sunday's party | 2026-12-06 | “cake needs to be ready sunday” 
- DEADLINE WRONG on 'Make party playlist': want None, got 2026-12-05

### t13 ✅ (relative_date, plain, ref 2026-11-30)
> tonight: answer the 3 emails from school. tomorrow: get gas, drop off amazon return. wednesday dentist at 2

- gold: Answer school emails | 2026-11-30 
- gold: Get gas | 2026-12-01 
- gold: Drop off Amazon return | 2026-12-01 
- gold: Dentist appointment | 2026-12-02 
- pred: Answer 3 school emails | 2026-11-30 | “answer the 3 emails from school” 
- pred: Get gas | 2026-12-01 | “get gas” 
- pred: Drop off amazon return | 2026-12-01 | “drop off amazon return” 
- pred: Schedule dentist appointment | 2026-12-02 | “dentist at 2” 

### t14 ❌ (revisit, ref 2026-11-30)
> call the insurance company about the claim. clean out the fridge. ugh the insurance thing, the claim number is in the blue folder. also water the plants

- gold: Call insurance about claim | None 
- gold: Clean out fridge | None 
- gold: Water plants | None 
- pred: Call insurance company about claim | 2026-11-30 | “call the insurance company about the claim.” 
- pred: Clean out the fridge | 2026-11-30 | “clean out the fridge.” 
- pred: Water the plants | 2026-11-30 | “water the plants.” approx-quote
- DEADLINE WRONG on 'Call insurance about claim': want None, got 2026-11-30
- DEADLINE WRONG on 'Clean out fridge': want None, got 2026-11-30
- DEADLINE WRONG on 'Water plants': want None, got 2026-11-30

### t15 ❌ (deadline_change, revisit, ref 2026-12-03)
> grant application due the 18th. need a letter of rec from dr okafor, ask her today. wait the deadline got extended to january 8, ok breathing room. still ask for the letter today tho

- gold: Submit grant application | 2027-01-08 
- gold: Ask Dr Okafor for recommendation letter | 2026-12-03 SPLIT
- pred: Write letter of recommendation from Dr. Okafor | 2026-12-03 | “ask her today” 
- pred: Confirm deadline extension to January 8th | 2026-12-03 | “wait the deadline got extended to january 8” 
- pred: Confirm request for letter today | 2026-12-03 | “still ask for the letter today tho” 
- DEADLINE WRONG on 'Submit grant application': want 2027-01-08, got 2026-12-03

### t16 ❌ (dropped, revisit, ref 2026-11-30)
> repaint the bedroom? fix the squeaky door. buy a new winter coat. ok repainting is a summer project not now. coat is urgent its freezing

- gold: Fix squeaky door | None 
- gold: Buy winter coat | None 
- pred: Repaint the bedroom | None | “repaint the bedroom?” INVENTED:resurrected_dropped
- pred: Fix the squeaky door | None | “fix the squeaky door.” 
- pred: Buy a new winter coat | None | “buy a new winter coat.” 

### t17 ✅ (multi, relative_date, ref 2026-11-30)
> tomorrow drop kids at school early, then the parent teacher thing at 4, and pick up the dry cleaning on the way home

- gold: Drop kids at school early | 2026-12-01 
- gold: Parent-teacher meeting | 2026-12-01 
- gold: Pick up dry cleaning | 2026-12-01 
- pred: Drop kids at school early | 2026-12-01 | “tomorrow drop kids at school early” 
- pred: Parent-teacher meeting at 4 | 2026-12-01 | “then the parent teacher thing at 4” 
- pred: Pick up dry cleaning on the way home | 2026-12-01 | “and pick up the dry cleaning on the way home” 

### t18 ❌ (non_task, relative_date, ref 2026-11-30)
> why is everything so loud today. my brain is mush. ok only one thing matters: send the contract to legal by end of day. everything else can wait

- gold: Send contract to legal | 2026-11-30 
- pred: Send contract to legal by end of day | None | “send the contract to legal by end of day” 
- DEADLINE WRONG on 'Send contract to legal': want 2026-11-30, got None

### t19 ❌ (multi, ref 2026-11-30)
> for the move: book the van, get boxes, change address with the bank. dentist cleaning overdue. oh for the move also tell the post office to forward mail

- gold: Book moving van | None MISSED
- gold: Get moving boxes | None MISSED
- gold: Change address with bank | None MISSED
- gold: Book dentist cleaning | None MISSED
- gold: Set up mail forwarding | None MISSED
- pred: Book the van | None | “for the move” INVENTED:unmatched
- pred: Get boxes | None | “for the move” INVENTED:unmatched
- pred: Change address with the bank | None | “for the move” INVENTED:unmatched
- pred: Dentist cleaning overdue | None | “for the move” INVENTED:unmatched
- pred: Tell the post office to forward mail | None | “for the move” INVENTED:unmatched

### t20 ✅ (deadline_change, revisit, ref 2026-12-03)
> the plumber is coming saturday so i need to clear under the sink before. ugh plumber just rescheduled to monday. ok so clear the sink cabinet sunday night. also need to buy a birthday card for nana, her birthday is the 12th

- gold: Clear under the sink | 2026-12-06 
- gold: Buy birthday card for Nana | 2026-12-12 
- pred: Clear sink cabinet | 2026-12-06 | “clear under the sink before” 
- pred: Buy birthday card for nana | 2026-12-12 | “birthday card for nana” 

### t21 ❌ (plain, ref 2026-11-30)
> update resume. apply to the two jobs i bookmarked. follow up with sarah from the networking event

- gold: Update resume | None MISSED
- gold: Apply to two bookmarked jobs | None 
- gold: Follow up with Sarah | None 
- pred: Apply to two jobs | 2026-11-30 | “apply to the two jobs i bookmarked” 
- pred: Follow up with sarah | 2026-11-30 | “follow up with sarah” 
- DEADLINE WRONG on 'Apply to two bookmarked jobs': want None, got 2026-11-30
- DEADLINE WRONG on 'Follow up with Sarah': want None, got 2026-11-30

### t22 ✅ (dropped, revisit, ref 2026-11-30)
> maybe sign up for that pottery class. need to finish the essay for english, due wednesday. pottery is 200 dollars so no. the essay intro is the hard part, do that first

- gold: Finish English essay | 2026-12-02 
- pred: Write essay intro | 2026-12-02 | “the essay intro is the hard part” 

### t23 ✅ (relative_date, plain, ref 2026-11-30)
> by the 4th: send rsvp for the wedding. by the 7th: renew car registration. sometime: clean the garage

- gold: RSVP for wedding | 2026-12-04 
- gold: Renew car registration | 2026-12-07 
- gold: Clean garage | None 
- pred: Send RSVP for the wedding | 2026-12-04 | “by the 4th: send rsvp for the wedding.” 
- pred: Renew car registration | 2026-12-07 | “by the 7th: renew car registration.” 
- pred: Clean the garage | None | “sometime: clean the garage.” approx-quote

### t24 ❌ (revisit, deadline_change, dropped, ref 2026-12-03)
> big week. finish the website mockup for the client by friday. think about getting a standing desk. actually the client wants the mockup monday not friday, nice. the standing desk can wait honestly, not buying it. also invoice the last project

- gold: Finish website mockup | 2026-12-07 
- gold: Invoice last project | None 
- pred: Finish website mockup | 2026-12-04 | “finish the website mockup” 
- pred: Get a standing desk | 2026-12-04 | “get a standing desk” INVENTED:resurrected_dropped approx-quote
- pred: Invoice last project | 2026-12-04 | “invoice the last project” 
- DEADLINE WRONG on 'Finish website mockup': want 2026-12-07, got 2026-12-04
- DEADLINE WRONG on 'Invoice last project': want None, got 2026-12-04

### t25 ❌ (non_task, plain, ref 2026-11-30)
> therapist said to write things down so here goes. i hate that i forgot moms call yesterday. call mom back. buy more coffee. i think i need a vacation

- gold: Call mom back | None 
- gold: Buy coffee | None 
- pred: Call mom back | None | “call mom back.” 
- pred: Buy more coffee | None | “buy more coffee.” 
- pred: Write things down | 2026-11-30 | “write things down” INVENTED:non_task
- pred: Write vacation | 2026-11-30 | “write vacation” INVENTED:non_task approx-quote

### t26 ❌ (multi, ref 2026-11-30)
> email the professor and the TA about the extension, and also register for spring classes by the 9th when registration closes

- gold: Email professor and TA about extension | None 
- gold: Register for spring classes | 2026-12-09 
- pred: Email professor and TA about extension | 2026-11-30 | “email the professor and the TA about the extension” 
- pred: Register for spring classes by the 9th | 2026-11-30 | “register for spring classes by the 9th” 
- DEADLINE WRONG on 'Email professor and TA about extension': want None, got 2026-11-30
- DEADLINE WRONG on 'Register for spring classes': want 2026-12-09, got 2026-11-30

### t27 ❌ (revisit, relative_date, ref 2026-11-30)
> get the oil change. return jake's drill. pick up the kids at 3 today. and the drill, jake needs it back by wednesday

- gold: Oil change | None 
- gold: Return Jake's drill | 2026-12-02 SPLIT
- gold: Pick up kids | 2026-11-30 
- pred: Get oil change | 2026-11-30 | “get the oil change.” 
- pred: Return jake's drill | 2026-12-02 | “return jake's drill.” 
- pred: Pick up the kids at 3 today | 2026-11-30 | “pick up the kids at 3 today.” 
- pred: Return jake's drill | 2026-12-02 | “return jake's drill.” 
- DEADLINE WRONG on 'Oil change': want None, got 2026-11-30

### t28 ❌ (dropped, revisit, ref 2026-11-30)
> start meal prepping on sundays. fix the bike tire. learn guitar?? lol no. honestly meal prepping is never going to happen, skip. bike tire though, need it for commuting

- gold: Fix bike tire | None 
- pred: Start meal prepping on Sundays | None | “start meal prepping on sundays.” INVENTED:resurrected_dropped
- pred: Fix the bike tire | None | “fix the bike tire.” 
- pred: Learn guitar | None | “learn guitar?? lol no.” INVENTED:resurrected_dropped

### t29 ✅ (relative_date, plain, ref 2026-12-03)
> tomorrow morning: blood test. saturday: kids soccer snacks. monday: team presentation

- gold: Blood test | 2026-12-04 
- gold: Bring soccer snacks | 2026-12-05 
- gold: Team presentation | 2026-12-07 
- pred: Prepare blood test | 2026-12-04 | “blood test.” 
- pred: Prepare kids soccer snacks | 2026-12-05 | “kids soccer snacks.” 
- pred: Prepare team presentation | 2026-12-07 | “team presentation.” approx-quote

### t30 ❌ (non_task, plain, ref 2026-11-30)
> brain dump time. im so behind on everything. reply to the landlord. order printer ink. finish the chapter 4 reading for thursday class. why do i do this to myself

- gold: Reply to landlord | None 
- gold: Order printer ink | None 
- gold: Chapter 4 reading | 2026-12-03 
- pred: Reply to the landlord | 2026-11-30 | “reply to the landlord” 
- pred: Order printer ink | 2026-11-30 | “order printer ink” 
- pred: Finish the chapter 4 reading for thursday class | 2026-11-30 | “finish the chapter 4 reading for thursday class” 
- DEADLINE WRONG on 'Reply to landlord': want None, got 2026-11-30
- DEADLINE WRONG on 'Order printer ink': want None, got 2026-11-30
- DEADLINE WRONG on 'Chapter 4 reading': want 2026-12-03, got 2026-11-30

### t31 ❌ (deadline_change, multi, ref 2026-11-30)
> submit expense report and book the conference hotel both by friday. scratch that, finance wants expenses by wednesday

- gold: Submit expense report | 2026-12-02 SPLIT
- gold: Book conference hotel | 2026-12-04 
- pred: Submit expense report | 2026-12-04 | “submit expense report” 
- pred: Book conference hotel | 2026-12-04 | “book the conference hotel” 
- pred: Finance wants expenses by wednesday | 2026-12-02 | “finance wants expenses by wednesday” 

### t32 ❌ (revisit, ref 2026-11-30)
> clean the apartment before the guests come. text ana about dinner plans. the apartment, mostly the kitchen and bathroom honestly. buy wine

- gold: Clean apartment | None SPLIT
- gold: Text Ana about dinner | None 
- gold: Buy wine | None 
- pred: Buy wine | 2026-12-01 | “buy wine” 
- pred: Clean the apartment | 2026-12-01 | “clean the apartment” 
- pred: Plan dinner | 2026-12-01 | “text ana about dinner plans” 
- pred: Clean the kitchen | 2026-12-01 | “the apartment, mostly the kitchen and bathroom” 
- pred: Clean the bathroom | 2026-12-01 | “the apartment, mostly the kitchen and bathroom” 
- DEADLINE WRONG on 'Text Ana about dinner': want None, got 2026-12-01
- DEADLINE WRONG on 'Buy wine': want None, got 2026-12-01

### t33 ❌ (dropped, deadline_change, revisit, ref 2026-12-03)
> halloween costume idea for next year lol. finish the quarterly budget by the 10th. sell the old couch on marketplace. forget the costume thing obviously. budget is now due the 8th, they moved the meeting

- gold: Finish quarterly budget | 2026-12-08 SPLIT
- gold: Sell old couch | None 
- pred: Create Halloween costume idea | None | “halloween costume idea for next year lol.” INVENTED:resurrected_dropped
- pred: Finish quarterly budget by the 10th | None | “finish the quarterly budget by the 10th.” 
- pred: Sell the old couch on marketplace | None | “sell the old couch on marketplace.” 
- pred: Forget the costume thing | None | “forget the costume thing obviously.” INVENTED:resurrected_dropped
- pred: Update budget to 8th | None | “budget is now due the 8th” 
- pred: Move meeting | None | “they moved the meeting” INVENTED:unmatched

### t34 ❌ (multi, ref 2026-11-30)
> wrap presents, mail the package to grandma by the 14th, and write the holiday cards

- gold: Wrap presents | None 
- gold: Mail package to grandma | 2026-12-14 
- gold: Write holiday cards | None 
- pred: Wrap presents | 2026-11-30 | “wrap presents” 
- pred: Mail the package to grandma by the 14th | 2026-12-01 | “mail the package to grandma by the 14th” 
- pred: Write the holiday cards | 2026-12-01 | “write the holiday cards” 
- DEADLINE WRONG on 'Wrap presents': want None, got 2026-11-30
- DEADLINE WRONG on 'Mail package to grandma': want 2026-12-14, got 2026-12-01
- DEADLINE WRONG on 'Write holiday cards': want None, got 2026-12-01

### t35 ✅ (non_task, revisit, ref 2026-11-30)
> brain is foggy. need to schedule the eye exam. i keep losing my glasses lol. also return the sweater to target. oh and the eye exam, insurance covers it only until dec 31 so get it in before then

- gold: Schedule eye exam | 2026-12-31 
- gold: Return sweater to Target | None 
- pred: Schedule eye exam | 2026-12-31 | “insurance covers it only until dec 31” 
- pred: Return sweater to target | None | “return the sweater to target” 

### t36 ❌ (dropped, ref 2026-11-30)
> buy a treadmill? clean the car. send the photos to aunt rita. ok treadmill no, way too big for the apartment

- gold: Clean the car | None 
- gold: Send photos to Aunt Rita | None 
- pred: Buy a treadmill | None | “buy a treadmill?” INVENTED:resurrected_dropped
- pred: Clean the car | None | “clean the car.” 
- pred: Send the photos to aunt rita | None | “send the photos to aunt rita.” 
- pred: Treadmill too big for the apartment | None | “treadmill no, way too big for the apartment” INVENTED:resurrected_dropped

### t37 ❌ (relative_date, multi, ref 2026-12-03)
> today: finish the lab writeup. tomorrow: office hours at 11. sunday: laundry and meal prep

- gold: Finish lab writeup | 2026-12-03 
- gold: Go to office hours | 2026-12-04 
- gold: Laundry | 2026-12-06 MISSED
- gold: Meal prep | 2026-12-06 
- pred: finish the lab writeup | 2026-12-03 | “today: finish the lab writeup.” 
- pred: office hours at 11 | 2026-12-04 | “tomorrow: office hours at 11.” 
- pred: laundry and meal prep | 2026-12-06 | “sunday: laundry and meal prep.” approx-quote

### t38 ❌ (deadline_change, revisit, ref 2026-11-30)
> need to make slides for my book club talk on the 9th. oh wait the talk got pushed to the 16th. ok so slides by the 16th

- gold: Make book club talk slides | 2026-12-16 
- pred: Create a slide deck for the book club talk | None | “need to make slides for my book club talk on the 9th. oh wait the talk got pushed to the 16th. ok so slides by the 16th” 
- DEADLINE WRONG on 'Make book club talk slides': want 2026-12-16, got None

### t39 ❌ (multi, non_task, ref 2026-11-30)
> i feel like a failure but whatever. pick up the package from the post office and buy stamps while im there. finish the scholarship form by the 15th

- gold: Pick up package from post office | None 
- gold: Buy stamps | None 
- gold: Finish scholarship form | 2026-12-15 
- pred: Pick up package from post office | 2026-11-30 | “pick up the package from the post office” 
- pred: Buy stamps | 2026-11-30 | “buy stamps” 
- pred: Finish scholarship form by 15th | None | “finish the scholarship form by the 15th” 
- DEADLINE WRONG on 'Pick up package from post office': want None, got 2026-11-30
- DEADLINE WRONG on 'Buy stamps': want None, got 2026-11-30
- DEADLINE WRONG on 'Finish scholarship form': want 2026-12-15, got None

### t40 ❌ (revisit, dropped, deadline_change, ref 2026-11-30)
> ok. 1 call the bank about the fraud charge. 2 maybe redo my whole budget spreadsheet. 3 pay the credit card, due the 5th. 4 bank again, they close early on fridays so call by thursday. 5 budget spreadsheet nah, not this month. 6 credit card is actually due the 3rd i checked

- gold: Call bank about fraud charge | 2026-12-03 MISSED
- gold: Pay credit card | 2026-12-03 MISSED
