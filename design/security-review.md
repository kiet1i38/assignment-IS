# Phase 5.1 — Security review

The applicable implementation was reviewed after the isolated full run from [Phase 4.5](../evidence/test-summary.txt). The review followed cookie authentication through session lookup, role checks, scoped queries and mutation transactions. It also checked form allowlists, encoded output, runtime database privileges and audit transaction boundaries.

| Finding | Verified behavior | Required correction |
| --- | --- | --- |
| SR01 · Missing audit for an authentication challenge | A grade write without a session returned 401 before the MVC result filter. Its server request ID had no corresponding grade-denial event. The grade was unchanged. | Record one safe denial for a matched grade endpoint on the authentication challenge path. |
| SR02 · Role selection resumed after a new grant | An existing session lost grade access when its active role was removed. After the grant returned, the same session obtained the role again without selection. | Clear the affected session selections in the role-removal transaction. Retain sign-out and selection of other current roles. |

The findings were reproduced with synthetic accounts on local PostgreSQL. The fixes were committed in Phase 5.3. The final regression exercises both cases and records the results for T20 and T36 in [the test summary](../evidence/test-summary.txt). Team cross-review remains pending.
