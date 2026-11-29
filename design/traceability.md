# Phase 1.3 — Requirements and test scheduling review

The threat and DFD evidence belongs to requirements M01–M04. These are PDF traceability IDs. Test IDs refer to the fixed cases in [the test matrix](../tests/test-cases.csv).

The [test schedule](test-milestones.csv) records when each case has its required features, when the phase runs the complete case, and who owns the final run. The initial checkpoint includes T01–T20 and T21, T22, T23, T24 and T31. Its categories are six authentication, thirteen authorization, three input and three audit.

- The account milestone verifies T05, T16, T24, T27 and T39. Run T17, T23 and T36 at the integrated grade milestone after both account and grade features exist. Verify the allowed grade path before checking denial.
- T48 adds one isolated student with enrollments and grades in the assigned and unassigned courses. The T41 control keeps a separate student enrolled only in the unassigned course.
- T37 checks exact event counts per request. Include the unknown-account login attempt, repeated reporting of one denial and multiple distinct role grants on one account creation.
- The full review uses 48 cases. Each execution records actual outcome, status and matching evidence for the tested revision.

The technical trace review validated the identifiers, test prerequisites and counts. Record group review separately when a member confirms it.
