# Submission evidence

The [test summary](test-summary.txt) records all 48 cases on the tested source commit. The suite ran on synthetic data with Docker PostgreSQL and Chromium under both C.UTF-8 and en_US.UTF-8. The [input manifest](verified-inputs.sha256) lists the SHA-256 of each tracked runtime and test input at that commit. The test matrix contains results generated after the run.

## Earlier screenshots and setup log

The screenshots below were captured before the current source commit. The [clean clone log](phase-6.1-clean-clone.txt) also records an earlier revision.

| Required group | Evidence | Observation |
| --- | --- | --- |
| Accounts and roles | [Accounts](01-accounts-and-roles.png) | Administrator account management and the five role options |
| Allowed operation | [Grade view](02-authorized-grade-access.png) | Student opens a grade in an enrolled course |
| Rejected operation | [Grade denial](03-grade-access-denied.png) | Administrator without a separate academic role receives HTTP 403 |
| Password hashes | [Redacted inspection](04-password-hashes-redacted.png) | PostgreSQL query projection shows framework hash prefix and length |
| Audit entries | [Audit log](05-audit-events.png) | Auditor filters real grade-denial events |
| Security tests | [Results](06-security-test-results.png) | Rendered extract of the committed full-suite results |

The hash and test screenshots present actual diagnostic output. The other screenshots come from the local app. The run commands and full evidence remain available as repeatable text and source.
