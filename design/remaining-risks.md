# Phase 5.2 — Remaining risks

| Description | Likelihood | Impact | Risk | Recommended improvement | Implemented |
| --- | --- | --- | --- | --- | --- |
| A password is the sole sign-in factor. The authentication test shows valid credentials suffice for a session. | Medium | High | High | Add MFA with a reviewed recovery process. | No |
| Application data is read through one shared runtime database identity. The role grants and T22 constrain writes. Per-student and per-course row filtering is enforced in application queries. | Low to medium | High | Medium to high | Evaluate narrower database principals or PostgreSQL row-level security and verify pooled identity context. | No |
| The migration owner can change audit schema. T31 uses this capability to demonstrate atomic rollback. | Low | High | Medium | Send signed checkpoints to an independent audit store with separation of operators. | No |
| The local demonstration uses a single-node request limiter and a localhost HTTP listener. The project does not establish a production deployment baseline. | Low locally, higher if exposed | High | Medium | Configure TLS, secure cookies, a production secret store and distributed rate limiting before a deployment. | No |

Likelihood and impact are qualitative estimates for the current design. The review findings SR01 and SR02 were fixed and rerun, as recorded in the [security review](security-review.md) and [final regression summary](../evidence/test-summary.txt).
