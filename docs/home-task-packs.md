# Home task packs

In LifeOS → Home care, choose **Choose task pack**. Preview organization tasks, everyday care, or a one-time room reset. Nothing starts selected. Names, rooms, estimates, effort, first due dates, notes and recurrence can be adjusted before the selected work is added.

The organization pack complements an existing cleaning calendar. One-time room resets start without a deadline or repeat. Use existing storage and supplies; the feature never buys anything or schedules a daily stream of reminders. Keep the existing Closet and MediaVault for their inventories.

## Existing work and repeat imports

The preview compares saved LifeOS tasks with the chosen name and known template aliases. It also checks saved linked-calendar occurrences from seven days ago through 120 days ahead. Three or more regular occurrences can establish an observed interval; a single occurrence is labeled unconfirmed. Monthly comparisons account for short months. An interval comparison does not establish identical task content or prove that an unlinked calendar is empty.

Possible overlaps show their source and cadence. To deliberately add a separate task despite an overlap, select that task and acknowledge its matches. Editing a draft clears that acknowledgement. The save rechecks current saved work: a new or changed overlap returns a refreshed preview without adding any part of the batch. Matching rows with known different room labels are treated separately; legacy `Home / Kitchen` style areas are included in room matching.

An item already added from a pack stays tracked when renamed, completed, skipped or stopped. Reimporting it does not create another series or revive stopped work. Open the existing task to inspect it. To create an intentional additional copy, use Add chore. Deleting the entire task history also removes its pack marker.

Calendar readings can be incomplete or stale. The preview shows the saved read time and refresh status; exact-name/alias checks cannot recognize every differently named chore or an event outside the available window. No link is created or refreshed by opening the preview. No external event, existing task or upkeep schedule is edited, deleted or migrated by adding a pack.

## Implementation and verification

- Home pack identity uses a `homepack:` namespace in the existing indexed task ImportKey (at most 40 characters). Only home-pack provenance is copied to successors; PCC import keys retain their existing behavior. No schema change or migration is needed.
- The existing task-edit application is shared between single-task editing and pack creation, so task validation, recurrence anchors, estimates and household metadata stay consistent.
- Adds are serialized per service and use a serializable database transaction. Every selected draft and overlap acknowledgement is validated before any task is saved. The entire batch commits together.
- Read-only calendar projections expose a title, calendar name and local date; protected feed URLs, notes, places and guests do not enter the pack preview.
- Tests cover normalized names/aliases, observed intervals, room matching, stable provenance through deletion/renaming/stop, repeated/concurrent adds, stale acknowledgements, validation rollback, monthly anchors, missed periods and unchanged calendar rows.
- `tests/a11y/packs.mjs` covers opt-in selection, editable undated resets, renamed-item detection, explicit overlap review, and responsive sheets. Pack and adjusted-pack states join the regular accessibility audit.

No personal research document, household calendar, account data or private task list is copied into the public repository. Pack contents are generic and additions remain owner-selected.
