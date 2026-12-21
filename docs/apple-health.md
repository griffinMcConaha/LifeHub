# Apple Health for the daily check-in

A web app can't read Apple Health, so an iPhone Shortcut reads it and sends it to LifeHub's check-in (decisions 070, 078 and 082). From one send the check-in gets:

- **Sleep hours:** the time Health counts as asleep between noon yesterday and noon today. When your Apple Watch and iPhone both record the night, the overlap counts once. A nap after noon counts toward the next night. If Health has only "In Bed" time (an iPhone without a watch), that's used instead.
- **Sleep quality, 1 to 5:** worked out from the night's stages, the way Apple's Sleep Score weighs duration and interruptions. 7.5 hours or more asleep is 5, 7 is 4, 6 is 3, 5 is 2, less is 1; 30 minutes awake in the middle of the night takes one off, an hour takes two. It needs a watch's sleep stages, so "In Bed" time alone leaves it to you.
- **Energy, 1 to 5:** estimated the way readiness scores are, from this morning's heart rate variability and resting heart rate against your own usual (the middle of the last 30 mornings), and last night's sleep. It starts at 3: heart rate variability 10% above your usual adds one and 15% below takes one off; resting heart rate 3 beats below adds one and 5 above takes one off; under 6 hours of sleep takes one off. It waits until Health has sent 7 mornings of readings.
- **Movement minutes:** today's exercise minutes (the green ring).

Apple's own Sleep Score and Readiness score aren't open to Shortcuts or other apps, so LifeHub works out its own from the same kind of data. Mood stays yours to rate.

Once Health has sent in the last two weeks, the check-in stops asking you to type sleep and movement: it shows Health's numbers and has **Correct sleep or movement** for a wrong one. For energy and sleep quality, pick another number to correct it. A number you set yourself is kept for that day only, and Health fills the next day as usual. The card shows "from Health" next to what it filled, and Today says "Health estimates energy" when Health set it.

With no energy at all, a night under 6 hours plans today like a low-energy check-in, about two thirds of your usual hours (decision 078).

LifeHub keeps the day's totals, the two ratings and the morning's resting heart rate and heart rate variability (so energy has a usual to compare with), never the samples, and doesn't log them. **Settings › Daily plan › Apple Health** shows how many check-ins have Health numbers and removes them all, readings included, after asking once.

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
5. **Calculate Statistics**: **Sum** of **Health Samples**, then **Set Variable** `exercise` to **Statistics Result**.

**Heart**

6. **Find Health Samples** where **Type** is **Resting Heart Rate** and **Start Date** is **today**.
7. **Calculate Statistics**: **Average** of **Health Samples**, then **Set Variable** `resting` to **Statistics Result**.
8. **Find Health Samples** where **Type** is **Heart Rate Variability** and **Start Date** is in the last **1 day**.
9. **Calculate Statistics**: **Average** of **Health Samples**, then **Set Variable** `hrv` to **Statistics Result**.

Without an Apple Watch, steps 6 to 9 find nothing; leave them out and energy stays yours to rate.

**Send**

10. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/health`. Tap the arrow to show its options:
    - **Method:** POST
    - **Headers:** key `Authorization`, value `Bearer lh_…`
    - **Request Body:** JSON with four keys: `sleepText` (Text) = **Combined Text**, `exerciseMinutes` (Number) = **exercise**, `restingHeartRate` (Number) = **resting**, and `hrv` (Number) = **hrv**.
11. **Get Dictionary Value**: the value for `date` in **Contents of URL**.
12. **If** **Dictionary Value** **has any value**: nothing (or **Show Notification** with the `summary` value while you're testing). **Otherwise**: **Show Result** "LifeHub didn't save it: **Contents of URL**".

The first run asks to read Sleep, Exercise Minutes, Resting Heart Rate and Heart Rate Variability from Health, and to send data to your LifeHub address. Allow both.

These steps were written without an iPhone to hand, so a menu name may read a little differently on your iOS version. The request in step 10 is what matters.

## Running it every day

In the Shortcuts app, **Automation › New Automation**:

- **Morning, for last night's sleep and this morning's heart readings:** **Sleep › Wake Up** (or **Time of Day** a little after you usually get up), **Run Immediately**, then run **Send Health to LifeHub**.
- **Evening, for the day's exercise:** **Time of Day** 9:00 PM, daily, **Run Immediately**, the same Shortcut.

Each run replaces what the last one sent for the same day, so running it more often is fine. iPhone keeps Health locked while the phone is locked, so a run at a locked moment can find nothing. LifeHub then changes nothing and answers "Nothing to save". The next run fills it in, or run it by hand ("Hey Siri, send Health to LifeHub").

## What LifeHub answers

A saved send returns `date`, `sleepHours`, `movementMinutes`, `sleepQuality`, `energy`, `saved` and `kept` (numbers left alone because you set them), `skipped` (sleep lines that couldn't be read) and `summary`, one sentence. A send with nothing to save, a date in the future or more than 7 days back, or numbers out of range gets a 400 with an `error` and changes nothing. A wrong or revoked token gets an empty 401.

Other ways to send sleep, for a Shortcut built differently: `sleep` as a list of `{ "start", "end", "value" }`, or `sleepHours` already summed (sleep quality then stays yours, since it needs the stages). `restingHeartRate` takes 25 to 200 and `hrv` up to 300 milliseconds. Add `date` (`2026-12-31`) to fill an earlier day's check-in.

## Stopping

Turn off the automations on your iPhone, or revoke the token in **Settings › iPhone Shortcuts**. To take the numbers already sent off your check-ins, use **Remove Health numbers** in **Settings › Daily plan**.
