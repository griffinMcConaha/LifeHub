# iPhone Shortcuts for People, Journal and Today

Four Shortcuts that call LifeHub's API (decision 051), built by hand in Apple's Shortcuts app. Name each one the way you'll say it to Siri: "Hey Siri, log a win" runs the Shortcut named **Log a win**.

## Before you start

- LifeHub is running on your server with the Shortcuts calls in it, and its address opens on your phone over HTTPS.
- In LifeHub, open **Settings › iPhone Shortcuts** and make a token. It's shown once, so copy it. One token can serve all four Shortcuts. Revoking it there stops them all.

In the steps, `https://YOUR-LIFEHUB` is your LifeHub address and `lh_…` is your token.

## The request every Shortcut makes

Each Shortcut has one **Get Contents of URL** action. Tap the arrow on it to show its options:

- **Method:** POST (GET for "What's on today")
- **Headers:** one header, key `Authorization`, value `Bearer lh_…` (the word Bearer, a space, then the token)
- **Request Body:** JSON, with the keys given below

Each Shortcut that logs something ends with the same check, because LifeHub's answer has an `id` only when it logged the thing. Otherwise it has an `error` text (a name that fits two people, someone not in People, an empty title), or nothing at all for a wrong or revoked token.

1. **Get Dictionary Value**: get the value for `id` in **Contents of URL**.
2. **If** **Dictionary Value** **has any value**: **Show Notification** with the confirmation given below.
3. **Otherwise**: **Show Result** "LifeHub didn't log it: **Contents of URL**". An empty answer there means the token is wrong.

## 1. Log a win

1. **Ask for Input**: Text, prompt "What was the win?"
2. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/wins`, method POST, the header, JSON body with `title` (Text) = **Provided Input**.
3. The error check, confirming with "Win logged".

To also note why it mattered, add a second **Ask for Input** ("Why did it matter?") before step 2 and a key `impact` set to that answer.

## 2. Log a decision

1. **Ask for Input**: Text, prompt "What did you decide?"
2. **Ask for Input**: Text, prompt "Why?" (optional; skip it for a quicker Shortcut)
3. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/decisions`, method POST, the header, JSON body with `title` = the first answer and `why` = the second.
4. The error check, confirming with "Decision logged".

The look-back day is 90 days out. For another gap, add a key `reviewInDays` (Number, 1 to 730).

## 3. Talked to someone

1. **Ask for Input**: Text, prompt "Who did you talk to?"
2. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/people/talked`, method POST, the header, JSON body with `name` = **Provided Input**.
3. The error check, confirming with "Noted".

A first name is enough when it fits one person in People. If it fits two, nothing changes and the error says to use the full name. Someone not in People yet has to be added on the People page first.

## 4. What's on today

1. **Get Contents of URL**: `https://YOUR-LIFEHUB/api/v1/today`, method GET, the header. No body.
2. **Get Dictionary Value**: get the value for `summary` in **Contents of URL**.
3. **If** **Dictionary Value** **has any value**: **Speak Text** **Dictionary Value**. **Otherwise**: **Speak Text** "LifeHub didn't answer. Check the token."

Siri reads the same things as Today's Also today card, or "Nothing else today."

## Apple Health for the check-in

A fifth Shortcut sends last night's sleep and today's exercise minutes from Apple Health to the check-in. It has its own page: [Apple Health for the daily check-in](apple-health.md).

## Checking them

Run each Shortcut once from the Shortcuts app, then by Siri. [Phone check](phone-check.md) section 6 lists what to expect.
