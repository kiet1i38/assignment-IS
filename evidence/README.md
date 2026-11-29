# Submission evidence

The application was verified on synthetic data. See [the full test summary](test-summary.txt) for the tested commit and all 48 results. The [input fingerprints](verified-inputs.sha256) identify the application and verification files for that run. The [clean clone log](phase-6.1-clean-clone.txt) records a second run from GitHub.

| Required group | Evidence | Observation |
| --- | --- | --- |
| Accounts and roles | [Accounts](01-accounts-and-roles.png) | Administrator account management and the five role options |
| Allowed operation | [Grade view](02-authorized-grade-access.png) | Student opens a grade in an enrolled course |
| Rejected operation | [Grade denial](03-grade-access-denied.png) | Administrator without a separate academic role receives HTTP 403 |
| Password hashes | [Redacted inspection](04-password-hashes-redacted.png) | PostgreSQL query projection shows framework hash prefix and length |
| Audit entries | [Audit log](05-audit-events.png) | Auditor filters real grade-denial events |
| Security tests | [Results](06-security-test-results.png) | Rendered extract of the committed full-suite results |

The hash and test screenshots present actual diagnostic output. The other screenshots come from the local app. The run commands and full evidence remain available as repeatable text and source.
