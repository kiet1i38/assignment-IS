# University Records System

University Records is an ASP.NET Core MVC application backed by EF Core and PostgreSQL. The [technical design](design/G0.md) describes its threat model, access controls and test schedule.

## Local development

Install the .NET SDK specified in [global.json](global.json) and Docker Compose. Copy `.env.example` to `.env` and fill its three password fields with different local-only values. Start PostgreSQL and restore the pinned dependencies from the repository root.

```text
docker compose up -d --wait db
dotnet tool restore
dotnet restore source/UniversityRecords --locked-mode
dotnet run --project source/UniversityRecords --no-restore --no-launch-profile -- --urls http://127.0.0.1:5186
```

Open `http://127.0.0.1:5186/`. The `/health` endpoint checks HTTP availability. Phase 3.2 adds schema application and synthetic fixtures. Database files, test commands and demo sign-in instructions will be completed with the applicable feature milestones.
