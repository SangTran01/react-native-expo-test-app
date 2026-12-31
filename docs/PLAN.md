# Commute Alerts: plan

An app that watches your TTC and GO commute and stays silent unless something is wrong, or it's time to leave and you asked for a reminder.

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
| Today | The answer for the next commute, then the status of each line, the weather and the commutes after it |
| Commutes | Saved commutes, each with an on/off switch and a way to edit it |
| Add or edit commute | Start, destination, when to arrive or leave, and a suggested route (or lines chosen by hand), then days, a reminder and a name |
| Alerts | What was sent in the last 30 days, why, and how each problem turned out |
| Settings | Notifications, a demo and the data credits. Opened with the gear at the top of each tab |

Every screen needs loading, empty, error and offline states.

## When to send an alert

Send one only if all of these are true:

1. The commute is on, runs today, and its departure window is open or starts within 30 minutes. A trip planned by when to arrive counts until then.
2. The problem affects one of its lines that is still ahead, in the direction travelled, and has been active for at least 2 minutes. If an alert doesn't name a direction, it counts for both. Closures and detours count only at stops the commute passes. Delays count anywhere on the line, because they spread.
3. It is a real disruption: no service, reduced service, significant delays or a detour. Surveys, elevator outages and long-running route changes don't count. On GO, a late or cancelled train counts only if the trip was planned with it.
4. This problem hasn't already been sent for this commute today, unless it got worse.

The times come from about 2,700 recorded subway and streetcar problems. Half of delays were over within 4 minutes, and only 7% of closures lasted an hour. For a 7:45 commute on Line 2, warning 30 minutes ahead instead of 60 meant alerts on 16 mornings out of about 101 instead of 21, without missing any of the 11 mornings when the problem was still there at 7:45.

Version one says "Line 1 is delayed, consider leaving early". It gives a number of minutes only if the feed does.

## When to leave

A commute can be planned by when to arrive. The timetable gives the usual time to leave, with 5 minutes to spare. Shortly before, the TTC's live streetcar and bus times adjust it.

From 30 minutes before any trip, Today also counts down to the next three streetcars or buses at the first stop. Some on the same route turn off or turn back early, so those that don't follow the planned stops are left out. Later lines show where to get on but no times, because the vehicles due now will be gone by then. Each line opens to list the stops in between. Commutes saved before these were kept need their route chosen again to show them.

The margins come from 25 minutes of predictions recorded on a weekday afternoon. Ten minutes ahead, the 510 was typically 1.1 minutes out, and within 3.1 minutes nine times in ten. About a fifth of Line 2's predictions disappeared before the train came, so the subway uses the timetable. Rush hour still needs checking.

Changing the arrival time of a saved commute moves the time to leave by the same amount, because the start isn't stored and so the trip can't be looked up again. Choosing the route again checks the timetable.

The app never invents how long a delay will last. If there is a problem, the reminder says to consider leaving early instead of giving a time. A delay to the first streetcar or bus is the exception, because its live times already allow for that.

GO trains can be an hour apart, so for them the app remembers which one a trip was planned with. If a trip changes from the TTC to GO, the time to leave is the last one that still catches a train that arrives on time. A planned train that is late is no reason to leave early, and the app says so. Late trains can catch up: in 25 minutes recorded on December 31, trains running 3 minutes late made up more than 2 of them. So the time to leave allows for a late train making up 5 minutes. Few trains were late that day, so this needs checking on a normal weekday.

Once the last useful train can't be caught, the app looks at the next one, and gives the last time to leave for that instead of having people wait at the station. A train missed by less than 3 minutes doesn't count as missed yet, because predictions are often that far out. A small delay on the way gets a calmer colour than a cancellation, and says when the train should arrive.

After the reminder, the server keeps checking until it's time to leave. If the time moves by at least 2 minutes and that lasts for two checks, it sends the new one. Replaying 40 minutes of rush-hour predictions for the 510, that cut the average wait at the stop from 4.2 to 3.6 minutes, with an update on half of the trips. Reacting faster sent twice as many and helped no more. It was a holiday week, so this needs repeating. A trip that would end at least 10 minutes earlier or later than it last said is news too.

If a trip would be late, Today says why: it's past the usual time to leave, there is a gap, or the first ride is slow. Someone can say they've left, because the app doesn't follow their location. Until they do, Today keeps giving the next time to leave. Most people won't say so every day, so after the time to leave has passed they get only one more notification, and only if missing it makes them at least 10 minutes late.

After someone says they've left, the app follows the first streetcar, bus or train due after they get to the stop. If it comes much later, or they will miss their GO train, it says so with the new arrival time. Once it has come, the app takes it that they are on it. This doesn't work for the subway, which has no live times here.

For demos, a button in Settings plays a made-up delay on the next commute, with a random cause that suits the line. Today shows it while its notifications arrive: a reminder, a delay before leaving, a longer one at the stop, and then its end. It takes 3 minutes. The server writes the whole story when it starts, so that the app and the notifications always agree. Nothing of it is saved, and real notifications still come.

Today keeps showing a trip planned by when to arrive until that time, so that the transfers are at hand on the way. For other trips nobody knows how long they take, so Today moves on after the latest time to leave.

## Without a connection

The app shows the last commutes and alerts it loaded, and says so. A report on the lines is different, because an old "no problems" could hide a new one. After 5 minutes Today stops giving an answer and says it can't check. For an hour it still shows what each line was like, with the time. Changes need a connection.

## Data sources

| Source | Status |
|---|---|
| [TTC GTFS-Realtime](https://gtfsrt.ttc.ca/) | Working, no key. Open Government Licence – Toronto, credited in Settings. |
| [Transitous](https://transitous.org/api/) | Working, no key. Finds places and routes when a commute is added. Free for open-source, non-commercial apps, with no uptime guarantee. Credited on Add commute. |
| [GO API](https://api.openmetrolinx.com/OpenDataAPI/) | Working, needs a free key that stays on the server. Notices, cancellations, timetable and live times. Open Government Licence – Ontario – Metrolinx, credited in Settings. |
| [Open-Meteo](https://open-meteo.com/) | Reachable, no key. Confirm the terms before release. |

## Build order

- [x] **1. Record TTC alerts.** Log when each alert opens, changes and clears.
- [x] **2. Check the recordings.** Subway and streetcar delays appear. An alert's direction is only in its wording, and fewer than half name one.
- [x] **3. Commutes API.** Saves commutes for a device and reports the current state of each line.
- [x] **4. App screens.** Today, Commutes, and adding or editing a commute work, and commutes are saved on the server. Today shows live TTC status, and Add commute plans the trip from a start and a destination. Alerts lists what was sent. The last results are kept on the phone for when there is no connection.
- [x] **5. GO.** Records its alerts, shows live departures, and works out trips that mix GO and the TTC. Still to do: check its wording for real delays once some are recorded.
- [ ] **5a. Weather.**
- [x] **6. Push alerts.** The server decides what to send, and Settings turns notifications on. Checked on an iPhone with a real closure.
- [ ] **6a. Smart leave time.** Plans a trip by when to arrive, and reminds people when to leave. Still to do: check the live times at rush hour.
- [ ] **7. Release.** Host the server, then add an icon, dark mode and data credits.

## Open questions

- **What if the TTC renumbers its stops?** A saved commute keeps the stop IDs it was planned with, so closures could be missed until it is planned again. Commutes need checking when the TTC publishes a new timetable.
- **How do people keep their commutes on a new phone?** Each phone is identified by a random secret, so there are no accounts and nothing to restore from yet.

## Not in version one

Accounts, live directions, maps, alerts for MiWay and other agencies, widgets, Android release.
