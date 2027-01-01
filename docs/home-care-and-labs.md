# Home care, recurring work and debugging labs

Home care (`/lifeos/home`) uses the existing LifeOS task engine. Add a chore with a room, effort, time estimate and optional responsibility label. Choose starter chores individually; nothing is added automatically. Starters repeat from completion. A 5-, 15- or 30-minute reset selects due chores that fit the budget; future and postponed work stays out. Low effort can be selected, and is initially selected after a low-energy check-in. Planning a reset is explicit.

The storage directory answers “where does this belong?” with an item, room and spot. It is searchable, editable and included in the LifeOS JSON export. Household labels do not add accounts or send messages. No purchases are required.

Task editors offer daily, weekly, monthly and completion-based presets. Week suggestions have a Make recurring action that opens a prefilled editor; saving is still explicit. Stop recurring retains completed work and marks the selected task and its pending descendants stopped. Skipping one occurrence remains separate. Reminders have Stop recurring too, stay in a Stopped group, and no longer enter calendars or delivery queues. Editing and saving a stopped reminder restarts it. Monthly and yearly reminders retain their original anchor day across short months and leap years; existing reminders acquire an anchor at their next completion because earlier intentions cannot be reconstructed.

Finance recurring charges and bill rows can be marked stopped when writes are enabled and the sheet has a Status column. LifeHub validates the current headers and row identity, rejects formula cells and writes only `Inactive`. This does not cancel a subscription, pay a bill or move money. A recurring definition and an existing bill are separate records and must be stopped separately. Inactive definitions suppress transaction-derived recurring suggestions. Stopped bill occurrences remain recorded and are not reintroduced by the forecast.

Debugging labs (`/lifeos/study/labs`) guide predict → trace → repair → explain for a ring buffer, scheduling starvation, ISR logging and timer divider counts. These are deterministic teaching models with bounded inputs, not a compiler or hardware simulator. A saved practice record includes the first prediction/repair score and the learner's explanation. Explanations are not automatically graded. Progress uses the existing learning history.

The dark phone theme color is now navy (`#10213B`) and the ambient background extends behind the safe area. An installed iPhone app may need to be closed and reopened to refresh its status bar. OS rendering still needs a real-device check.

Notifications close on an outside tap or click, preserve inside actions and allow the outside control to activate. Escape closes and restores focus to the bell.

## Server updates

The repository's deployment is pull based. Green main-branch CI publishes `ghcr.io/griffinmcconaha/lifehub:main` and the backup image for amd64 and arm64. The existing opt-in `lifehub-update` systemd timer runs `deploy/update.sh` at 04:30 in the server's configured timezone. That script backs up, pulls, restarts, checks health and rolls back on failure. From an existing server checkout, run `deploy/update.sh` to update immediately. See [deployment setup](../deploy/README.md).

Publishing an image does not verify that a particular server pulled it. The repository intentionally contains no SSH private key or live host address. Verify the timer and deployed image revision on the server. This release includes additive SQLite and PostgreSQL migrations; keep the pre-update backup when rolling back an image.

## Finance dashboard periods

Finance honors the reporting month explicitly selected in the sheet. A closed month is labeled complete and does not use today's day-of-month for its pace marker. Category totals and transaction links follow that reporting month. Without a verifiable summary month, LifeHub falls back to current dated transactions and omits the plan comparison. Discretionary budget remainder is shown separately from the overall spending-plan comparison; neither is substituted for the other. Rounded summary notes do not establish an exact plan total.
