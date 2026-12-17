# Apple Health for the daily check-in

A web app can't read Apple Health, so an iPhone Shortcut reads it and sends two numbers to LifeHub's check-in (decision 069):

- **Sleep hours:** the time Health counts as asleep between noon yesterday and noon today. When your Apple Watch and iPhone both record the night, the overlap counts once. A nap after noon counts toward the next night. If Health has only "In Bed" time (an iPhone without a watch), that's used instead.
- **Movement minutes:** today's exercise minutes (the green ring).

Energy, mood and sleep quality stay yours to rate. A number you type yourself is never replaced: Health fills only empty numbers or ones it filled before, and the check-in card shows "from Health" next to the ones it filled.

LifeHub keeps only those two totals, never the samples, and doesn't log them. **Settings › Daily plan › Apple Health** shows how many check-ins have Health numbers and removes them all after asking once.

## Before you start

- LifeHub is running on your server and its address opens on your phone over HTTPS.
- A token from **Settings › iPhone Shortcuts**. The one your other Shortcuts use works; a separate one named "Health" lets you stop this without stopping the others.

In the steps, `https://YOUR-LIFEHUB` is your LifeHub address and `lh_…` is your token.

## The Shortcut: Send Health to LifeHub

Make a new Shortcut named **Send Health to LifeHub** and add these actions in order.

**Sleep**

1. **Find Health Samples** where **Type** is **Sleep Analysis** and **Start Date** is in the last **2 days**. Sort by Start Date, no limit.
2. **Repeat with Each** item in **Health Samples**. Inside the repeat:
   1. **Format Date**: **Repeat Item › Start Date**, Date Format **ISO 8601**, **Include Time** on.
   2. **Format Date**: **Repeat Item › End Date**, the same way.
   3. **Text**: the first **Formatted Date**, a `|`, the second **Formatted Date**, a `|`, then **Repeat Item › Value**. It reads like `2026-12-16T23:10:00-05:00|2026-12-17T06:45:00-05:00|Core`.
3. After **End Repeat**: **Combine Text** **Repeat Results** with **New Lines**.

**Exercise**

4. **Find Health Samples** where **Type** is **Exercise Minutes** and **Start Date** is **today**.
5. **Calculate Statistics**: **Sum** of **Health Samples**.

**Send**

6. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/health`. Tap the arrow to show its options:
   - **Method:** POST
   - **Headers:** key `Authorization`, value `Bearer lh_…`
   - **Request Body:** JSON with two keys: `sleepText` (Text) = **Combined Text**, and `exerciseMinutes` (Number) = **Statistics Result**.
7. **Get Dictionary Value**: the value for `date` in **Contents of URL**.
8. **If** **Dictionary Value** **has any value**: nothing (or **Show Notification** with the `summary` value while you're testing). **Otherwise**: **Show Result** "LifeHub didn't save it: **Contents of URL**".

The first run asks to read Sleep and Exercise Minutes from Health, and to send data to your LifeHub address. Allow both.

These steps were written without an iPhone to hand, so a menu name may read a little differently on your iOS version. The request in step 6 is what matters.

## Running it every day

In the Shortcuts app, **Automation › New Automation**:

- **Morning, for last night's sleep:** **Sleep › Wake Up** (or **Time of Day** a little after you usually get up), **Run Immediately**, then run **Send Health to LifeHub**.
- **Evening, for the day's exercise:** **Time of Day** 9:00 PM, daily, **Run Immediately**, the same Shortcut.

Each run replaces what the last one sent for the same day, so running it more often is fine. iPhone keeps Health locked while the phone is locked, so a run at a locked moment can find nothing. LifeHub then changes nothing and answers "Nothing to save". The next run fills it in, or run it by hand ("Hey Siri, send Health to LifeHub").

## What LifeHub answers

A saved send returns `date`, `sleepHours`, `movementMinutes`, `saved` and `kept` (numbers left alone because you typed them), `skipped` (sleep lines that couldn't be read) and `summary`, one sentence. A send with nothing to save, a date in the future or more than 7 days back, or numbers out of range gets a 400 with an `error` and changes nothing. A wrong or revoked token gets an empty 401.

Other ways to send sleep, for a Shortcut built differently: `sleep` as a list of `{ "start", "end", "value" }`, or `sleepHours` already summed. Add `date` (`2026-12-31`) to fill an earlier day's check-in.

## Stopping

Turn off the automations on your iPhone, or revoke the token in **Settings › iPhone Shortcuts**. To take the numbers already sent off your check-ins, use **Remove Health numbers** in **Settings › Daily plan**.
