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
| `DELETE /api/commutes/{id}` | Deletes a commute |
| `GET /api/commutes/{id}/report` | Gives the current state of each line: `ok`, `problem` or `unavailable` |

There are no accounts. Every request here and in the next two sections needs `Authorization: Bearer <secret>`, where the secret is at least 32 random bytes that the device creates once and keeps. Only a hash is stored, so a lost secret can't be recovered.

```json
{ "name": "To work", "lines": [{ "id": "ttc-510", "direction": "northbound", "stopIds": ["7349", "14816"] }, { "id": "ttc-2", "direction": null }], "days": [1, 2, 3, 4, 5], "leaveFrom": "07:45", "leaveUntil": "08:15", "enabled": true }
```

A `null` direction means both, and leaving out `stopIds` watches the whole line. Lines that aren't in `/api/lines`, such as buses, also need a `name`. Days run from 1 (Monday) to 7 (Sunday). Times are Toronto local time.

### Trips

| Request | Does |
|---|---|
| `POST /api/places/search` | Finds places near Toronto. Send `{ "text": "high park" }` |
| `POST /api/routes/search` | Suggests routes. Send `{ "from": { "lat": 43.653, "lon": -79.398 }, "to": { "lat": 43.654, "lon": -79.467 }, "leaveAt": "07:45" }` |

Searches are passed to [Transitous](https://transitous.org/api/) and never stored or logged. Its rules ask for a way to contact whoever runs the server, so `Transitous:Contact` in [appsettings.json](src/CommuteGuardian.Api/appsettings.json) is sent with each search. Change it if you run your own copy.

### Notifications

| Request | Does |
|---|---|
| `GET /api/push-token` | Tells the device whether they are on |
| `PUT /api/push-token` | Turns notifications on. Send `{ "token": "ExponentPushToken[...]" }` |
| `DELETE /api/push-token` | Turns them off |
| `POST /api/push-token/test` | Sends a test notification |

After each read of the feed, the server looks at commutes that are under way or start within 30 minutes. It sends a notification if a problem has lasted 2 minutes and is new, or has got worse, since the last one for that trip. Notifications go through [Expo's push service](https://docs.expo.dev/push-notifications/sending-notifications/). If enhanced push security is turned on for the Expo account, set `ExpoPush__AccessToken` on the host. Never commit it.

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

Run a single instance, because SQLite and the alert recorder both assume there is only one.
