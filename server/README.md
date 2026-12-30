# Commute Guardian server

Reads the TTC alert feed every minute, records when each alert opens, changes and clears, stores the commutes people save in the app, and reports problems on their lines. Requires the .NET 10 SDK.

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

There are no accounts. Every `/api/commutes` request needs `Authorization: Bearer <secret>`, where the secret is at least 32 random bytes that the device creates once and keeps. Only a hash is stored, so a lost secret can't be recovered.

```json
{ "name": "To work", "lines": [{ "id": "ttc-510", "direction": "northbound" }, { "id": "ttc-2", "direction": null }], "days": [1, 2, 3, 4, 5], "leaveFrom": "07:45", "leaveUntil": "08:15", "enabled": true }
```

A `null` direction means both. Days run from 1 (Monday) to 7 (Sunday). Times are Toronto local time.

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
