# Phase 1.2 — Threat model

The [system data-flow diagram](data-flow.svg) identifies the browser, application server, database and migration boundaries. The table maps Task 1 to requirement IDs M01–M04 and records verification planned for later milestones.

## Assets and actors

| Asset | Main protection goal |
| --- | --- |
| Credentials, hashes and session references | Confidentiality and replay resistance |
| Academic profiles and contact details | Confidentiality and field-level integrity |
| Enrollments, grades and role memberships | Integrity and scoped access |
| Security audit events | Integrity, availability and restricted read access |
| Database grants, migrations and evidence | Reproducibility and confidentiality of configuration |

The public login form and the five application roles enter through the browser boundary. Student, Lecturer, Registrar, Security Auditor and System Administrator have distinct privileges. A migration operator manages schema and grants through a separate database login. A request may carry untrusted path IDs, values, cookies and headers.

## Threats and controls

| ID | Threat | Impact | Planned control | Verification |
| --- | --- | --- | --- | --- |
| TH01 | Account compromise through credential theft or repeated guesses | Impersonation and exposure of records | Framework password hashing, generic login failure and bounded login attempts | T01–T05, T42 |
| TH02 | Privilege escalation through stale or client-supplied role selection | Unauthorized account or academic operations | Current membership lookup, one active role, explicit grant and administrative safeguards | T16, T23, T27, T36, T44 |
| TH03 | Insecure direct object references in record and list routes | Disclosure of foreign student data | Server-derived ownership and course predicates with scoped projections | T07, T41, T45–T48 |
| TH04 | SQL injection in untrusted input | Unauthorized query or data change | EF query expressions, parameter binding and least-privilege database roles | T18, T30 |
| TH05 | Cross-site scripting through persisted contact content | Script execution in another user's session | Razor HTML encoding and a restrictive content security policy | T19, T29 |
| TH06 | Unauthorized grade modification | Loss of academic integrity | Lecturer role, exact assignment, enabled actor, active enrollment, version check and transactional audit | T08, T10, T11, T13, T28, T44 |
| TH07 | Audit-log tampering | Loss of accountability | Insert-only audit mutation privileges, separate migration account and independently committed denial events | T20, T22, T31, T37 |
| TH08 | Credential or sensitive record leakage through pages, logs or Git | Exposure of secrets and student information | Safe DTOs, generic pages, local configuration and redacted evidence | T05, T25, T30, T37 |
| TH09 | Session fixation, replay or continued access after account disable | Reuse of withdrawn access | Rotate references on sign-in and role switch, revoke on logout or disable, check current enabled state | T04, T24, T26, T36 |
| TH10 | Cross-site request forgery on privileged forms | Unintended state change under a valid session | Antiforgery validation for unsafe methods and protected cookies | T25 |
| TH11 | Overposting or invalid input | Changes to immutable fields or invalid academic records | Form allowlists, server validation and relational constraints | T21, T28, T32, T43 |
| TH12 | Excessive database privileges or partial transactions | Broader disclosure, data loss or missing audit | Limited runtime grants and atomic grade, account and role mutation audit | T22, T30, T31, T44 |

These controls describe the design. The test IDs identify future evidence and do not signify execution.
