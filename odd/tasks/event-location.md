# Precise event location
Objective: manual event map selection, location display and external navigation; preserve .NET 8 and existing events.
Branch: feat/event-location; delivery: auto-chain (feature-branch-chain, explicitly selected); runners: MSTest/.NET 8, Node built-in tests, solution build.

## Specs

- S1 — Original need: "Ahora mismo la direccion del evento se escribe pero esto puede generar confusion entre los logisticos para llegar o ubicar el sitio al que deben de llegar a trabajar, por eso quiero ver la viabilidada para usar la herramienta https://github.com/Leaflet/Leaflet este proyecto. La idea es que se pueda elegir la ubicacion dandole clic en el mapa o introdugiendo la ubicacion del evento."
- S2 — Priority: "Lo principal es que se pueda mostrar al usuario la ubicacion del sitio a donde tiene que llegar. Explicame que es o que son los proveedores de busqueda segun trafico, cobertura y presupuesto."
- S3 — Accepted implementation proposal: "Empezar por selección manual del punto + visualización + “Cómo llegar”." Authorization: "Perfacto, empieza con la implementacion o hay algo que revisar antes de empezar?"
- S4 — Project constraint: "Como este proyecto utiliza .NET 8, establece que el agente respete las versiones del proyecto y no introduzca características incompatibles."

Implementation assumptions accepted through the immediately preceding proposal: preserve the written address (`Place`); optional latitude/longitude for existing events; no address geocoding in this increment; Google Maps navigation uses the confirmed coordinates. Do not request device geolocation automatically. Follow existing Spanish UI conventions. Map-provider default is standard OpenStreetMap tiles for modest interactive usage, with visible attribution, configurable provider settings, no bulk/offline prefetch and documented best-effort limitations. This is not authorization to deploy, apply a migration to an existing database, subscribe to a paid provider or publish.

Checks: public create/update/read round-trips for coordinates and legacy address-only events; reject incomplete, nonfinite or out-of-range coordinate pairs without changing the saved event; preserve existing event behavior; marker selection and display plus exact invariant-culture navigation destination; frontend lifecycle/error fallback; build and relevant test suite. Browser verification where an available local runner permits it; disclose missing proof.

## Tasks

- T1 [S1,S4] Persist and validate optional event coordinates with migration, public API regression tests and docs — route: bounded writer (context backstop); status: done; commit: pending work-unit commit.
- T2 [S1-S4] Integrate Leaflet manual selection, logistical display and Google Maps navigation with focused tests and docs — route: bounded writer after T1 (context backstop; dependent behavior, not parallel); status: in_progress; commit: pending.
- T3 [S1-S4] Functional checks, independent verification for new third-party frontend dependency, native review if due, work-unit commits and final evidence — route: parent plus independent verifier; status: pending; commit: pending.

## Log

L1 — Original request: "Ahora mismo la direccion del evento se escribe pero esto puede generar confusion entre los logisticos para llegar o ubicar el sitio al que deben de llegar a trabajar, por eso quiero ver la viabilidada para usar la herramienta https://github.com/Leaflet/Leaflet este proyecto. La idea es que se pueda elegir la ubicacion dandole clic en el mapa o introdugiendo la ubicacion del evento."
L2 — Priority: "Lo principal es que se pueda mostrar al usuario la ubicacion del sitio a donde tiene que llegar. Explicame que es o que son los proveedores de busqueda segun trafico, cobertura y presupuesto."
L3 — Navigation clarification: "El como llegar que le mostraria al usuario?"
L4 — Implementation authorization: "Perfacto, empieza con la implementacion o hay algo que revisar antes de empezar?"
L5 — Baseline: 66ec436d9736f52a9a6ba0a4cdf4d490865bd26c on docs/readme-english. Unrelated existing changes: .gitignore; untracked .pi/, AGENTS.md, odd/evidence/, odd/tasks/documentation-english.md, odd/tasks/workgroup-capacity.md. Preserve all. SDK 9.0.306, Node 24.12.0, global dotnet-ef 7.0.11 (do not use it to regenerate EF9 model or update global tools). Four application projects target net8.0. RDD is on globally. No live database migration authorized.
L6 — Task classified large because the map workflow, backwards-compatible data rollout and separate verification require durable intent beyond the diff. Forecast: approximately 450–650 authored changed lines excluding generated EF metadata and vendored Leaflet; user selected feature-branch-chain before implementation; no push/PR/merge authorized. Risk: item 5 (new Leaflet frontend dependency); optional additive validated coordinate storage is not permission to rewrite data.
L7 — Worker preparation stopped before edits or tests: capacity migration test compares historical target to current runtime model. User selected `approve` for the additional allowed path `Logistico_WebAPI/LogisticoWebAPI.Test/WorkGroupCapacityMigrationTests.cs`: retain capacity SQL checks and snapshot/runtime comparison; remove only historical-target/current-runtime equivalence. All children confirmed completed before continuation.
L8 — T1 verified: writer RED 31 failed/14 passed, GREEN 45/45; full suite 315/315 with zero skips. Parent repeated focused tests: exit 0, 45/45 (.NETCoreApp v8.0). Offline migration tests confirm two nullable float columns, matching metadata and unchanged capacity, no database connection. Assess over worktree returned unassessable/medium due unrelated untracked files; assess committed T1 at work-unit boundary next. Authored T1 approximately 490 lines including tests/docs (generated metadata excluded); cohesive API/migration behavior retained intact rather than splitting tests away.
