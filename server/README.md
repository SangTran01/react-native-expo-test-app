# Commute Guardian server

Reads the TTC alert feed every minute and records when each alert opens, changes and clears. Requires the .NET 10 SDK.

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

Data is stored in `src/CommuteGuardian.Api/commute-guardian.db`, which is not committed. Delete the file to start again.

After changing the data model, add a migration. It is applied the next time the server starts.

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/CommuteGuardian.Api --output-dir Data/Migrations
```
