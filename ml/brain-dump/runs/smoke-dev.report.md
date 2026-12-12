# smoke-dev

## Summary

```
{
 "dumps": 3,
 "gold_tasks": 6,
 "pred_tasks": 6,
 "missed_rate": 0.167,
 "missed_ci": [
  0.03,
  0.564
 ],
 "missed": 1,
 "invented_rate": 0.167,
 "invented_ci": [
  0.03,
  0.564
 ],
 "invented": 1,
 "invented_breakdown": {
  "non_task": 1
 },
 "merges": 0,
 "splits": 0,
 "merge_split_dump_rate": 0.0,
 "merge_split_ci": [
  0,
  0.562
 ],
 "deadline_acc": 0.0,
 "deadline_ci": [
  0,
  0.434
 ],
 "deadlines_scored": 5,
 "clean_rate": 0.0,
 "clean_ci": [
  0,
  0.562
 ],
 "correct": 0,
 "incorrect": 3,
 "invalid": 0,
 "warm_median_s": 6.78,
 "warm_p95_s": 6.94,
 "verdicts": {
  "invented_rate": "INCONCLUSIVE",
  "missed_rate": "INCONCLUSIVE",
  "merge_split_dump_rate": "INCONCLUSIVE",
  "deadline_acc": "FAIL",
  "clean_rate": "FAIL",
  "warm_p95_s": "PASS",
  "cold_first_answer_s": "PASS",
  "peak_working_set_mb": "PASS"
 }
}
```

## Clean-dump rate by tag

| tag | dumps | clean |
|---|---|---|
| deadline_change | 1 | 0 |
| dropped | 1 | 0 |
| multi | 1 | 0 |
| non_task | 1 | 0 |
| plain | 1 | 0 |
| relative_date | 1 | 0 |
| revisit | 1 | 0 |

## Per dump

### d01 ❌ (plain, relative_date, ref 2026-11-30)
> need to fix the leaking tap. renew my library card. finish the cover letter by wednesday

- gold: Fix leaking tap | None 
- gold: Renew library card | None 
- gold: Finish cover letter | 2026-12-02 
- pred: Fix leaking tap | 2026-11-30 | “need to fix the leaking tap.” 
- pred: Renew library card | 2026-11-30 | “need to renew my library card.” approx-quote
- pred: Finish cover letter | 2026-11-30 | “finish the cover letter by wednesday.” approx-quote
- DEADLINE WRONG on 'Fix leaking tap': want None, got 2026-11-30
- DEADLINE WRONG on 'Renew library card': want None, got 2026-11-30
- DEADLINE WRONG on 'Finish cover letter': want 2026-12-02, got 2026-11-30

### d02 ❌ (dropped, deadline_change, revisit, ref 2026-12-03)
> maybe start running in the mornings. book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday

- gold: Book hair appointment | 2026-12-08 
- pred: Book hair appointment for Tuesday | 2026-12-03 | “book the hair appointment for saturday. ugh running isnt realistic right now, no. actually the salon is full saturday so book it for tuesday” 
- DEADLINE WRONG on 'Book hair appointment': want 2026-12-08, got 2026-12-03

### d03 ❌ (non_task, multi, ref 2026-11-30)
> so tired of being tired. pick up the kids jackets from lost and found and email the coach about practice

- gold: Pick up jackets from lost and found | None MISSED
- gold: Email the coach about practice | None 
- pred: Collect kids jackets from lost and found | 2026-11-30 | “so tired of being tired.” INVENTED:non_task
- pred: Email coach about practice | 2026-11-30 | “pick up the kids jackets from lost and found and email the coach about practice” 
- DEADLINE WRONG on 'Email the coach about practice': want None, got 2026-11-30
