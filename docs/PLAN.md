# Commute Guardian: plan

An app that watches your TTC and GO commute and stays silent unless something is wrong.

Other apps already send alerts for a line. This one judges a whole commute (every line on it, plus the weather) on the days and at the times you travel, and gives one answer: leave as usual, or allow extra time.

## How it works

```
TTC, GO, weather  →  .NET server  →  Expo push service  →  phone
                         ↑
              saved commutes from the app
```

- **App** (repo root): Expo and React Native.
- **Server** (`server/`): ASP.NET Core with a background service and SQLite. It checks the feeds, matches problems to commutes and sends alerts. API keys stay here, never in the app.

## Screens

| Screen | Purpose |
|---|---|
| Today | The answer for the next commute, then the status of each line and the weather |
| Commutes | Saved commutes, each with an on/off switch |
| Add or edit commute | Name, lines, days, departure window, what to be alerted about |
| Alerts | What was sent and why |

Every screen needs loading, empty, error and offline states.

## When to send an alert

Send one only if all of these are true:

1. The commute is on, runs today, and its departure window is open or starts within 60 minutes.
2. The problem affects one of its lines and is active now.
3. It is a real disruption, not a survey, an elevator outage or a long-running route change.
4. This problem hasn't already been sent for this commute today, unless it got worse.

Version one says "Line 1 is delayed, consider leaving early". It gives a number of minutes only if the feed does.

## Data sources

| Source | Status |
|---|---|
| [TTC GTFS-Realtime](https://gtfsrt.ttc.ca/) | Working, no key. Confirm the licence and credit line before release. |
| [GO API](https://api.openmetrolinx.com/OpenDataAPI/) | Needs a key. Registration required. |
| [Open-Meteo](https://open-meteo.com/) | Reachable, no key. Confirm the terms before release. |

## Build order

- [x] **1. Record TTC alerts.** Log when each alert opens, changes and clears.
- [ ] **2. Check the recordings.** Cover several rush hours. Confirm that subway delays appear, and how they are worded, then settle rule 3 above.
- [ ] **3. Commutes API.** Saving commutes for a device is done. Still to do: return today's answer, and test the alert rules thoroughly.
- [ ] **4. App screens.** Today, Commutes and Add commute work in Expo Go with sample data. Still to do: connect them to the server, edit and delete commutes, and add Alerts.
- [ ] **5. Weather, then GO** once the key arrives.
- [ ] **6. Push alerts.** Join the Apple Developer Program and make a development build. Add a "simulate a delay" button for demos.
- [ ] **7. Release.** Host the server, then add an icon, dark mode and data credits.

## Open questions

- **Is the feed detailed enough?** If subway delays are missing or vague, trip updates from the same TTC site are the fallback.
- **Where will the server run?** It must be always on, with storage that survives restarts.
- **How do people keep their commutes on a new phone?** Each phone is identified by a random secret, so there are no accounts and nothing to restore from yet.

## Not in version one

Accounts, trip planning, maps, MiWay and other agencies, widgets, Android release.
