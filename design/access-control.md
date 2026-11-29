# Phase 2.1 — Access-control policy

Each decision uses one currently active role. Every unlisted operation is denied.

| Resource and operation | Student | Lecturer | Registrar | Security Auditor | System Administrator |
| --- | --- | --- | --- | --- | --- |
| Read student profile | Own | Assigned roster, limited fields | Allow | Deny | Deny |
| Edit student contact information | Own, contact fields only | Deny | Allow | Deny | Deny |
| Create or update student record | Deny | Deny | Allow | Deny | Deny |
| List student records | Deny | Deny | Allow, bounded summary | Deny | Deny |
| Read enrollments | Own | Assigned course rows | Allow | Deny | Deny |
| Create enrollment or change status | Deny | Deny | Allow | Deny | Deny |
| Delete enrollment or move its student/course | Deny | Deny | Deny | Deny | Deny |
| List or read courses | Own enrolled courses | Assigned courses | Allow | Deny | Deny |
| Read course roster | Deny | Assigned course | Allow | Deny | Deny |
| Manage course or lecturer assignment | Deny | Deny | Deny | Deny | Deny |
| Read grade | Own | Assigned course rows | Allow | Deny | Deny |
| Create or update grade | Deny | Assigned course, active enrollment | Deny | Deny | Deny |
| Delete grade | Deny | Deny | Deny | Deny | Deny |
| List accounts and role memberships | Deny | Deny | Deny | Safe policy metadata | Allow, no hashes |
| Create or disable account | Deny | Deny | Deny | Deny | Allow, protect self and last enabled admin |
| Grant or remove role | Deny | Deny | Deny | Deny | Allow, protect self and last enabled admin |
| Read audit events and access policy | Deny | Deny | Deny | Allow, bounded safe projections | Deny |
| Change or delete audit event | Deny | Deny | Deny | Deny | Deny |
| Select own current role or log out | Allow | Allow | Allow | Allow | Allow |

## Explanation

**Default deny.** The server authorizes the operation, the current actor and the resource on each protected request. A page can omit actions for usability while the server independently enforces the same policy. An authenticated action denied for its role receives 403. A scoped lookup outside the actor's visible records receives 404. Read responses expose only allowed fields. Failed writes preserve academic and account state.

**Least privilege.** Every page and operation receives its narrow DTO. The database runtime principal has only grants needed for the application. Migrations, fixture generation and grants use a separate principal. Runtime appends required events and reads safe audit fields through the Auditor service.

**Separation of duties.** Registrars manage enrollment and student records. Only a Lecturer may write grades. Auditors read audit and policy data. Administrators manage accounts and roles. Account management does not grant a role to the actor's own account, disable it, or remove the last enabled Administrator.

**Role conflicts and multiple roles.** Effective permissions follow the selected role instead of unioning all memberships. A user assigned Administrator and Lecturer may switch to Lecturer and act within an assigned course. The active-role check reads membership from the database. A revoked selection loses access and can return to role selection. Logout can invalidate an existing session even when it has no valid role.

**Ownership and course scope.** The application finds the Student profile through the actor's account ID. Lecturer reads apply assignment predicates to each enrollment or grade row. A student's membership in one visible class does not expose rows from other classes. Grade writes require an active enrollment in an assigned course. Registrar writes preserve enrollment history and keep course and student IDs immutable after creation.
