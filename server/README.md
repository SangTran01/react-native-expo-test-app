# Commute Alerts server

The code still uses the app's first name, Commute Guardian.

Reads the TTC alert feed every minute, records when each alert opens, changes and clears, stores the commutes people save in the app, reports problems on their lines, sends notifications about them, and plans trips. Requires the .NET 10 SDK.

Run these from `server/`:

```
dotnet run --project src/CommuteGuardian.Api --launch-profile http
dotnet test
```

| Address | Returns |
|---|---|
| http://localhost:5205/health | When the feed was last read, and last failed |
| http://localhost:5205/api/alerts | Current alerts. Add `?route=1` for one line, or `?includeCleared=true` for past ones |
| http://localhost:5205/api/alerts/1/changes | History of one alert |

### Commutes

| Request | Does |
|---|---|
| `GET /api/lines` | Lists the lines a commute can use |
| `GET /api/commutes` | Lists this device's commutes |
| `POST /api/commutes` | Saves a commute |
| `PUT /api/commutes/{id}` | Replaces a commute, including turning it on or off |
| `PUT /api/commutes/{id}/departure` | Says that someone left for the trip about now. Send `{ "arriveAt": "08:45", "leftAt": "2027-01-11T13:04:00Z" }`, with `null` for what isn't known |
| `DELETE /api/commutes/{id}/departure` | Takes that back |
| `DELETE /api/commutes/{id}` | Deletes a commute |
| `GET /api/commutes/{id}/report` | Gives the current state of each line: `ok`, `problem` or `unavailable` |

There are no accounts. Every request here and in the next two sections needs `Authorization: Bearer <secret>`, where the secret is at least 32 random bytes that the device creates once and keeps. Only a hash is stored, so a lost secret can't be recovered.

```json
{ "name": "To work", "lines": [{ "id": "ttc-510", "direction": "northbound", "stopIds": ["7349", "14816"] }, { "id": "ttc-2", "direction": null }], "days": [1, 2, 3, 4, 5], "leaveFrom": "07:45", "leaveUntil": "08:15", "enabled": true }
```

Two optional fields say when to leave:

- `remindMinutes`: how long before leaving to send a reminder, from 1 to 20. Leave it out to hear only about problems.
- `arrival`: for a trip planned to arrive on time, as returned by `/api/routes/search`. It holds how long the walk to the first stop, the first ride and the rest of the trip take, but not where the trip starts. `leaveFrom` is then the usual time to leave.

From 30 minutes before that time until `arriveBy`, the report's `leave` says when to leave today. If the trip starts on a streetcar or bus, it uses the TTC's live times: the last vehicle that arrives at least 3 minutes early, reached with 2 minutes to spare at the stop. GO works the same way, but starts from the day's timetable, so cancelled trains and holidays count even before there are live times. If a train is late, people are told to be there early enough for it to make up 5 minutes. Without live times, it is the usual time. If the trip changes to a GO train that people can no longer catch, it is the last time to leave for the next one: as long before that train as planned at first, and by live times once those reach far enough. A train missed by less than 3 minutes is still worth a try, so then it stays the next vehicle, and `late.tightAt` says which train that is. The subway's live times aren't used, because they proved less reliable and trains come often.

If the trip changes to GO later, the server works out which train can be reached, because missing one can cost half an hour. For that, each GO line has a `ride` from `/api/routes/search`: how long after leaving the planned train departs, how long people wait for it, and how long the ride takes.

If it would end after `arriveBy`, `late` says why: `pastUsualTime`, `gap`, `slowRide` or `missedConnection`. `allowsForProblems` is true if there are problems, but the time already allows for all of them: delays and cancelled trains on the first line, and a planned GO train that is only late.

During the same time, and until the trip ends, the report's `arrivals` lists the next three streetcars or buses at the first stop, whether or not the trip has an `arrival`. Before that, `isTooEarly` is true. It is `null` if the trip starts on the subway or an LRT line, or without `stopIds`. For GO, `trains` compares them with the timetable and includes cancelled ones. Vehicles that turn off the route or turn back before the stop to get off at are left out.

A `null` direction means both, and leaving out `stopIds` watches the whole line. `from`, `to` and `via` name the stops to get on and off at and those in between, only to show them. Lines that aren't in `/api/lines`, such as buses, also need a `name`. Days run from 1 (Monday) to 7 (Sunday). Times are Toronto local time.

