# Phase 2.2 — PostgreSQL model

| Relation | Key and required constraints |
| --- | --- |
| roles | role code is the primary key |
| users | UUID primary key, unique normalized username, supported password hash, enabled flag |
| user_roles | user and role foreign keys form the primary key |
| sessions | server-created UUID primary key, user FK, nullable selected role, absolute expiry |
| student_profiles | UUID primary key, unique user FK and student code, contact fields, version |
| courses | UUID primary key and unique course code |
| course_lecturers | course and lecturer user FKs form the primary key |
| enrollments | UUID primary key, unique student and course pair, status and version |
| grades | enrollment FK is the primary key, score from 0 to 10 with scale at most two, updated-by FK and version |
| audit_logs | UUID primary key, event fields, unique request, event type and occurrence |
| policy_guard | singleton row for serializing last-admin checks |

The actor joins an account to current role membership. A role switch replaces the session reference. The database stores identity, selected role and expiry. The protected cookie contains a session reference. Each request validates it against the database. Removing a role clears the selected role in affected sessions as part of the removal transaction. It is safe to remove expired or disabled-user sessions.

A student profile belongs to an account. Enrollment links a profile and a course. Lecturer assignment links a user and a course. Grade has one owner enrollment and retains the updating user as historical metadata. Role changes preserve audit actor references.

## Audit event identity

A server-generated request UUID identifies each application request. The unique key is `(request_id, event_type, occurrence)`, with all three fields required. Single-occurrence events use a fixed occurrence code. Role assignment uses the granted role code, allowing each distinct grant on account creation to be recorded once. Target, actor and reason remain event details. An unknown login can therefore be recorded once with a null actor and target. T37 verifies that boundary along with duplicate denial reporting and distinct per-role grants.

The account, role and grade services write success events in the same transaction as the change. Rejections roll back the use case first and append their event independently. Logout revokes the session before the audit write. An audit failure is surfaced safely.

## Database grants

The migration identity owns schema and grants. Runtime receives schema usage, reads needed by application queries, and writes only for supported operations. It receives audit INSERT and SELECT, membership DELETE, session DELETE and UPDATE of the session active-role column. It receives no academic DELETE or DDL privileges. Grant UPDATE on at least one allowed column of each row-locked table. Explicitly lock only that table when a query joins reference tables.

The shared runtime identity can access application tables. Application policies enforce student and course boundaries. Grade bounds, uniqueness, versioning and foreign keys provide database enforcement of relational invariants.

## Migration source

Use EF Core migrations to generate the submitted schema. Generate the supported password hashes with the application password hasher. Apply schema, seed, and grants using the migration identity. Boot the app with the separate runtime identity. Verify all grants and constraints on PostgreSQL during Phase 3.2.
