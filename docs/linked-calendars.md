# Linking Google and Apple calendars

LifeHub can read your Google Calendar and Apple (iCloud) calendars and show their events on the Week page, the Timeline, Home and the Calendar page, so suggestions plan around them (decision 075). It only reads: nothing in LifeHub is written back to those calendars, and their events never go out through LifeHub's own feed or Google sync.

Each calendar has a private link. You copy it once and paste it into **Settings › Calendar › Calendars LifeHub reads**. LifeHub then reads it every 30 minutes. It keeps titles and times only, from a week back to four months ahead.

Anyone with one of these links can read that calendar, so keep them private. LifeHub stores them encrypted and never shows them again.

## Google Calendar

The link is only shown on a computer, not in the phone app.

1. Open [calendar.google.com](https://calendar.google.com) and click the gear, then **Settings**.
2. Under **Settings for my calendars** on the left, click the calendar to link (your main one has your name).
3. Click **Integrate calendar** and copy **Secret address in iCal format**. It ends in `basic.ics`.
4. In LifeHub, open **Settings › Calendar**, paste it under **Calendars LifeHub reads**, give it a name if you like, and tap **Link calendar**.

Repeat for each Google calendar you want. A calendar you only subscribe to (like a holidays calendar) has its own link under **Integrate calendar** too.

To stop it: tap **Remove** in LifeHub. To make the old link useless everywhere, click **Reset** next to the secret address in Google and link the new one.

## Apple Calendar (iCloud)

Only iCloud calendars have a link. A calendar that lives only on your phone, or an Exchange or Outlook calendar added to it, can't be shared this way.

On an iPhone:

1. Open **Calendar** and tap **Calendars** at the bottom.
2. Tap the **ⓘ** beside the iCloud calendar to link.
3. Turn on **Public Calendar**, then tap **Share Link…** and **Copy**. It starts with `webcal://`.
4. In LifeHub, open **Settings › Calendar**, paste it under **Calendars LifeHub reads** and tap **Link calendar**.

On a Mac: in Calendar, Control-click the calendar, choose **Share Calendar…**, tick **Public Calendar**, then copy the address.

"Public" here means anyone with the link can see it; Apple doesn't list it anywhere. To stop it, remove it in LifeHub and turn **Public Calendar** off. Turning it on again makes a new link.

## Good to know

- Don't link the calendar LifeHub writes to (the one from **Google Calendar** in Settings) or one that subscribes to LifeHub's feed, or events would show twice. LifeHub skips its own feed's events, but Google gives the ones it wrote new names.
- A change in Google or Apple shows in LifeHub within about 30 minutes, or straight away with **Read now**.
- If a link stops working, Settings says why (for example the link was reset) and keeps showing the last events it read until you fix or remove it.
