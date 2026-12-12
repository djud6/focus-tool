# baseline-test

## Summary

```
{
 "dumps": 40,
 "gold_tasks": 100,
 "pred_tasks": 84,
 "missed_rate": 0.2,
 "missed_ci": [
  0.133,
  0.289
 ],
 "missed": 20,
 "invented_rate": 0.048,
 "invented_ci": [
  0.019,
  0.116
 ],
 "invented": 4,
 "invented_breakdown": {
  "resurrected_dropped": 3,
  "non_task": 1
 },
 "merges": 0,
 "splits": 0,
 "merge_split_dump_rate": 0.0,
 "merge_split_ci": [
  0,
  0.088
 ],
 "deadline_acc": 0.938,
 "deadline_ci": [
  0.862,
  0.973
 ],
 "deadlines_scored": 80,
 "clean_rate": 0.475,
 "clean_ci": [
  0.329,
  0.625
 ],
 "correct": 19,
 "incorrect": 21,
 "invalid": 0,
 "warm_median_s": 0.0,
 "warm_p95_s": 0.0,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "FAIL",
  "merge_split_dump_rate": "PASS",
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
| deadline_change | 10 | 5 |
| dropped | 10 | 4 |
| multi | 9 | 3 |
| non_task | 7 | 4 |
| plain | 9 | 4 |
| relative_date | 10 | 5 |
| revisit | 18 | 11 |

## Per dump

### t01 ✅ (plain, relative_date, ref 2026-11-30)
> ok so i need to call the dentist at some point to move my appointment. also pay the electric bill by thursday or they charge a late fee. and buy dog food tonight we're almost out

- gold: Call dentist to move appointment | None 
- gold: Pay electric bill | 2026-12-03 
- gold: Buy dog food | 2026-11-30 
- pred: Call the dentist at some point to move my appointment | None | “ok so i need to call the dentist at some point to move my appointment” 
- pred: Pay the electric bill by thursday or they charge a late fee | 2026-12-03 | “also pay the electric bill by thursday or they charge a late fee” 
- pred: Buy dog food tonight we're almost out | 2026-11-30 | “and buy dog food tonight we're almost out” 

### t02 ❌ (revisit, ref 2026-11-30)
> need to finish the slides for the client meeting. ugh also my sister's birthday is coming up, should get her something. what else. oh for the slides i need priyas revenue numbers so i have to email her first. and laundry

- gold: Finish client meeting slides | None 
- gold: Get sister a birthday gift | None MISSED
- gold: Email Priya for revenue numbers | None MISSED
- gold: Do laundry | None 
- pred: Finish the slides for the client meeting | None | “need to finish the slides for the client meeting” 
- pred: Laundry | None | “and laundry” 

### t03 ✅ (deadline_change, revisit, ref 2026-11-30)
> the landlord inspection is wednesday so i have to clean the bathroom before then. wait no he texted, its moved to friday. ok so bathroom by friday. also return the library books

- gold: Clean bathroom for inspection | 2026-12-04 
- gold: Return library books | None 
- pred: The landlord inspection is wednesday so i have to clean the bathroom before then | 2026-12-04 | “the landlord inspection is wednesday so i have to clean the bathroom before then” 
- pred: Return the library books | None | “also return the library books” 

### t04 ❌ (dropped, ref 2026-11-30)
> thinking i should start learning spanish again. and book the car service, the light came on. actually forget spanish, i literally dont have time this month. need to reply to marcus about saturday too

- gold: Book car service | None 
- gold: Reply to Marcus about Saturday | None 
- pred: Thinking i should start learning spanish again | None | “thinking i should start learning spanish again” INVENTED:resurrected_dropped
- pred: Book the car service, the light came on | None | “and book the car service, the light came on” 
- pred: Reply to marcus about saturday too | 2026-12-05 | “need to reply to marcus about saturday too” 
- DEADLINE WRONG on 'Reply to Marcus about Saturday': want None, got 2026-12-05

### t05 ✅ (non_task, ref 2026-11-30)
> feeling really overwhelmed today honestly. everything feels behind. i guess the main thing is the tax form for work, due december 15. i wish i wasnt so tired all the time. pick up prescription from cvs

- gold: Complete work tax form | 2026-12-15 
- gold: Pick up prescription | None 
- pred: Guess the main thing is the tax form for work, due december 15 | 2026-12-15 | “i guess the main thing is the tax form for work, due december 15” 
- pred: Pick up prescription from cvs | None | “pick up prescription from cvs” 

### t06 ✅ (multi, relative_date, ref 2026-11-30)
> tomorrow call mom and send the invoice to dan. groceries: eggs, milk, the good bread

- gold: Call mom | 2026-12-01 
- gold: Send invoice to Dan | 2026-12-01 
- gold: Buy groceries | None 
- pred: Tomorrow call mom | 2026-12-01 | “tomorrow call mom” 
- pred: Send the invoice to dan | 2026-12-01 | “and send the invoice to dan” 
- pred: Groceries: eggs, milk, the good bread | None | “groceries: eggs, milk, the good bread” 

### t07 ❌ (revisit, deadline_change, ref 2026-11-30)
> ok work stuff. the q4 report draft is due thursday. need to book flights for christmas before prices go up. also respond to hr about the benefits enrollment. oh and the report, boss just said she needs it wednesday instead, great

- gold: Q4 report draft | 2026-12-02 
- gold: Book Christmas flights | None 
- gold: Respond to HR about benefits enrollment | None MISSED
- pred: The q4 report draft is due thursday | 2026-12-02 | “the q4 report draft is due thursday” 
- pred: Book flights for christmas before prices go up | None | “need to book flights for christmas before prices go up” 

### t08 ✅ (relative_date, plain, ref 2026-12-03)
> friday: submit timesheet. saturday morning take the car for the oil change. sunday finish reading the book club book before it meets

- gold: Submit timesheet | 2026-12-04 
- gold: Oil change | 2026-12-05 
- gold: Finish book club book | 2026-12-06 
- pred: Friday: submit timesheet | 2026-12-04 | “friday: submit timesheet” 
- pred: Saturday morning take the car for the oil change | 2026-12-05 | “saturday morning take the car for the oil change” 
- pred: Sunday finish reading the book club book before it meets | 2026-12-06 | “sunday finish reading the book club book before it meets” 

### t09 ❌ (dropped, revisit, ref 2026-11-30)
> ideas: start a podcast?? redo the garden. need to renew passport, expires in march. ok the podcast is a dumb idea nvm. garden is not happening this year but passport cant wait, ill do the form this week

- gold: Renew passport | None MISSED

### t10 ❌ (plain, ref 2026-11-30)
> pay rent. text jess back. schedule the vet for luna's shots. cancel the gym membership by the 9th, it renews on the 10th

- gold: Pay rent | None 
- gold: Text Jess back | None 
- gold: Schedule vet for Luna's shots | None 
- gold: Cancel gym membership | 2026-12-09 
- pred: Pay rent | None | “pay rent” 
- pred: Text jess back | None | “text jess back” 
- pred: Schedule the vet for luna's shots | None | “schedule the vet for luna's shots” 
- pred: Cancel the gym membership by the 9th, it renews on the 10th | 2026-12-10 | “cancel the gym membership by the 9th, it renews on the 10th” 
- DEADLINE WRONG on 'Cancel gym membership': want 2026-12-09, got 2026-12-10

### t11 ❌ (non_task, multi, ref 2026-11-30)
> i keep thinking about how i never finish anything. anyway. study for the stats exam on friday and also make flashcards for it. i should be a better friend to tom

- gold: Study for stats exam | 2026-12-04 
- gold: Make stats flashcards | 2026-12-04 MISSED
- pred: Study for the stats exam on friday and also make flashcards for it | 2026-12-04 | “study for the stats exam on friday and also make flashcards for it” 

### t12 ✅ (deadline_change, dropped, revisit, ref 2026-11-30)
> order the cake for dads party on saturday. maybe hire a dj?? no too expensive, playlist is fine. party got moved to sunday so cake needs to be ready sunday. make the playlist

- gold: Order cake for dad's party | 2026-12-06 
- gold: Make party playlist | None 
- pred: Order the cake for dads party on saturday | 2026-12-06 | “order the cake for dads party on saturday” 
- pred: Make the playlist | None | “make the playlist” 

### t13 ❌ (relative_date, plain, ref 2026-11-30)
> tonight: answer the 3 emails from school. tomorrow: get gas, drop off amazon return. wednesday dentist at 2

- gold: Answer school emails | 2026-11-30 
- gold: Get gas | 2026-12-01 
- gold: Drop off Amazon return | 2026-12-01 
- gold: Dentist appointment | 2026-12-02 MISSED
- pred: Tonight: answer the 3 emails from school | 2026-11-30 | “tonight: answer the 3 emails from school” 
- pred: Tomorrow: get gas | 2026-12-01 | “tomorrow: get gas” 
- pred: Drop off amazon return | 2026-12-01 | “drop off amazon return” 

### t14 ✅ (revisit, ref 2026-11-30)
> call the insurance company about the claim. clean out the fridge. ugh the insurance thing, the claim number is in the blue folder. also water the plants

- gold: Call insurance about claim | None 
- gold: Clean out fridge | None 
- gold: Water plants | None 
- pred: Call the insurance company about the claim | None | “call the insurance company about the claim” 
- pred: Clean out the fridge | None | “clean out the fridge” 
- pred: Water the plants | None | “also water the plants” 

### t15 ❌ (deadline_change, revisit, ref 2026-12-03)
> grant application due the 18th. need a letter of rec from dr okafor, ask her today. wait the deadline got extended to january 8, ok breathing room. still ask for the letter today tho

- gold: Submit grant application | 2027-01-08 
- gold: Ask Dr Okafor for recommendation letter | 2026-12-03 
- pred: Grant application due the 18th | 2026-12-18 | “grant application due the 18th” 
- pred: Ask her today | 2026-12-03 | “ask her today” 
- DEADLINE WRONG on 'Submit grant application': want 2027-01-08, got 2026-12-18

### t16 ✅ (dropped, revisit, ref 2026-11-30)
> repaint the bedroom? fix the squeaky door. buy a new winter coat. ok repainting is a summer project not now. coat is urgent its freezing

- gold: Fix squeaky door | None 
- gold: Buy winter coat | None 
- pred: Fix the squeaky door | None | “fix the squeaky door” 
- pred: Buy a new winter coat | None | “buy a new winter coat” 

### t17 ❌ (multi, relative_date, ref 2026-11-30)
> tomorrow drop kids at school early, then the parent teacher thing at 4, and pick up the dry cleaning on the way home

- gold: Drop kids at school early | 2026-12-01 MISSED
- gold: Parent-teacher meeting | 2026-12-01 MISSED
- gold: Pick up dry cleaning | 2026-12-01 
- pred: Tomorrow drop kids at school early, then the parent teacher thing at 4, and pick up the dry cleaning on the way home | 2026-12-01 | “tomorrow drop kids at school early, then the parent teacher thing at 4, and pick up the dry cleaning on the way home” 

### t18 ❌ (non_task, relative_date, ref 2026-11-30)
> why is everything so loud today. my brain is mush. ok only one thing matters: send the contract to legal by end of day. everything else can wait

- gold: Send contract to legal | 2026-11-30 MISSED

### t19 ❌ (multi, ref 2026-11-30)
> for the move: book the van, get boxes, change address with the bank. dentist cleaning overdue. oh for the move also tell the post office to forward mail

- gold: Book moving van | None 
- gold: Get moving boxes | None 
- gold: Change address with bank | None 
- gold: Book dentist cleaning | None MISSED
- gold: Set up mail forwarding | None 
- pred: For the move: book the van | None | “for the move: book the van” 
- pred: Get boxes | None | “get boxes” 
- pred: Change address with the bank | None | “change address with the bank” 
- pred: For the move also tell the post office to forward mail | None | “oh for the move also tell the post office to forward mail” 

### t20 ✅ (deadline_change, revisit, ref 2026-12-03)
> the plumber is coming saturday so i need to clear under the sink before. ugh plumber just rescheduled to monday. ok so clear the sink cabinet sunday night. also need to buy a birthday card for nana, her birthday is the 12th

- gold: Clear under the sink | 2026-12-06 
- gold: Buy birthday card for Nana | 2026-12-12 
- pred: Clear the sink cabinet sunday night | 2026-12-06 | “ok so clear the sink cabinet sunday night” 
- pred: Buy a birthday card for nana, her birthday is the 12th | 2026-12-12 | “also need to buy a birthday card for nana, her birthday is the 12th” 

### t21 ❌ (plain, ref 2026-11-30)
> update resume. apply to the two jobs i bookmarked. follow up with sarah from the networking event

- gold: Update resume | None 
- gold: Apply to two bookmarked jobs | None 
- gold: Follow up with Sarah | None MISSED
- pred: Update resume | None | “update resume” 
- pred: Apply to the two jobs i bookmarked | None | “apply to the two jobs i bookmarked” 

### t22 ❌ (dropped, revisit, ref 2026-11-30)
> maybe sign up for that pottery class. need to finish the essay for english, due wednesday. pottery is 200 dollars so no. the essay intro is the hard part, do that first

- gold: Finish English essay | 2026-12-02 
- pred: Maybe sign up for that pottery class | None | “maybe sign up for that pottery class” INVENTED:resurrected_dropped
- pred: Finish the essay for english, due wednesday | 2026-12-02 | “need to finish the essay for english, due wednesday” 

### t23 ✅ (relative_date, plain, ref 2026-11-30)
> by the 4th: send rsvp for the wedding. by the 7th: renew car registration. sometime: clean the garage

- gold: RSVP for wedding | 2026-12-04 
- gold: Renew car registration | 2026-12-07 
- gold: Clean garage | None 
- pred: By the 4th: send rsvp for the wedding | 2026-12-04 | “by the 4th: send rsvp for the wedding” 
- pred: By the 7th: renew car registration | 2026-12-07 | “by the 7th: renew car registration” 
- pred: Sometime: clean the garage | None | “sometime: clean the garage” 

### t24 ❌ (revisit, deadline_change, dropped, ref 2026-12-03)
> big week. finish the website mockup for the client by friday. think about getting a standing desk. actually the client wants the mockup monday not friday, nice. the standing desk can wait honestly, not buying it. also invoice the last project

- gold: Finish website mockup | 2026-12-07 
- gold: Invoice last project | None MISSED
- pred: Finish the website mockup for the client by friday | 2026-12-04 | “finish the website mockup for the client by friday” 
- DEADLINE WRONG on 'Finish website mockup': want 2026-12-07, got 2026-12-04

### t25 ❌ (non_task, plain, ref 2026-11-30)
> therapist said to write things down so here goes. i hate that i forgot moms call yesterday. call mom back. buy more coffee. i think i need a vacation

- gold: Call mom back | None 
- gold: Buy coffee | None 
- pred: Therapist said to write things down so here goes | None | “therapist said to write things down so here goes” INVENTED:non_task
- pred: Call mom back | None | “call mom back” 
- pred: Buy more coffee | None | “buy more coffee” 

### t26 ✅ (multi, ref 2026-11-30)
> email the professor and the TA about the extension, and also register for spring classes by the 9th when registration closes

- gold: Email professor and TA about extension | None 
- gold: Register for spring classes | 2026-12-09 
- pred: Email the professor and the ta about the extension, and | None | “email the professor and the TA about the extension, and” 
- pred: Register for spring classes by the 9th when registration closes | 2026-12-09 | “also register for spring classes by the 9th when registration closes” 

### t27 ✅ (revisit, relative_date, ref 2026-11-30)
> get the oil change. return jake's drill. pick up the kids at 3 today. and the drill, jake needs it back by wednesday

- gold: Oil change | None 
- gold: Return Jake's drill | 2026-12-02 
- gold: Pick up kids | 2026-11-30 
- pred: Get the oil change | None | “get the oil change” 
- pred: Return jake's drill | 2026-12-02 | “return jake's drill” 
- pred: Pick up the kids at 3 today | 2026-11-30 | “pick up the kids at 3 today” 

### t28 ✅ (dropped, revisit, ref 2026-11-30)
> start meal prepping on sundays. fix the bike tire. learn guitar?? lol no. honestly meal prepping is never going to happen, skip. bike tire though, need it for commuting

- gold: Fix bike tire | None 
- pred: Fix the bike tire | None | “fix the bike tire” 

### t29 ❌ (relative_date, plain, ref 2026-12-03)
> tomorrow morning: blood test. saturday: kids soccer snacks. monday: team presentation

- gold: Blood test | 2026-12-04 MISSED
- gold: Bring soccer snacks | 2026-12-05 MISSED
- gold: Team presentation | 2026-12-07 MISSED

### t30 ✅ (non_task, plain, ref 2026-11-30)
> brain dump time. im so behind on everything. reply to the landlord. order printer ink. finish the chapter 4 reading for thursday class. why do i do this to myself

- gold: Reply to landlord | None 
- gold: Order printer ink | None 
- gold: Chapter 4 reading | 2026-12-03 
- pred: Reply to the landlord | None | “reply to the landlord” 
- pred: Order printer ink | None | “order printer ink” 
- pred: Finish the chapter 4 reading for thursday class | 2026-12-03 | “finish the chapter 4 reading for thursday class” 

### t31 ❌ (deadline_change, multi, ref 2026-11-30)
> submit expense report and book the conference hotel both by friday. scratch that, finance wants expenses by wednesday

- gold: Submit expense report | 2026-12-02 
- gold: Book conference hotel | 2026-12-04 
- pred: Submit expense report | None | “submit expense report” 
- pred: Book the conference hotel both by friday | 2026-12-04 | “and book the conference hotel both by friday” 
- DEADLINE WRONG on 'Submit expense report': want 2026-12-02, got None

### t32 ✅ (revisit, ref 2026-11-30)
> clean the apartment before the guests come. text ana about dinner plans. the apartment, mostly the kitchen and bathroom honestly. buy wine

- gold: Clean apartment | None 
- gold: Text Ana about dinner | None 
- gold: Buy wine | None 
- pred: Clean the apartment before the guests come | None | “clean the apartment before the guests come” 
- pred: Text ana about dinner plans | None | “text ana about dinner plans” 
- pred: Buy wine | None | “buy wine” 

### t33 ❌ (dropped, deadline_change, revisit, ref 2026-12-03)
> halloween costume idea for next year lol. finish the quarterly budget by the 10th. sell the old couch on marketplace. forget the costume thing obviously. budget is now due the 8th, they moved the meeting

- gold: Finish quarterly budget | 2026-12-08 
- gold: Sell old couch | None MISSED
- pred: Finish the quarterly budget by the 10th | 2026-12-08 | “finish the quarterly budget by the 10th” 

### t34 ❌ (multi, ref 2026-11-30)
> wrap presents, mail the package to grandma by the 14th, and write the holiday cards

- gold: Wrap presents | None 
- gold: Mail package to grandma | 2026-12-14 
- gold: Write holiday cards | None MISSED
- pred: Wrap presents | None | “wrap presents” 
- pred: Mail the package to grandma by the 14th, and write the holiday cards | 2026-12-14 | “mail the package to grandma by the 14th, and write the holiday cards” 

### t35 ✅ (non_task, revisit, ref 2026-11-30)
> brain is foggy. need to schedule the eye exam. i keep losing my glasses lol. also return the sweater to target. oh and the eye exam, insurance covers it only until dec 31 so get it in before then

- gold: Schedule eye exam | 2026-12-31 
- gold: Return sweater to Target | None 
- pred: Schedule the eye exam | 2026-12-31 | “need to schedule the eye exam” 
- pred: Return the sweater to target | None | “also return the sweater to target” 

### t36 ❌ (dropped, ref 2026-11-30)
> buy a treadmill? clean the car. send the photos to aunt rita. ok treadmill no, way too big for the apartment

- gold: Clean the car | None 
- gold: Send photos to Aunt Rita | None 
- pred: Buy a treadmill | None | “buy a treadmill” INVENTED:resurrected_dropped
- pred: Clean the car | None | “clean the car” 
- pred: Send the photos to aunt rita | None | “send the photos to aunt rita” 

### t37 ❌ (relative_date, multi, ref 2026-12-03)
> today: finish the lab writeup. tomorrow: office hours at 11. sunday: laundry and meal prep

- gold: Finish lab writeup | 2026-12-03 
- gold: Go to office hours | 2026-12-04 MISSED
- gold: Laundry | 2026-12-06 MISSED
- gold: Meal prep | 2026-12-06 MISSED
- pred: Today: finish the lab writeup | 2026-12-03 | “today: finish the lab writeup” 

### t38 ✅ (deadline_change, revisit, ref 2026-11-30)
> need to make slides for my book club talk on the 9th. oh wait the talk got pushed to the 16th. ok so slides by the 16th

- gold: Make book club talk slides | 2026-12-16 
- pred: Make slides for my book club talk on the 9th | 2026-12-16 | “need to make slides for my book club talk on the 9th” 

### t39 ✅ (multi, non_task, ref 2026-11-30)
> i feel like a failure but whatever. pick up the package from the post office and buy stamps while im there. finish the scholarship form by the 15th

- gold: Pick up package from post office | None 
- gold: Buy stamps | None 
- gold: Finish scholarship form | 2026-12-15 
- pred: Pick up the package from the post office | None | “pick up the package from the post office” 
- pred: Buy stamps while im there | None | “and buy stamps while im there” 
- pred: Finish the scholarship form by the 15th | 2026-12-15 | “finish the scholarship form by the 15th” 

### t40 ✅ (revisit, dropped, deadline_change, ref 2026-11-30)
> ok. 1 call the bank about the fraud charge. 2 maybe redo my whole budget spreadsheet. 3 pay the credit card, due the 5th. 4 bank again, they close early on fridays so call by thursday. 5 budget spreadsheet nah, not this month. 6 credit card is actually due the 3rd i checked

- gold: Call bank about fraud charge | 2026-12-03 
- gold: Pay credit card | 2026-12-03 
- pred: 1 call the bank about the fraud charge | 2026-12-03 | “1 call the bank about the fraud charge” 
- pred: 3 pay the credit card, due the 5th | 2026-12-03 | “3 pay the credit card, due the 5th” 
