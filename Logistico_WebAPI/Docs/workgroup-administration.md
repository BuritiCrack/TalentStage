# View and edit workgroups

People can view their groups through **Eventos → Mis grupos de trabajo**.
Admin and SuperAdmin can use **Grupos de Trabajo → Editar** to change the name, coordinator, and maximum member capacity.

Spanish UI labels, validation messages, and JSON sample values in this guide are preserved literals, not untranslated explanatory prose.

## Personal lookup

`GET /api/myworkgroups` returns the groups where the authenticated person is a member or coordinator.
It supports `?eventId=3` to restrict the lookup to an event. It does not accept a client-supplied actor identifier:
identity is resolved through the JWT email (`Name`) and the persisted user.

Each result contains only `id`, `name`, `eventId`, `eventName`, and `coordinatorName`.
It does not include lists of people, email, documents, banking details, or Identity fields.
The lookup preserves all historical groups, even when an event has multiple assignments; an accepted application is not required to keep viewing an existing membership. New assignments are exclusive per event: one person, one group, as a member or coordinator. This replaces the previous permission to belong to multiple groups within an event.

## Administration

| Route | Purpose |
|---|---|
| `GET /api/workgroups/{id}/administration` | Name, current coordinator, minimal public candidate data, nullable `capacity`, and server-queried `membersCount`. |
| `PUT /api/workgroups/{id}/administration` | Change name, coordinator, and capacity in one operation. |
| `POST /api/workgroups/full` | Create with a required positive integer `capacity`. |
| `PUT /api/workgroups/full` | Name/description and capacity for persisted Admin/SuperAdmin users; still ignores event/coordinator changes. |

Administration example:

```json
{ "name": "Logística", "coordinatorId": "identificador-del-coordinador", "capacity": 10 }
```

The server checks the actor's persisted role, not just the role declared by the client or JWT.
The candidate must have the Coordinator role and an **Accepted application in the same event**.
A new coordinator must have no membership or coordination assignment in the same event, including membership in the group they would lead: there is no automatic promotion or removal of the link.
An assignment in another event does not exclude them. Keeping the current coordinator allows editing without revoking historical assignments, even if they no longer meet eligibility requirements for a new assignment.
Creation and administration selectors exclude assigned people, and the server revalidates every write. The administration selector retains the current coordinator.
`GET /api/workgroups/Coordinators/{eventId}` and `POST /api/workgroups/full` enforce exclusivity during creation without introducing a new creation-role policy.

The new capacity must be a positive integer (`El cupo debe ser un número entero mayor que cero.`). The creation requirement is validated through the same DTO method in the form and repository, after server authorization; a non-administrator who omits capacity therefore still receives `403`, not a new earlier `400`. When editing, capacity cannot be lower than the current member count (`El cupo no puede ser inferior al número de integrantes actuales.`); matching occupancy is allowed. The coordinator does not count. Both PUT routes apply the same rule and group lock as additions; the GET uses a member count in the query, not an unloaded navigation property.

**Compatibility invariant:** omitted or `null` `capacity` in either PUT preserves the previous limit; it never removes it. A historical group without capacity can still be edited with null until capacity is configured. Clearing the form field preserves capacity, which is queried again after saving. No value of 0 is invented, and a configured limit cannot become unlimited. The administrative list shows occupied/maximum/remaining places and any historical excess without deleting people.

The name remains required, allows up to 50 characters, and must be unique within the event.
Both fields are validated first; a rejected request does not change the name, coordinator, users, or memberships.
The operation preserves the event and description. It does not change global roles, transfer members, or delete memberships.
Upon reassignment, the new coordinator immediately gains group management and the previous coordinator loses it, unless they are Admin/SuperAdmin.

Responses: `200` success, `400` validation, `401` unauthenticated, `403` forbidden,
`404` group not found, and `409` when the new coordinator already leads another group in the same event (existing message).
A new coordination assignment rejected because of membership returns `400` with `La persona ya tiene una asignación en este evento.`; creation with an already-assigned person returns the same `400` and message.
No historical records are cleaned up. See [Design and limitations](workgroup-design.md).
The form displays server errors. If a write response is lost, it does not retry:
reload to confirm the state before editing again.

## People without a group

In the event's **Grupos de Trabajo**, Admin and SuperAdmin see **Aceptados / Asignados / Sin asignar**.
**Ver personas sin grupo** expands a list of names and persisted roles; it does not assign or modify people.
The summary covers the whole event, regardless of group filtering or pagination, including ended events.
Each accepted person is counted once. A person is assigned if they coordinate or belong to any group in the same event,
even with duplicate historical records or both links. Assignments in other events do not exclude them.
Pending, rejected, and cancelled applications are not counted.

`GET /api/events/{eventId}/workgroups/unassigned` requires persisted Admin/SuperAdmin authorization before querying the event.
It returns `200` with `totalAccepted`, `assigned`, `unassigned`, and `people` (only `fullName` and `userType`),
`401` when unauthenticated, `403` when forbidden, or `404` with `Evento no encontrado.`.
It does not return identifiers, email addresses, or user entities. It does not write or change permissions.
The screen loads the summary and list in a single request; expanding does not query again.
After confirmed group deletion, it updates the summary and closes the list. On error, it displays the notification without
hiding groups or their actions and without automatic retries. Loading and the absence of people are explicitly indicated.

## Verification

Lookup and administration tests are in `MyWorkGroupsTests`, `WorkGroupAdministrationTests`,
`MyWorkGroupsUiTests`, `WorkGroupAdministrationUiTests`, `WorkGroupAssignmentsTests`, and `WorkGroupAssignmentsUiTests`.
They cover the persisted actor, minimal data, multiple memberships, eligibility, immediate ownership,
validation and absence of partial changes, as well as real form callbacks and existing navigation.
Execution and functional results remain the parent task's responsibility; this document does not claim passing tests.
