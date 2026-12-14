# Workgroup members

An event can have several operational groups, and each group retains a single coordinator. Each person can have only one assignment within the event, as a coordinator or member, never both. This rule replaces the previous permission to belong to several groups in the same event. Historical assignments are not deleted automatically. See [Design](workgroup-design.md).

Spanish UI labels, API error messages, JSON sample values, and original explanatory expressions in backticks are preserved literals in this guide. In particular, `ahora >= fin` means now >= end, and `integrantes actuales + nuevas personas únicas <= cupo` means current members + unique new people <= capacity.

## Personal lookup: My team

From **Mis postulaciones → Ver mi equipo**, on the event card, users open `/myteam/{EventId}`. The button appears only when a personal assignment for that event is confirmed; having an **Aceptada** application is not enough. `GET /api/myworkgroups` is queried once for all cards, without per-card queries. No assignment is inferred while loading; failures are reported without blocking applications or cancellation.

The authenticated view queries `GET /api/myworkgroups?eventId={EventId}` and displays only **event name, group name, and coordinator name**, plus the title and **Volver a Mis postulaciones** (`/myapplications`). It does not show members, private data, or editing or management controls, even for Coordinator/Admin/SuperAdmin. It does not query the members route. If multiple historical assignments are returned for the event, it displays all of them rather than arbitrarily choosing one. Without an assignment it displays an informational notice; on error it displays a notice and retains return navigation.

The lookup remains available after the event ends and grants no editing permissions. It reuses the API's personal scope: coordinated groups for a persisted Coordinator, memberships for members. It does not send `userId` or modify roles, permissions, or contracts. Global **Mis grupos de trabajo** access remains reserved for Coordinator in navigation and retains its existing management links.

## Management

The coordinator can also access management through **Mis grupos de trabajo → Gestionar integrantes**. Each coordinated group displays the **Sos coordinador** indicator and a link to the existing management screen. If their persisted role is Coordinator, only coordinated groups appear, even when historical memberships in other groups remain. All coordination assignments are shown, including when filtering by event; the first group is not arbitrarily chosen. Member users retain their personal membership list. **Mis postulaciones** retains its statuses, cancellation, and access to more events, and adds the personal lookup described above.

`GET /api/myworkgroups` preserves public group data and adds `canManageMembers` (default `false`), calculated using persisted identity and role: it indicates whether the person is the assigned coordinator. It is a hint for displaying access, not authorization; member routes retain their server-side checks.

The coordinator returns from management to **Mis grupos de trabajo** (`/workgroups/mine`), never to the event's administrative list. **Eventos → Grupos de trabajo**, creation, and editing are reserved for Admin/SuperAdmin. Administrators retain return navigation to the event's groups.

Through their respective entry points, an administrator (including the main administrator) or the group's assigned coordinator can:

- View current members.
- Choose people with an **Aceptada** application in the same event.
- Add one or several people to the group without duplicating membership.
- Remove members from the group without deleting people or their other memberships. To change groups, remove the link and add the person to the destination group.

The administrative list and its actions are hidden for non-administrators or when the current-user query fails, even when rendering the component directly. Personal management access appears only for the assigned coordinator. Coordinating another group grants no permission. The API rechecks identity, group, and acceptance when adding: manipulating the browser selection cannot bypass the rules. Candidates with any membership or coordination assignment in the same event are excluded, including the group's own coordinator; assignment in another event does not prevent participation. This rule is reevaluated on every query and write, so coordinator reassignment immediately affects authorization and eligibility. There are no automatic transfers, role promotions, or removals due to later changes.

After a confirmed addition or removal, the screen queries members and candidates again and clears the selection. While saving, it disables controls and prevents simultaneous submissions. A rejection displays the error; a `403` hides the form. If the response is lost or times out, the write is not repeated automatically: users are asked to refresh the page before trying again because the server may have processed it.

## Group capacity

Only persisted Admin/SuperAdmin users configure the **maximum member capacity**. The coordinator does not occupy a place: capacity 10 allows 10 members plus their coordinator. New groups require a positive integer; existing groups retain `capacity: null` and display **Sin cupo definido**, without inventing a limit.

