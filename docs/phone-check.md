# Checking LifeHub on a real phone

These checks need your own server and phone, so the automated tests can't do them. The tests use stand-ins for push, email and calendar apps. Each check takes a few minutes. Do them after [deploying](../deploy/README.md) with HTTPS working.

Tick each box as you go. If something doesn't match, note what you saw and which phone and app you used.

## 1. Home screen app

- [ ] **Install.** On iPhone, open your LifeHub address in Safari, then Share › **Add to Home Screen**. On Android, use Chrome › **Install app**.
  - *Expect:* the dark "LH" icon, named LifeHub.
- [ ] **Open from the icon.** It opens without the browser's address bar, the status bar is dark, and you're still signed in (or sign in once).
- [ ] **Shortcuts.** Long-press the icon. On Android it offers Ask, Reminders, Calendar and Log a play, and each opens the right page. iPhone doesn't show these; that's expected.
- [ ] **Rotate and scroll.** The tab bar stays at the bottom, nothing hides under the notch or home bar, and tables in Finance scroll sideways inside their card.
- [ ] **Tab bar.** Home, LifeOS, **+**, Media, Finance, with **+** in the middle.
- [ ] **More.** Tap the **More** grid at the right of the top bar. Calendar, Closet, Cavs, Insights and Settings are at the top, then every page of Insights, Finance, LifeOS and MediaVault. The page you're on is highlighted, a tap goes there and closes the sheet, and swiping down or the × closes it with nothing else changed. On Calendar, Insights or Settings, the More button is highlighted.
- [ ] **Text size.** Set the phone's text size one or two steps larger (iPhone: Settings › Display & Brightness › Text Size). LifeHub's text grows and nothing overlaps.

## 2. Calendar feed

- [ ] **Make a link.** In LifeHub, open Settings › Calendar and create a link.
  - *Expect:* the address is shown once and starts with `https://`.
- [ ] **Subscribe.** On iPhone, choose **Subscribe on this device**; the Calendar app asks to subscribe, and you accept. On Android with Google Calendar, add the link on a computer under Other calendars › From URL.
- [ ] **Events appear.** Within a few minutes (Google can take hours), the calendar shows tasks due, bills and reminders. Bills show their name but **no amount**.
- [ ] **Updates.** Add a reminder in LifeHub for tomorrow. It appears in the phone calendar at its next refresh, about an hour on iPhone.
- [ ] **Turn it off.** Press **Turn off** next to the link in Settings. At the next refresh the subscription stops updating, and opening the old address in a browser gives an error (404).

## 3. Reminders and the weekly digest

