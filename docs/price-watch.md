# Price watch setup

MediaVault → **Price watch** checks prices every 6 hours and tells you when something drops to
the most you'd pay (decision 076). It never buys anything. Records work as soon as the Discogs
token is set. Steam games and LEGO sets or console games each need one free key.

## Alerts on your phone

Alerts use the same channels as reminders. Without ntfy or email set up, price drops show only in
LifeHub's notifications panel. See **Settings › Reminders**.

## Steam games: IsThereAnyDeal

1. Sign in at [isthereanydeal.com](https://isthereanydeal.com) and verify your email address
   (unverified accounts get a much lower rate limit).
2. In your account, find the API section and register an app, for example
   "LifeHub, self-hosted price watch". The API key is shown with the app.
3. On the server: `printf '%s' 'YOUR_KEY' > deploy/secrets/itad_api_key`
4. `cd deploy && docker compose up -d app`

To watch a game, paste its Steam store link (store.steampowered.com/app/…). The price is the
cheapest of Steam and the other authorised PC stores IsThereAnyDeal follows, in US dollars.

## LEGO sets and console games: eBay

1. Create a free account at [developer.ebay.com](https://developer.ebay.com) and accept the
   API License Agreement (that's yours to read and agree to).
2. eBay asks every production keyset to handle "marketplace account deletion" notices. LifeHub
   keeps no eBay member data (only the cheapest listing's price, title and link), so apply for
   the **exemption** where the developer portal asks about account deletion notices, and say that.
3. Under **Application Keys**, create a **Production** keyset. You need the **App ID** and the
   **Cert ID**. (The Browse API's item search is part of every keyset's default access.)
4. On the server:
   - in `deploy/.env`: `EBAY_CLIENT_ID=YOUR_APP_ID`
   - `printf '%s' 'YOUR_CERT_ID' > deploy/secrets/ebay_client_secret`
5. `cd deploy && docker compose up -d app`

To watch a LEGO set, enter its set number (10333); LifeHub searches eBay for "LEGO 10333". For a
console game, enter its name and platform ("Mario Kart World Switch 2"). A listing counts only
when its title has every word, it's new and Buy It Now, and it isn't instructions, a case or an
empty box. Shipping is added when eBay states it.

## Updating an existing server

`deploy/update.sh` creates the two new secret files empty if they're missing, so updating
without keys works and just leaves those sources off. Running `docker compose` by hand after a
`git pull` needs them to exist: `touch deploy/secrets/itad_api_key deploy/secrets/ebay_client_secret`.
