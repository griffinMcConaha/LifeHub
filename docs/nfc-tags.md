# NFC stickers that log plays

Any blank NFC sticker works (NTAG213 or bigger). The **NFC tags** page (`/media/tags`, or **NFC tag** on a record's page) shows the exact links for your server, with a Copy button and, in Chrome on Android, **Write to a sticker**.

## Three ways to set one up

| Sticker | What a tap does | Setup |
| --- | --- | --- |
| **By the turntable**: `/media/played?via=nfc` | Opens "What's on the turntable?"; one more tap on the record logs it | Write the link to the sticker |
| **On a record**: `/media/tap/{releaseId}` | Opens that record with a big **Log a play** button | Write the link to the sticker |
| **On a record, no confirm** | Logs the play straight away, through the API | One iPhone automation per sticker, with a Shortcuts token |

All three record the play with the source "NFC tag", which shows in the record's play history.

## Writing a sticker on iPhone

1. Copy the link from the NFC tags page.
2. In a free tag-writing app (NFC Tools, for example), choose **Write → Add a record → URL** and paste the link.
3. Choose **Write** and hold the top of the phone to the sticker.

Tapping a written sticker shows a banner on an unlocked iPhone (iPhone XS or later). Tap the banner to open LifeHub. If you're signed out, you'll sign in and land back on the same page.

## The no-confirm automation

1. Make a token in **Settings → iPhone Shortcuts**.
2. In Shortcuts, open **Automation → + → NFC**, scan the sticker and choose **Run Immediately**.
3. Add **Get Contents of URL**:
   - URL: `https://<your LifeHub>/api/v1/plays`
   - Method: `POST`
   - Header: `Authorization` = `Bearer lh_…`
   - Request body (JSON): `releaseId` (number) = the id shown on the NFC tags page, `source` (text) = `nfcTag`
4. Optionally add **Show Notification** with the result's `title`.

iPhone automations recognise each sticker by its own id, not by what's written on it. Each record therefore needs its own automation, and the sticker doesn't need a link written to it at all.

## Double taps

Phones often read a sticker twice. A tag play of a record within five minutes of the last play of that record isn't counted again. The confirm page says "Already logged", and the API returns the first play with `"alreadyLogged": true`. Plays from the Library, the Played list and ordinary Shortcuts are always added.
