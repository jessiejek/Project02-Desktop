# Clinic Node desktop (read this first)

Before doing anything, read `docs/handoff/00-START-HERE.md` (state, rules, Windows crash patterns, release steps).
Longer docs: `docs/handoff/1-SYSTEM-OVERVIEW.md`, `2-OPERATIONS-RUNBOOK.md`, `5-TODO-AND-RISKS.md`.

Non-negotiables: never tag/deploy without the owner saying "ship"; batch work into one release; the owner types all passwords; say where a UI control goes and build exactly that; wrap new code in `//JJQR - AI (date) - why` ... `//JJQR - END`; on Windows check every redraw for a reused control that still has an old parent.

## Testing rule (owner, 2 Dec 2026) - MANDATORY
- Run ONLY the tests that the code change affects (use a filter). If no test is affected, run none and say so in one line.
- Do NOT re-run tests that already passed on the same code. Do NOT re-run old failing tests for comparison.
- Full suites: only before a release, and only if they have not already passed on that code.
- Report test results in one line. Do not burn the owner's tokens.
