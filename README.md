# University Records System

A university records application with five roles, revocable server sessions, scoped academic data access and an append-only audit surface. The [design and threat model](design/G0.md) describe the controls. The [test matrix](tests/test-cases.csv) and [latest results](evidence/test-summary.txt) record the verified behavior.

## Run on localhost

Requires the .NET 10 SDK specified in [global.json](global.json), Docker Compose and PowerShell 7. Run the commands from the repository root. If the SDK is installed outside your PATH, pass its executable path to the PowerShell commands using `-Dotnet`.

```powershell
Copy-Item .env.example .env
```

Fill in the four password fields in `.env` with different local-only values using plain `NAME=value` syntax. For example, use four separate generated values. The demo password has a length of 12–256 characters. The database defaults to port 15432.

```powershell
docker compose up -d --wait db
dotnet tool restore
dotnet restore source/UniversityRecords --locked-mode
pwsh -File database/local.ps1 initialize
pwsh -File database/local.ps1 run
```

Open `http://127.0.0.1:5186/` and select Sign in. The health endpoint at `/health` checks the runtime connection to PostgreSQL.

| Synthetic account | Role |
| --- | --- |
| `studenta`, `studentb` | Student |
| `demo-student-a02` to `demo-student-a04` | Student in COURSE-A |
| `demo-student-b02` to `demo-student-b04` | Student in COURSE-B |
| `demo-student-a05`, `demo-student-a06` | Student in COURSE-A and COURSE-E (`a06` withdrawn from COURSE-E) |
| `demo-student-b05`, `demo-student-b06` | Student in COURSE-B (`b05` also in COURSE-D) |
| `demo-student-c01`, `demo-student-c02` | Student in COURSE-D (lecturerb) and COURSE-E (lecturera) |
| `lecturera`, `lecturerb` | Lecturer |
| `registrar` | Registrar |
| `auditor` | Security Auditor |
| `admina`, `adminb` | System Administrator |
| `multi` | Choose Lecturer or System Administrator |
| `disabled` | Disabled fixture |

All synthetic accounts use the password supplied as `URS_DEMO_PASSWORD` when the database was first initialized. The initializer generates an independent salt for each account. The application runs with the runtime database role. Re-running initialization reapplies grants while preserving existing records and passwords.

## Verify the system

Install Python and the pinned browser test requirements.

```text
python -m pip install -r tests/requirements.txt
python -m playwright install chromium
python tests/run.py --suite all
```

The test runner provisions a separate, disposable PostgreSQL database and binds the app to localhost. It exercises real HTTP requests, database privileges and transactions, and browser output encoding. The demo database stays separate. See the [verification guide](tests/README.md) for targeted suites.

## Database and local data

The EF migrations under `source/UniversityRecords/Data/Migrations` generate [schema.sql](database/schema.sql). The initialization command binds ASP.NET Core password hashes to the [seed SQL](database/seed-data.sql), then applies [runtime grants](database/grants.sql) with the migration role. Test and submission evidence uses synthetic data.

Stop the app with Ctrl+C. To shut down the local database and retain its volume, run `docker compose down`. See the [remaining risks](design/remaining-risks.md) for the scope of local verification.
