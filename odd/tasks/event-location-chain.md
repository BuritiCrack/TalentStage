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
Replay commits: tracker `20377a5`, coordinates `bef926e`, map/search `7f260ea`, runtime fixes `35124e1`; PR numbers follow publication.
End: ordered child integration and required checks before final tracker integration.
One slicing pass preserves cohesive tests/docs; migration/vendor overages are disclosed in PRs.

## Evidence and gates
Manual evidence: user confirmed result marker and Google Maps without debugger.
Historical checks: parent JS 9/9; writer focused .NET 88/88.
Earlier full .NET 358/358 preceded the final JS-only return fix.
A previous full .NET run timed out without totals; a later clean final-chain Release run passed 358/358 tests (0 failures/skips).
Clean final-chain checks passed: JavaScript suite, Release build with CI analyzers (0 errors, 4 existing warnings), full .NET tests and diff check. GitHub CI is separate and pending.
Independent static inspection completed; independent full .NET proof remains incomplete.
Optional native review skipped by explicit candidate-only choice, not approval or global disable.
Required CI/independent checks remain applicable; no unavailable verifier/diagnostic replay.

## Publication and exclusions
Approved issue #7 exists with the authorized labels. Parent owns all Git/remote operations; no merge is authorized.
Use `status:approved`/`type:feature` for the issue and only `type:feature` for all PRs.
Tracker: Closes #7; children: Refs #7; close only on final integration.
Preserve original `feat/event-location`, worktree and unrelated edits; no rewrite/push of it.
Exclude translations, package/framework upgrades, CSP/permission changes and deployment.
