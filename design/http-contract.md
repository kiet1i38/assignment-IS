# Phase 2.3 — HTTP and service contract

| Method and path | Role or session | Input and operation |
| --- | --- | --- |
| GET and POST /login | Public | Render form or validate username and password |
| GET and POST /auth/role | Enabled session | List current roles or select one current role |
| POST /logout | Existing session | Revoke it and clear the cookie |
| GET /dashboard | Active role | Role-specific links |
| GET /courses | Student, Lecturer, Registrar | Bounded course list filtered by scope |
| GET /students | Registrar | Bounded student summary list |
| GET /students/{id} | Student, Lecturer, Registrar | Scoped profile, with limited fields for Lecturer |
| GET /students/{id}/enrollments | Student, Lecturer, Registrar | Scoped enrollment rows |
| GET /students/{id}/grades | Student, Lecturer, Registrar | Scoped grade rows |
| POST /students/{id}/contact | Student own profile, Registrar | Email, phone, address and version |
| POST /students | Registrar | User ID, student code, name and contact details |
| POST /students/{id}/update | Registrar | Name, contact details and version |
| GET /courses/{id}/roster | Lecturer assigned course, Registrar | Roster and permitted navigation |
| POST /enrollments | Registrar | Student and course IDs |
| POST /enrollments/{id}/status | Registrar | Active or withdrawn and version |
| POST /enrollments/{id}/grade/create | Lecturer assigned course | Score, with active enrollment and no current grade |
| POST /enrollments/{id}/grade/update | Lecturer assigned course | Score and version, with active enrollment |
| GET and POST /admin/users | System Administrator | List safe account metadata or create account with optional roles |
| POST /admin/users/{id}/disable | System Administrator | Disable account and revoke all its sessions |
| POST /admin/users/{id}/roles/add | System Administrator | Grant one fixed role |
| POST /admin/users/{id}/roles/remove | System Administrator | Revoke one fixed role |
| GET /audit/logs | Security Auditor | Bounded query with allowlisted filters |
| GET /audit/policy | Security Auditor | Policy and safe role metadata |

Global antiforgery validation covers unsafe requests. Controller inputs are allowlisted DTOs. Contact address permits ordinary plain text and is encoded in Razor. The grade parser validates decimal scale before submission to PostgreSQL. Protected HTML reads without a session lead to sign-in. Unsafe requests without an authorized session are denied. The HTTP result contract is 303 on completed form mutation, 400 for invalid input, 403 for denied role or antiforgery, 404 for outside-record scope, and 409 for version, duplicate or state conflicts. Failures carry a safe message and server request identifier.

The identity service owns accounts, memberships and sessions. Controllers pass only current session identity and requested operation to services. The academic service owns record-scoped queries and transactions. Use case projections contain only data authorized for the current role. The audit writer owns event identity and safe values. An Auditor route reads audit projections through that module.

## Revocation and write order

1. Account role and disable writes lock the singleton guard, then actor and target users in fixed ID order. They recheck active admin membership and preserve the last enabled Administrator.
2. Academic writes lock the actor user row and then recheck the enabled flag and active role. A grade write and a withdrawal take the same enrollment lock before checking state. Grade checks use the exact course assignment and the requested enrollment.
3. After successful checks, update business state and append audit before commit. For a denied grade write or foreign-record access, roll back before appending any required denial event.
4. Exercise both orders of grade versus role removal, disable and withdrawal in two independent PostgreSQL transactions. A completed revocation or withdrawal must prevent the later grade mutation. Record final DB state and audit from the tested revision.

Once the selected role loses membership, protected data routes deny the request. Role selection remains available to enabled users. Logout can clear a stale selection and delete the referenced session. Each login and role change issues a new session reference.