### Trips

| Request | Does |
|---|---|
| `POST /api/places/search` | Finds places near Toronto. Send `{ "text": "high park" }` |
| `POST /api/routes/search` | Suggests routes. Send `{ "from": { "lat": 43.653, "lon": -79.398 }, "to": { "lat": 43.654, "lon": -79.467 }, "leaveAt": "07:45" }`, or `arriveBy` instead of `leaveAt` |

Addresses are tidied before the search, because Transitous finds few with abbreviations or a postal code. Searches are passed to [Transitous](https://transitous.org/api/) and never stored or logged. Its rules ask for a way to contact whoever runs the server, so `Transitous:Contact` in [appsettings.json](src/CommuteGuardian.Api/appsettings.json) is sent with each search. Change it if you run your own copy.

### Notifications

| Request | Does |
|---|---|
| `GET /api/notifications` | Lists what this device was sent in the last 30 days, with what the TTC or GO said about each problem, or what their live times showed, and when it cleared |
| `GET /api/push-token` | Tells the device whether they are on |
| `PUT /api/push-token` | Turns notifications on. Send `{ "token": "ExponentPushToken[...]" }` |
| `DELETE /api/push-token` | Turns them off |
| `POST /api/commutes/{id}/demo` | Starts a made-up delay on a commute, in place of any that is running. Returns each step, with the report to show from `afterSeconds` on. If notifications are on, sends them at the same times. Nothing is kept |
| `DELETE /api/demo` | Stops sending them |

After each read of the alerts, the server looks at commutes that are under way or start within 30 minutes. One with an `arrival` is under way until `arriveBy`, and its first line no longer counts once only `restMinutes` are left. Others end at `leaveUntil`. It sends a notification if a problem has lasted 2 minutes and is new, or has got worse, since the last one for that trip. A commute with `remindMinutes` also gets one reminder per trip, which mentions any problems, and another notification whenever live times move the time to leave by 2 minutes or more, or the arrival by 10 minutes or more, before then. If that time passes, people get one more notification with the next time to leave, but only if they would then arrive at least 10 minutes late. Nothing about leaving is sent once they said they left with `PUT /api/commutes/{id}/departure`, and the trip then lasts until the `arriveAt` sent with it, if that is later than `arriveBy`. From then on, the server follows the first vehicle due after people get to the stop. It sends a notification if that comes 5 minutes later than they were told, or if they should arrive 10 minutes later or earlier. Once that vehicle has come, they are most likely on it. The report's `onTheWay` gives the same times. Changing `leaveFrom` makes it a new trip, so a reminder and warnings can be sent for it too. Reminders are sent even if the alerts can't be read, and then say so. Notifications go through [Expo's push service](https://docs.expo.dev/push-notifications/sending-notifications/). If enhanced push security is turned on for the Expo account, set `ExpoPush__AccessToken` on the host. Never commit it.

### Database

Data is stored in `src/CommuteGuardian.Api/commute-guardian.db`, which is not committed. Delete the file to start again.

After changing the data model, add a migration. It is applied the next time the server starts.

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/CommuteGuardian.Api --output-dir Data/Migrations
```

## Hosting on Railway

Railway builds the [Dockerfile](Dockerfile) from GitHub and redeploys on every push to `main`. The service needs these settings:

| Setting | Value |
|---|---|
| Root directory | `/server` |
| Volume mount path | `/data` |
| Public domain target port | `8080` |
| Variable `GoTransit__ApiKey` | The key for GO, below |

### GO Transit

GO needs a free key from [Metrolinx](https://api.openmetrolinx.com/OpenDataAPI/). Set it as `GoTransit__ApiKey` on the host, or for local development with `dotnet user-secrets`. Never commit it. GO expects it in the URL, so requests to GO are never logged. Without a key everything else works, GO lines show no live data, and `go` is `null` in `/health`.

Each minute the server records GO's notices, cancelled trips, and trains at least 5 minutes late. Most notices are about elevators, moved bus stops and coming changes, so they are recorded with the effect `Information` and nobody is told about them. A single train that is late or cancelled matters only to commutes planned with it.

Run a single instance, because SQLite and the alert recorder both assume there is only one.
