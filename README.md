# University Records System

University Records is an ASP.NET Core MVC application backed by EF Core and PostgreSQL. See the [technical design](design/G0.md).

## Local development

Install the SDK specified in [global.json](global.json) and Docker Compose. Copy `.env.example` to `.env`, then fill its four password fields with different randomly generated, local-only values. Entries use plain `NAME=value` form. The demo password seeds synthetic accounts.

Run the following from the repository root with PowerShell.

```powershell
docker compose up -d --wait db
dotnet tool restore
dotnet restore source/UniversityRecords --locked-mode
pwsh -File database/local.ps1 initialize
pwsh -File database/local.ps1 run
```

Open `http://127.0.0.1:5186/`. The health route is `/health`. The app process uses the runtime database role. The initializer applies migrations, seed and runtime grants with the separate migration role. Re-running initialization preserves existing academic and account data.

EF Core migrations are the source of [schema.sql](database/schema.sql). The initializer binds independently salted password hashes to [seed-data.sql](database/seed-data.sql).