Set up at least one channel first ([Reminders on your phone or by email](../deploy/README.md#reminders-on-your-phone-or-by-email-optional-free)).

- [ ] **Test push.** Settings › Reminders & digest › **Send a test** next to ntfy. The ntfy app shows a notification within a few seconds, even with the app closed.
- [ ] **Test email.** **Send a test** next to email. The message arrives, and isn't in spam. If it is, mark it "not spam" once.
- [ ] **A real reminder.** Create a reminder for 5 minutes from now. It arrives by each channel on time, give or take a minute. Tapping **Done** in LifeHub stops it repeating.
- [ ] **Weekly digest.** Settings › Reminders & digest › **Send it now**. You get one short message: the week's tasks and bills by name and day, with **no amounts**.
- [ ] **Scheduled digest.** Turn the digest on for a day and time an hour from now. It arrives once, at that hour, and doesn't arrive again until the next week.

## 4. A quick look at the new pages

- [ ] **MediaVault › Discover.** "Look them up on MusicBrainz" lists albums by your artists within a few seconds per artist. "Find a pressing" opens Add with the search filled in.
- [ ] **Closet.** Tap **Add photos** and take one of a shirt on a plain background, then pick two or three more from your library. They show as "Reading…" and, a minute or two each, move to "To check".
  - *Expect:* the type and main color are right most of the time. Navy against black, and brands, are worth a look.
- [ ] **A clothing tag.** Open a piece, tap **Photograph the tag** and hold the phone close. When it's back to check, the size is filled in as the tag prints it.
- [ ] **Closet › What to wear.** Set your area in Settings › Weather first. The temperatures match your phone's weather app within a few degrees, and the ideas suit the day.
  - *Expect:* after **Wear this**, that top doesn't come up again for a week unless there's little else.
- [ ] **Closet › Gaps.** With ten or more checked pieces, each count matches what's in your closet.
- [ ] **Finance › Spending and Cash flow.** The numbers match your sheet: this month's spending against your own sense of it, and today's checking balance as the starting point.

## When something is off

Note the step, what you expected and what you saw, plus the phone, its OS version and the app (Safari, Chrome, ntfy, Gmail…). Don't include amounts or screenshots of the Finance pages: describe them instead.

## 5. Snap to add on your own shelf

Do this once the photo reader is set up (Settings › Ask & photo reader says it's ready). It is the test that decides whether snap to add is good enough. Note the results in docs/decisions.md under 050.

- [ ] **Speed.** Settings › Ask & photo reader › **Try a photo** with a back sleeve. Note the seconds. The first photo after a while also loads the model, so try twice.
- [ ] **Twenty records you know.** Mix eras and formats: some from before 1985 with no barcode, some reissues, a few CDs. For each, in the installed app: Add › From a photo, the back sleeve, then **Add the label too**, then **Find this record**. Count it a first-try match if the right pressing is the top result. Don't add the records; **Start over** is fine.

  | | Count |
  | --- | --- |
  | Right pressing first | |
  | Right album, wrong pressing first | |
  | Nothing useful | |

- [ ] **What failed.** For each miss, note what "What was read" showed: a misread catalog number, a missing label, a wrong side of the sleeve, a timeout.
- [ ] **Runout.** On three vinyl records, at Check the runout, use **Read it from a photo** with the light at an angle. Note how many sides came out right without correcting.
- [ ] **Match later.** Save one hard record to Match later from the photo flow. Within a few minutes, it shows "Is it one of these?" there.

## 6. Shortcuts for People, Journal and Today

Build the Shortcuts first, as [iPhone Shortcuts](shortcuts.md) describes.

- [ ] **Log a win.** A Shortcut that asks for text and posts `{"title": …}` to `/api/v1/wins`. Run it by Siri. The win shows on Journal › Work wins with today's date.
- [ ] **Log a decision.** The same with `/api/v1/decisions`. It shows on Journal › Decisions with a look-back day 90 days out.
- [ ] **Talked to someone.** Post `{"name": …}` to `/api/v1/people/talked` with a first name from People. That person's "last talked" becomes today. With a first name two people share, the Shortcut gets an error and nothing changes.
- [ ] **Add a task.** Post `{"title": …}` to `/api/v1/tasks`. It shows in the Inbox; with `"today": true` it shows on Today's list. Share a Safari page to the Share Sheet version: the task has the page's link.
- [ ] **Mark a habit done.** Post `{"name": …}` to `/api/v1/habits/done` with the start of a habit's name. Its chip on Home is ticked for today. Run it again: it stays ticked.
- [ ] **What's on today.** GET `/api/v1/today`, then **Get Dictionary Value** `summary` and **Speak Text**. Siri reads the same things as Today's Also today card, or "Nothing else today."

## 7. Collection stickers

Needs a few blank NFC stickers and a tag-writing app (NFC Tools, for example). See [NFC stickers](nfc-tags.md).

- [ ] **Make the links.** NFC tags › Open a collection › **Make links for vinyl, CDs, movies, games and books**. Five appear, each with its own short link.
- [ ] **Write one.** Copy the Vinyl link, write it to a sticker, and tap the sticker with the phone unlocked. The banner opens Safari on Library › Music with only Vinyl picked. If Safari asks you to sign in, tick **Keep me signed in**; you land on the vinyl list afterwards, and the next tap goes straight there.
- [ ] **Point it elsewhere.** Change that sticker's **Opens** to Games. Tap the same sticker: it opens Games, and "Last tapped" on the page shows the time.
- [ ] **Remove and set up again.** Remove the sticker on the page and tap it. You get "This sticker isn't set up yet"; pick Books and save. The next tap opens Books.