Management shows occupied places, maximum, and **Faltan: N**, **Cupo completo**, or **Exceso histórico: N**. It does not remove historical members. When full, it hides additions and clears the selection; removal remains available while the event has not ended. The personal **Mi equipo** view retains only the three existing names, without capacity or members.

The members GET adds nullable `capacity`. Both addition routes count only members and, after checking permissions, event end, duplicates, and eligibility, require `integrantes actuales + nuevas personas únicas <= cupo`. A batch exceeding capacity returns `409` with `El grupo no tiene cupo suficiente para agregar las personas seleccionadas.` and adds nobody, even for administrators. Duplicates and ineligible candidates retain their previous responses. A group without capacity continues to allow the previous additions.

Individual additions, batches, and both administrative editing routes share a SQL Server transaction with a parameterized `UPDLOCK, HOLDLOCK` on the group row **before** rereading, counting, and saving. The lock lasts until commit; a rejection or exception rolls back the transaction. There are no process semaphores or new retry budgets. Other relational providers are rejected; InMemory serves only for rule tests and provides no concurrency evidence. Removals do not need to reserve places: at most, a concurrent capacity reduction is conservatively rejected and can be retried after querying again.

Upon server-side capacity rejection, the UI refreshes members/capacity, clears the selection, and retains the error without retrying the POST.

## Ended event: read-only

On reaching the **date and time** `Event.EndDate` (`ahora >= fin`), nobody can add or remove members: neither Admin, SuperAdmin, nor the assigned coordinator. The server uses its UTC clock converted to **Colombian time (UTC−5, no daylight saving time)**. The stored `EndDate` value is interpreted as local Colombian date/time regardless of its `DateTimeKind`; it is not interpreted as UTC or the server's time zone.

All three writes (individual addition, batch, and removal) query the event end again after authorizing the actor and before preparing changes. They return `409` with `El evento ya terminó. No se pueden modificar los integrantes del grupo.` and do not modify groups, members, or users. A missing event also blocks them (`409`, `No se encontró el evento. No se pueden modificar los integrantes del grupo.`). Unauthorized actors still receive `403`.

The GET retains the group and historical members, adds `isReadOnly` (default `false`) and `eventEndDate` (Colombian date/time; nullable for compatibility), and returns no candidates when blocked. The screen retains members and return links, displays the read-only message, and hides addition and removal forms. It rechecks the date during rendering and callbacks, without timers: if the event ends while the screen is open, the next attempt sends no write when the local clock has already reached the cutoff. If the server rejects because the event ended after loading (or the date changed), it refreshes the read and displays the error without success or automatic retry. The browser clock and GET are UI hints, never security authorities.

Event or group creation/editing, schedules, roles, and historical assignments are unchanged.

## API

| Method and route | Result |
| --- | --- |
| `GET /api/workgroups/{groupId}/members` | Group/coordinator data, members, and people eligible to add. |
| `POST /api/workgroups/{groupId}/members` | Preserves individual addition of an eligible `userId`. |
| `POST /api/workgroups/{groupId}/members/batch` | Adds the entire `userIds` selection or nobody; returns identifiers and names. |
| `DELETE /api/workgroups/{groupId}/members/{userId}` | Removes only the membership; returns `204` with no body. |

Individual addition body:

```json
{ "userId": "id-de-la-persona" }
```

This operation does not accept event, coordinator, or user graphs. People data is limited to identifier and full name; credentials and banking details are not returned. Errors do not modify membership: `400` for an ineligible person, `403` for someone who does not manage the group, `404` for a missing group, and `409` for duplicate membership. Without authentication, ASP.NET rejects the request with `401`.

