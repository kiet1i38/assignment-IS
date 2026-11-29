# Phase 1.1 — Scope and stack

The repository owner confirmed on 2026-11-29 that the instructor approved ASP.NET Core, EF Core and PostgreSQL.

| Decision | Baseline |
| --- | --- |
| Application | ASP.NET Core MVC with Razor views. A single process owns identity, academic records and audit. |
| Data | EF Core with Npgsql and PostgreSQL. Separate migration and application database roles. |
| Grade | Decimal, inclusive range 0 to 10, scale of at most two, and one row per enrollment. |
| Enrollment | Registrar creates enrollments and changes status. Withdrawal preserves history. Grade writes require an active enrollment. |
| Course setup | Seeded courses and lecturer assignments. |
| Account and role | An enabled account holds one active role per session. Resolve current membership on the server. Role selection and logout remain available to enabled accounts whose selected role has been revoked. |
| Publication | One verified commit and push per completed milestone. Use synthetic fixtures and redact execution evidence. |

The grade and enrollment rules are group decisions from the handoff. Record any instructor clarification before changing them.

## Team responsibilities

| Member | Primary ownership |
| --- | --- |
| A | Threat model and access-control design |
| B | Authentication, authorization and application |
| C | Database permissions, testing and audit |

Record each person's actual work and review at the time it occurs. The team reviews the complete submission.
