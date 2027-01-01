# Stopped recurrence and finance identity

Stopping is independent of editing. A stopped reminder retains its stop timestamp and previous delivery marker when its title, notes or schedule are edited. A stopped task retains its cadence, original anchor and stop timestamp after an ordinary edit. Neither edit creates another occurrence. The editors explain that saving keeps the item stopped; create a new item to start a separate series. There is no implicit resume action.

JSON and task CSV retain stopped recurrence details. Home effort is exported for Home-area tasks even when a room has not been assigned, and for tasks carrying household room metadata.

## Sheet display versus write identity

A card bill can display a full statement balance while its source cell contains a minimum payment. `UpcomingBill.SourceAmount` retains that original nullable cell value. Mark stopped validates the original name, source amount, due date and header positions, then changes only Status. It leaves the amount, Paid box and other cells untouched. A changed amount or moved identity still fails closed.

These identity/formula checks are separate Google Sheets reads before a positional write. They reduce stale writes but cannot isolate a simultaneous external editor moving rows between the final check and the write. Google Sheets does not supply a compare-and-swap condition for this value update. Review the resulting sheet and refresh before retrying an unconfirmed operation; this change does not claim atomic isolation from other editors.

## Recurring inference

An inactive definition no longer suppresses all charges sharing a merchant word. Suppression requires an exact normalized merchant/product name, matching amount and observed cadence, and one unique candidate. If the recurring table itself contains an optional Account column, it scopes that identity and is included in stale-write checks. An account name in the separate side-by-side accounts table is never treated as the charge's account.

When an unscoped row matches multiple accounts at the same amount, the inferred charges remain visible with their account labels. Inactive definitions do not count as active tracking, so unmatched charges remain in the existing Money review actions; those action keys distinguish accounts. Clarify the existing row's account or product name before relying on its stopped status to exclude an inferred charge. An active definition matching the same candidate also prevents a stale inactive definition from hiding it. This is deliberately conservative; inferred schedules remain estimates.

Regression tests reproduce the reminder restart, erased stopped-task metadata, projected-card write rejection and cross-account/product suppression before the fixes. They also cover unchanged versus changed raw sheet amounts, optional account identity, calendar/delivery exclusions, exports and successor prevention. No database migration or private account data is required.

## Native date/time focus

WebKit can focus a date-field segment without matching `:focus-visible` on the input element. Date/time controls now use the shared focus ring when `:focus-within` matches, so the host remains visibly focused for keyboard users. Real-browser checks cover planned/due dates and reminder time in both themes and at phone/desktop widths.
