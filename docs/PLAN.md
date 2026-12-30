# Commute Alerts: plan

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
| Add or edit commute | Start, destination and a suggested route (or lines chosen by hand), then days, departure window and name |
| Alerts | What was sent and why |

Every screen needs loading, empty, error and offline states.

## When to send an alert

Send one only if all of these are true:

1. The commute is on, runs today, and its departure window is open or starts within 30 minutes.
2. The problem affects one of its lines, in the direction travelled, and has been active for at least 2 minutes. If an alert doesn't name a direction, it counts for both. Closures and detours count only at stops the commute passes. Delays count anywhere on the line, because they spread.
3. It is a real disruption: no service, reduced service, significant delays or a detour. Surveys, elevator outages and long-running route changes don't count.
4. This problem hasn't already been sent for this commute today, unless it got worse.

The times come from about 2,700 recorded subway and streetcar problems. Half of delays were over within 4 minutes, and only 7% of closures lasted an hour. For a 7:45 commute on Line 2, warning 30 minutes ahead instead of 60 meant alerts on 16 mornings out of about 101 instead of 21, without missing any of the 11 mornings when the problem was still there at 7:45.

Version one says "Line 1 is delayed, consider leaving early". It gives a number of minutes only if the feed does.

## Data sources

| Source | Status |
|---|---|
| [TTC GTFS-Realtime](https://gtfsrt.ttc.ca/) | Working, no key. Open Government Licence – Toronto, credited on Today. |
| [Transitous](https://transitous.org/api/) | Working, no key. Finds places and routes when a commute is added. Free for open-source, non-commercial apps, with no uptime guarantee. Credited on Add commute. |
| [GO API](https://api.openmetrolinx.com/OpenDataAPI/) | Needs a key. Registration required. |
| [Open-Meteo](https://open-meteo.com/) | Reachable, no key. Confirm the terms before release. |

## Build order

- [x] **1. Record TTC alerts.** Log when each alert opens, changes and clears.
- [x] **2. Check the recordings.** Subway and streetcar delays appear. An alert's direction is only in its wording, and fewer than half name one.
- [x] **3. Commutes API.** Saves commutes for a device and reports the current state of each line.
- [ ] **4. App screens.** Today, Commutes and Add commute work, and commutes are saved on the server. Today shows live TTC status, and Add commute plans the trip from a start and a destination. Still to do: edit a commute, keep the last results for offline use, and add Alerts.
- [ ] **5. Weather, then GO** once the key arrives.
- [ ] **6. Push alerts.** The server decides what to send, and the Commutes screen turns notifications on and sends a test. Still to do: make a development build and check them on a phone.
- [ ] **7. Release.** Host the server, then add an icon, dark mode and data credits.

## Open questions

- **What if the TTC renumbers its stops?** A saved commute keeps the stop IDs it was planned with, so closures could be missed until it is planned again. Commutes need checking when the TTC publishes a new timetable.
- **How do people keep their commutes on a new phone?** Each phone is identified by a random secret, so there are no accounts and nothing to restore from yet.

## Not in version one

Accounts, live directions, maps, alerts for MiWay and other agencies, widgets, Android release.
