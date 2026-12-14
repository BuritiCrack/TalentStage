# Consultar y editar grupos de trabajo

Las personas pueden consultar sus grupos desde **Eventos → Mis grupos de trabajo**.
Admin y SuperAdmin pueden usar **Grupos de Trabajo → Editar** para cambiar el nombre, el coordinador y el cupo máximo de integrantes.

## Consulta personal

`GET /api/myworkgroups` devuelve los grupos donde la persona autenticada es integrante o coordinador.
Admite `?eventId=3` para limitar la consulta a un evento. No acepta un identificador de actor del cliente:
la identidad se resuelve mediante el correo del JWT (`Name`) y el usuario persistido.

Cada resultado contiene únicamente `id`, `name`, `eventId`, `eventName` y `coordinatorName`.
No incluye listas de personas, correo, documentos, datos bancarios ni campos de Identity.
La consulta conserva todos los grupos históricos, aunque haya varias asignaciones en un evento; no se exige una postulación aceptada para seguir viendo una membresía existente. Las nuevas asignaciones tienen exclusividad por evento: una persona, un grupo, como integrante o coordinador. Esto sustituye la anterior autorización de pertenencia múltiple dentro de un evento.

## Administración

| Ruta | Uso |
|---|---|
| `GET /api/workgroups/{id}/administration` | Nombre, coordinador actual, candidatos públicos mínimos, `capacity` nullable y `membersCount` consultado en servidor. |
| `PUT /api/workgroups/{id}/administration` | Cambiar nombre, coordinador y cupo en una sola operación. |
| `POST /api/workgroups/full` | Crear con `capacity` entero positivo obligatorio. |
| `PUT /api/workgroups/full` | Nombre/descripción y cupo para Admin/SuperAdmin persistidos; sigue ignorando cambios de evento/coordinador. |

Ejemplo de administración:

```json
{ "name": "Logística", "coordinatorId": "identificador-del-coordinador", "capacity": 10 }
```

El servidor comprueba el rol persistido del actor, no solamente el rol declarado en el cliente o JWT.
El candidato debe tener rol Coordinator y una postulación **Accepted en el mismo evento**.
Un nuevo coordinador no puede tener ninguna membresía ni coordinación del mismo evento, incluso una membresía del grupo que va a dirigir: no hay promoción ni eliminación automática del vínculo.
Una asignación en otro evento no lo excluye. Conservar el coordinador actual permite editar sin revocar asignaciones históricas, aunque ya no cumpla la elegibilidad para una nueva asignación.
Los selectores de creación y administración excluyen personas ocupadas y el servidor revalida cada escritura. El selector de administración conserva al coordinador actual.
`GET /api/workgroups/Coordinators/{eventId}` y `POST /api/workgroups/full` aplican la exclusividad al crear, sin introducir una política nueva de roles para la creación.

El cupo nuevo debe ser un entero positivo (`El cupo debe ser un número entero mayor que cero.`). La obligatoriedad de creación se valida mediante el mismo método del DTO en el formulario y repositorio, después de la autorización del servidor; así un actor no administrador con cupo omitido conserva su `403`, no un nuevo `400` previo. Al editar, no puede ser inferior al número de integrantes actuales (`El cupo no puede ser inferior al número de integrantes actuales.`); igualar la ocupación sí está permitido. El coordinador no cuenta. Ambas rutas PUT aplican la misma regla y bloqueo de grupo que las altas; el GET usa un conteo de integrantes en la consulta, no una navegación sin cargar.

**Invariante de compatibilidad:** `capacity` omitido o `null` en cualquiera de los PUT conserva el límite anterior; nunca lo elimina. Un grupo histórico sin cupo puede seguir editándose con null hasta configurarlo. Vaciar el campo del formulario conserva el cupo, que se vuelve a consultar tras guardar. No se inventa un valor 0 ni se permite convertir un límite configurado en ilimitado. El listado administrativo muestra ocupados/máximo/faltantes y cualquier exceso histórico sin borrar personas.

El nombre sigue siendo obligatorio, admite hasta 50 caracteres y debe ser único dentro del evento.
Primero se validan ambos campos; una solicitud rechazada no cambia el nombre, coordinador, usuarios ni membresías.
La operación conserva el evento y la descripción. No cambia roles globales, no transfiere integrantes ni elimina membresías.
Al reasignar, el nuevo coordinador obtiene inmediatamente la gestión del grupo y el anterior la pierde, salvo que sea Admin/SuperAdmin.

Respuestas: `200` éxito, `400` validación, `401` sin autenticación, `403` sin permiso,
`404` grupo inexistente y `409` nuevo coordinador que ya dirige otro grupo del mismo evento (mensaje existente).
Una nueva coordinación rechazada por membresía devuelve `400` con `La persona ya tiene una asignación en este evento.`; la creación ocupada devuelve el mismo `400` y mensaje.
No se limpia ningún registro histórico. Véase [Diseño y limitaciones](workgroup-design.md).
El formulario muestra los errores del servidor. Si se pierde la respuesta de una escritura, no la reintenta:
hay que recargar para confirmar el estado antes de volver a editar.

## Personas sin grupo

En **Grupos de Trabajo** del evento, Admin y SuperAdmin ven **Aceptados / Asignados / Sin asignar**.
**Ver personas sin grupo** despliega una lista de nombres y roles persistidos; no asigna ni modifica personas.
El resumen abarca todo el evento, independientemente del filtro o página de grupos, también en eventos terminados.
Cuenta una vez cada persona aceptada. Se considera asignada si coordina o integra cualquier grupo del mismo evento,
incluso con registros históricos duplicados o ambos vínculos. Las asignaciones en otros eventos no la excluyen.
No se cuentan postulaciones pendientes, rechazadas ni canceladas.

`GET /api/events/{eventId}/workgroups/unassigned` exige Admin/SuperAdmin persistido antes de consultar el evento.
Responde `200` con `totalAccepted`, `assigned`, `unassigned` y `people` (solo `fullName` y `userType`),
`401` sin autenticación, `403` sin permiso o `404` con `Evento no encontrado.`.
No devuelve identificadores, correos ni entidades de usuario. No escribe ni cambia permisos.
La pantalla carga resumen y lista en una sola solicitud; desplegar no consulta de nuevo.
Tras eliminar un grupo confirmado, actualiza el resumen y cierra la lista. Ante un error muestra el aviso sin
ocultar los grupos ni sus acciones y sin reintentos automáticos. Indica explícitamente carga y ausencia de personas.

## Verificación

Las pruebas de consulta y administración están en `MyWorkGroupsTests`, `WorkGroupAdministrationTests`,
`MyWorkGroupsUiTests`, `WorkGroupAdministrationUiTests`, `WorkGroupAssignmentsTests` y `WorkGroupAssignmentsUiTests`.
Cubren el actor persistido, datos mínimos, pertenencia múltiple, elegibilidad, ownership inmediato,
validación y ausencia de cambios parciales, además de los callbacks reales del formulario y la navegación existente.
La ejecución y el resultado funcional quedan a cargo del padre de la tarea; este documento no declara pruebas aprobadas.