Generic `POST/PUT /api/workgroups` routes reject full-entity writes. Existing creation and editing use `POST/PUT /api/workgroups/full`, exclusively for persisted Admin/SuperAdmin users. `DELETE /api/workgroups/{id}` also checks that persisted role before calling generic deletion: neither coordinating one's own group nor presenting an Admin claim allows creating or deleting groups. Rejections return `403` without modifying groups, members, or users; without authentication they return `401`. Administrative and member reads add nullable capacity; personal lookup does not change. Member operations do not change the name, coordinator, or event; they also do not allow adding members through a nested object.

## Multiple selection and removal

The screen allows selecting several people (Ctrl/Cmd to extend the selection) and offers **Eliminar integrante** beside each member. The server applies the same restrictions to both addition routes:

- Exclude candidates who are already members or coordinators of **any group in the same event**, both when querying and writing. Assignment in another event does not prevent participation here. A member is not automatically promoted to coordinator, nor is their membership removed.
- Select several people and send a single `POST /api/workgroups/{groupId}/members/batch` request with `{ "userIds": ["persona-1", "persona-2"] }`. The previous individual route is preserved.
- Validate the whole selection before saving: a person who is no longer eligible produces `409` and nobody is added. The message is `Una o más personas ya no son elegibles para este grupo.`. An empty selection produces `400`.
- Remove only the link through `DELETE /api/workgroups/{groupId}/members/{userId}` (`204` with no body). Only Admin/SuperAdmin or the assigned coordinator can do this. The person and their other memberships remain; they can then be added to another group. There are no automatic transfers, role changes, or implicit revocations.
- Refresh after confirmed writes and display rejections without announcing success; a `403` hides controls.

A batch containing an existing membership also produces `409` without adding the other people. The API validates the entire selection before preparing inserts and uses a single transactional EF Core save in SQL Server. The existing unique constraint protects against simultaneous duplicates of the same membership `(grupo, persona)`, not simultaneous assignments across the event's groups or roles. Here `(grupo, persona)` is the original literal notation for (group, person). Individual addition retains `409` and `La persona ya pertenece a este grupo.` for an existing membership, including historical membership; other ineligible people receive `400` and `Solo se pueden agregar personas aceptadas en este evento.`. Removal requires the group and membership to exist (`404` if they do not), but does not require the person to remain eligible for addition.

## Local verification

From the repository root:

```bash
# Disable initial SDK certificate generation in the local environment:
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --filter 'FullyQualifiedName~WorkGroup' --verbosity minimal
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --logger 'console;verbosity=minimal'
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln --no-restore -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
```

`WorkGroupEventEndTests` uses a controlled `TimeProvider` in the isolated HTTP server: it checks the instant before, at, and after the Colombian cutoff, all three routes and authorized roles, historical reading, rejection after a GET before event end, and preservation of groups/members/users through public interfaces. Active-rule fixture events use an end in 2099 to prevent the default value 0001 from making them ended events. Rendered tests cover read-only behavior, stale callbacks, and refresh after time-based rejection.

Membership tests use EF Core InMemory, exclusively in the test project, with a fresh database per case. They check authorization, acceptance per event, duplicates, exclusivity across groups and roles, participation in other events, preservation of historical records, and observable preservation after rejections through public controller actions. They include an isolated HTTP test server with real JWT authentication to check middleware and protected routes; they do not start production `Program` or `SeedDb`.

UI tests render the real components with `HtmlRenderer` and a mocked `IRepository`, without additional UI packages. They check members/candidates, empty/forbidden states, visibility by role and coordinator, preservation of links/filter/list, and public form callbacks (refresh, selection, rejection, simultaneous submission, and uncertain response). They are not clicks or visual browser verification.

`WorkGroupCapacityTests` and `WorkGroupCapacityUiTests` cover creation, persisted permissions, individual/batch limits, editing, historical null, and capacity presentation/callbacks. `WorkGroupCapacityMigrationTests` generates SQL for the new migration using SQL Server EF services and an interceptor that prohibits opening connections; it checks the nullable column without a default, metadata, and absence of destructive operations in Up. It does not apply migrations.

No live SQL Server is run. InMemory does not prove SQL translation, constraints, or SQL Server concurrency; visual integration and behavior in a real browser remain pending manual verification.
