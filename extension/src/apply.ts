/**
 * Computes the update that moves the browser's dynamic rules to a desired set. Pure,
 * so the diff can be tested without a browser, then handed straight to
 * chrome.declarativeNetRequest.updateDynamicRules.
 */
import type { DnrRule } from "./rules";

export interface RuleUpdate {
  readonly removeRuleIds: number[];
  readonly addRules: DnrRule[];
}

/**
 * Every current rule is removed and every desired rule added.
 *
 * Replacing the whole set each cycle rather than diffing keeps the extension stateless
 * about what it applied last: whatever the browser holds, one update brings it exactly
 * to the desired set. buildRules assigns ids deterministically, so this does not churn
 * when nothing changed, and updateDynamicRules applies removals before additions, so
 * reusing an id across the boundary is safe.
 */
export function computeUpdate(currentRuleIds: readonly number[], desired: readonly DnrRule[]): RuleUpdate {
  return {
    removeRuleIds: [...currentRuleIds],
    addRules: [...desired]
  };
}
