# Grupos como áreas operativas del evento

El objetivo es distribuir personas entre áreas de trabajo: requisa en la entrada, perímetro, ingreso a arena o estadio, gramilla y ubicación del público. Un grupo representa un área con un coordinador responsable y sus integrantes; no es una agenda de turnos ni una tarea individual.

## Regla vigente

**Una persona tiene una sola asignación por evento**, como coordinador o integrante. La exclusividad incluye roles distintos y el mismo grupo: un integrante no se convierte en coordinador mientras conserve su membresía. Esta decisión sustituye expresamente la anterior autorización de pertenecer a varios grupos del mismo evento.

- Los integrantes deben tener postulación Accepted en el mismo evento; para reasignar coordinación se conserva además el rol Coordinator persistido. La creación de grupos queda reservada a Admin/SuperAdmin persistidos.
- Los selectores excluyen cualquier membresía o coordinación del evento; las rutas de escritura revalidan, aunque el cliente envíe una selección antigua o manipulada.
- Admin/SuperAdmin persistidos crean y eliminan grupos y administran nombre y coordinador. El coordinador asignado gestiona integrantes, no la administración del grupo. La reasignación actualiza inmediatamente ese permiso; no cambia roles globales.
- Un lote se valida completo antes de preparar inserciones y usa un solo SaveChanges: si una persona ya está asignada, no se agrega ninguna, aunque otra sea elegible.
- Las asignaciones de otros eventos no bloquean la participación. El evento del grupo no se cambia al editar.
- No se borran asignaciones históricas incompatibles. Mantener al coordinador actual al editar sigue permitido. La consulta personal conserva las membresías de usuarios integrantes; para Coordinator persistido devuelve solo sus grupos coordinados, no membresías históricas ajenas. No limita el resultado al primer grupo.
- Al llegar a `Event.EndDate`, interpretado como fecha/hora colombiana (UTC−5) sin depender de `DateTimeKind`, las altas individuales, lotes y bajas de integrantes quedan bloqueadas para todos, incluidos Admin/SuperAdmin y coordinador asignado. El servidor revalida con su reloj en cada escritura (`ahora >= fin`), devuelve `409` con `El evento ya terminó. No se pueden modificar los integrantes del grupo.` y no prepara cambios. Un evento ausente también bloquea escrituras. La lectura histórica sigue disponible; el GET agrega `isReadOnly` y `eventEndDate`. La interfaz conserva miembros y retorno, pero no formularios; comprueba el corte en callbacks sin temporizadores y refresca ante rechazo del servidor. No se modifican la creación/edición de eventos o grupos.
- Eliminar un integrante durante un evento activo elimina solo el vínculo, nunca la persona. Una transferencia requiere retirar primero la asignación anterior; no hay limpieza, promoción ni traslado automáticos.

## Recorrido de comprobación

| Área | Selección y defensa en servidor |
|---|---|
| Creación | Solo Admin/SuperAdmin persistidos pueden usar `POST /api/workgroups/full`; `GET /api/workgroups/Coordinators/{eventId}` excluye ocupados y el POST revalida la asignación del evento. |
| Eliminación | `DELETE /api/workgroups/{id}` verifica Admin/SuperAdmin persistido antes de reutilizar la eliminación genérica. El coordinador, incluso del propio grupo, recibe `403`. |
| Navegación | Index/Create son rutas Admin/SuperAdmin; el coordinador gestiona integrantes desde `/workgroups/mine` y vuelve allí. No accede al listado administrativo mediante el enlace de retorno. |
| Administración | `GET/PUT /api/workgroups/{id}/administration` mantiene al coordinador actual y bloquea nuevas asignaciones ocupadas sin cambiar nombre ni membresías al rechazar. |
| Integrantes | `GET/POST /api/workgroups/{id}/members` y `POST .../batch` excluyen membresías y coordinaciones del evento. El duplicado individual conserva su `409` y mensaje anterior. |

Por ejemplo: quien integra Perímetro no aparece para Entrada ni como nuevo coordinador de Perímetro; tampoco puede agregarse con un POST directo. Quien coordina Entrada no aparece en los otros selectores del evento. Ambas personas pueden participar en otro evento si cumplen sus requisitos.

Las regresiones están en `WorkGroupMembersTests` (incluidos `WorkGroupMembersHttpTests.cs` y `WorkGroupExclusivityTests.cs`) y `WorkGroupAdministrationTests`. Comprueban interfaces públicas, mensajes y estado observable tras rechazos, lotes mixtos, otros eventos y edición sin cambiar el coordinador histórico. Los resultados de ejecución se entregan por separado; este documento no declara aprobación de revisión independiente ni nativa.

## Persistencia y coordinación de cupo

`WorkGroup.Capacity` es un entero nullable. La migración nueva `20260720000000_AddWorkGroupCapacity` agrega solo `[Capacity] int NULL` a `WorkGroups`, sin DEFAULT, backfill, UPDATE ni limpieza histórica; snapshot y metadatos reflejan la misma columna. La validación positiva se aplica en DTO/repositorio, no convirtiendo los registros existentes en obligatorios. El CLI disponible es EF 7.0.11 frente a runtime 9.0.6 y no existe factoría de diseño aislada: se prepararon estáticamente migración y metadatos, sin arrancar Program/SeedDb. La comprobación usa `IMigrator.GenerateScript` entre la migración anterior de grupos y esta nueva, junto a `IMigrationsModelDiffer`, con conexiones prohibidas por interceptor.

`WorkGroupCapacityLock` es el único límite de coordinación para altas y cambios de cupo: transacción de SQL Server, bloqueo parametrizado `UPDLOCK, HOLDLOCK` por id de grupo, recarga de cualquier entidad ya seguida, relectura, conteo, validación y guardado antes de commit. Un rechazo o excepción causa rollback al disponer la transacción. Se reutiliza la estrategia de ejecución configurada por EF, sin añadir reintentos. No se adquieren varios bloqueos de grupo por solicitud. InMemory tiene una excepción explícita solo para pruebas funcionales; los demás proveedores se rechazan en lugar de simular seguridad. Las dos rutas PUT preservan el límite con null/omisión, evitando que clientes antiguos lo borren.

**Antes del despliegue:** revisar el SQL aditivo y disponer de un backup SQL verificado antes de solicitar autorización separada para aplicar la migración. No se ha aplicado, ni se autoriza hacerlo por este cambio. Probar en un SQL Server aislado altas simultáneas (individual/lote) y alta frente a reducción antes de afirmar prueba de concurrencia. `Down` retira únicamente la columna Capacity, perdiendo sus valores; no es permiso para revertir ni para ejecutar el Down de la antigua migración que crea las tablas.

## Límites y fuera de alcance

La nueva migración se limita al cupo nullable; no hay restricción nueva por persona/evento. El índice existente solo garantiza unicidad por grupo/persona: las consultas previas no garantizan exclusividad entre solicitudes simultáneas de grupos o roles distintos. Las pruebas InMemory/HTTP no prueban traducción, aislamiento ni concurrencia en SQL Server; no se ejecutó SQL en vivo. La comprobación visual en navegador queda separada.

No se implementan horarios, turnos, programación de tareas, reasignaciones masivas, limpieza histórica ni cambios de roles. Detalles de uso y errores: [integrantes](workgroup-members.md) y [administración](workgroup-administration.md).
