# Groups as operational areas of an event

The goal is to distribute people across work areas: entrance screening, perimeter, arena or stadium access, field, and audience seating. A group represents an area with a responsible coordinator and its members; it is not a shift schedule or an individual task.

Spanish error messages and example group names in this guide are preserved literals. The expression `ahora >= fin` is retained as the original cutoff notation (now >= end).

## Current rule

**A person has only one assignment per event**, as a coordinator or member. Exclusivity includes different roles and the same group: a member cannot become coordinator while retaining membership. This decision explicitly replaces the previous permission to belong to several groups in the same event.

- Members must have an Accepted application in the same event; coordinator reassignment also retains the persisted Coordinator role requirement. Group creation is reserved for persisted Admin/SuperAdmin users.
- Selectors exclude any membership or coordination assignment in the event; write routes revalidate even if the client submits a stale or manipulated selection.
- Persisted Admin/SuperAdmin users create and delete groups and manage name and coordinator. The assigned coordinator manages members, not group administration. Reassignment updates that permission immediately; it does not change global roles.
- A batch is validated in full before preparing inserts and uses a single SaveChanges: if one person is already assigned, nobody is added, even if another person is eligible.
- Assignments in other events do not block participation. The group's event does not change when editing.
- Incompatible historical assignments are not deleted. Keeping the current coordinator when editing remains allowed. Personal lookup preserves memberships for member users; for a persisted Coordinator, it returns only coordinated groups, not unrelated historical memberships. Results are not limited to the first group.
- On reaching `Event.EndDate`, interpreted as Colombian date/time (UTC−5) independently of `DateTimeKind`, individual additions, batches, and member removals are blocked for everyone, including Admin/SuperAdmin and the assigned coordinator. The server revalidates against its clock on every write (`ahora >= fin`), returns `409` with `El evento ya terminó. No se pueden modificar los integrantes del grupo.`, and prepares no changes. A missing event also blocks writes. Historical reading remains available; the GET adds `isReadOnly` and `eventEndDate`. The UI retains members and return navigation but not forms; it checks the cutoff in callbacks without timers and refreshes upon server rejection. Event or group creation/editing is not modified.
- Removing a member during an active event deletes only the link, never the person. A transfer requires removing the previous assignment first; there is no automatic cleanup, promotion, or transfer.

## Verification walkthrough

| Area | Selection and server-side protection |
|---|---|
| Creation | Only persisted Admin/SuperAdmin users can use `POST /api/workgroups/full`; `GET /api/workgroups/Coordinators/{eventId}` excludes assigned people and the POST revalidates the event assignment. |
| Deletion | `DELETE /api/workgroups/{id}` checks persisted Admin/SuperAdmin authorization before reusing generic deletion. A coordinator receives `403`, even for their own group. |
| Navigation | Index/Create are Admin/SuperAdmin routes; coordinators manage members through `/workgroups/mine` and return there. They do not access the administrative list through the return link. |
| Administration | `GET/PUT /api/workgroups/{id}/administration` retains the current coordinator and blocks new assignments of already-assigned people without changing the name or memberships upon rejection. |
| Members | `GET/POST /api/workgroups/{id}/members` and `POST .../batch` exclude memberships and coordination assignments in the event. An individual duplicate retains its `409` and previous message. |

For example: a member of Perímetro does not appear as a candidate for Entrada or as a new coordinator of Perímetro; they cannot be added with a direct POST either. The coordinator of Entrada does not appear in the event's other selectors. Both people can participate in another event if they meet its requirements. Perímetro and Entrada are literal example group names (Perimeter and Entrance).

Regression tests are in `WorkGroupMembersTests` (including `WorkGroupMembersHttpTests.cs` and `WorkGroupExclusivityTests.cs`) and `WorkGroupAdministrationTests`. They check public interfaces, messages, and observable state after rejections, mixed batches, other events, and editing without changing the historical coordinator. Execution results are delivered separately; this document does not claim independent or native review approval.

## Capacity persistence and coordination

`WorkGroup.Capacity` is a nullable integer. The new migration `20260720000000_AddWorkGroupCapacity` adds only `[Capacity] int NULL` to `WorkGroups`, with no DEFAULT, backfill, UPDATE, or historical cleanup; the snapshot and metadata reflect the same column. Positive-value validation is applied in the DTO/repository, not by making existing records mandatory. The available CLI is EF 7.0.11 versus runtime 9.0.6, and there is no isolated design-time factory: the migration and metadata were prepared statically, without starting Program/SeedDb. Verification uses `IMigrator.GenerateScript` between the previous group migration and this new one, alongside `IMigrationsModelDiffer`, with connections prohibited by an interceptor.

`WorkGroupCapacityLock` is the sole coordination boundary for additions and capacity changes: a SQL Server transaction, parameterized `UPDLOCK, HOLDLOCK` by group ID, reload of any already-tracked entity, reread, count, validation, and save before commit. A rejection or exception causes rollback when the transaction is disposed. It reuses EF's configured execution strategy without adding retries. No request acquires multiple group locks. InMemory has an explicit exception only for functional tests; other providers are rejected rather than simulating safety. Both PUT routes preserve the limit with null/omission, preventing older clients from erasing it.

**Before deployment:** review the additive SQL and have a verified SQL backup before requesting separate authorization to apply the migration. It has not been applied, and this change does not authorize applying it. Test simultaneous additions (individual/batch) and addition versus capacity reduction in an isolated SQL Server before claiming concurrency evidence. `Down` removes only the Capacity column, losing its values; this is not permission to roll back or execute the Down of the old migration that creates the tables.

## Limitations and out of scope

The new migration is limited to nullable capacity; there is no new person/event constraint. The existing index only guarantees uniqueness per group/person: prechecks do not guarantee exclusivity between simultaneous requests for different groups or roles. InMemory/HTTP tests do not prove translation, isolation, or concurrency in SQL Server; no live SQL was run. Visual browser verification remains separate.

Schedules, shifts, task scheduling, bulk reassignments, historical cleanup, and role changes are not implemented. Usage and error details: [members](workgroup-members.md) and [administration](workgroup-administration.md).
