# API contract

`openapi.yaml` is the source of truth for the local API between the desktop UI
and the enforcement service. `api-types.ts` is generated from it and must never
be edited by hand.

The contract was written before any endpoint existed, on purpose. The UI is being
designed in parallel, and designing against a moving target is how the two halves
end up disagreeing about what a screen is for.

## Regenerating the types

```powershell
cd contracts
npx openapi-typescript openapi.yaml -o api-types.ts
```

Run this after any change to `openapi.yaml`, and commit both files together. A
commit that changes one without the other is a bug waiting to happen.

## Using the types in the UI

```ts
import type { components } from "../contracts/api-types";

type Rule = components["schemas"]["Rule"];
type ChangeClassification = components["schemas"]["ChangeClassification"];
type UnlockRequest = components["schemas"]["UnlockRequest"];
```

## The one design point worth knowing

**No endpoint can loosen a restriction.** There is no delete-a-rule endpoint, no
widen-a-window endpoint, and no lower-a-tier endpoint. There is one write path
for rules: post a complete proposed rule set to `/rules/proposal`, and the
service decides what happens to it.

A proposal that permits strictly less applies at once. A proposal that permits
anything new becomes a pending request with a seven-day wait. A proposal touching
the permanent tier is refused outright and no wait changes that.

This shapes the UI more than anything else in the document. An edit screen is not
a form that saves. It is a form that submits a proposal and then shows you what
that proposal costs. `/rules/classify` exists precisely so the screen can show
the cost before the user commits, and it records nothing, so opening an edit form
and closing it again cannot reset a countdown.

## Screens this contract is meant to support

| Screen | Endpoints |
| --- | --- |
| Today | `/status`, `/tasks`, `/calendar/events`, `/pomodoro/sessions` |
| Rules | `/rules`, `/rules/classify`, `/rules/proposal` |
| Pending requests | `/unlock-requests` |
| Insight | `/insight/daily`, `/insight/trends` |
| Lock | `/lock`, `/lock/attempt` |

## Status

The contract is frozen in shape. No endpoint is implemented yet.
