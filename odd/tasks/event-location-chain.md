# Event location delivery chain

## Goal
Deliver precise event selection, display and directions without unrelated translations.
Issue: #7; target: `github.com/BuritiCrack/TalentStage`.
Strategy: `feature-branch-chain`; verified default branch: `main`.

## Boundaries and order
Tracker: `feat/event-location-chain` → `main`, DRAFT / NO-MERGE.
Its initial commit contains only `odd/tasks/event-location-chain.md`, no implementation.
Start: `origin/main` at `b33e5661a24179d6d00cae735d1240c812ac43ab`.
1. `feat/event-location-coordinates` → `feat/event-location-chain`: optional validated coordinates, additive migration, tests/docs; source `6f1a40f6089ce287d07bc0ec0c21325eb63e38bc`.
2. `feat/event-location-map` → `feat/event-location-coordinates`: Leaflet, explicit Nominatim search/cache/one-request-per-second limit, selection/directions, tests/docs; source `d6d5967d770fd8502e98cc932345be02addc5a4d`.
3. `feat/event-location-fixes` → `feat/event-location-map`: Place binding, original-error logging, .NET 8 JS-reference correction, tests/docs; source `ad898665e61b5c96e43a347b3bc57c19246eb156`.
Each unit depends on its predecessor; new cherry-pick hashes/PR numbers are pending.
End: ordered child integration and required checks before final tracker integration.
One slicing pass preserves cohesive tests/docs; migration/vendor overages are disclosed in PRs.

## Evidence and gates
Manual evidence: user confirmed result marker and Google Maps without debugger.
Historical checks: parent JS 9/9; writer focused .NET 88/88.
Earlier full .NET 358/358 preceded the final JS-only return fix.
Latest full .NET timed out at 120 seconds without totals; full proof remains pending.
Clean-branch functional checks: pending (not yet executed), not CI green.
Independent static inspection completed; independent full .NET proof remains incomplete.
Optional native review skipped by explicit candidate-only choice, not approval or global disable.
Required CI/independent checks remain applicable; no unavailable verifier/diagnostic replay.

## Publication and exclusions
Parent owns all Git/remote operations; create/approve the issue before publishing PRs.
Use `status:approved`/`type:feature` for the issue and only `type:feature` for all PRs.
Tracker: Closes #7; children: Refs #7; close only on final integration.
Preserve original `feat/event-location`, worktree and unrelated edits; no rewrite/push of it.
Exclude translations, package/framework upgrades, CSP/permission changes and deployment.
