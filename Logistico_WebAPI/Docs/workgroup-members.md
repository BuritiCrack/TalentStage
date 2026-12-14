# Integrantes de grupos de trabajo

Un evento puede tener varios grupos operativos y cada grupo conserva un único coordinador. Cada persona solo puede tener una asignación dentro del evento, como coordinador o integrante, nunca ambas. Esta regla sustituye la anterior autorización de pertenecer a varios grupos del mismo evento. Las asignaciones históricas no se eliminan automáticamente. Véase [Diseño](workgroup-design.md).

## Consulta personal: Mi equipo

Desde **Mis postulaciones → Ver mi equipo**, en la tarjeta del evento, se abre `/myteam/{EventId}`. El botón solo aparece cuando se confirma una asignación personal para ese evento; tener una postulación **Aceptada** no basta. Se consulta `GET /api/myworkgroups` una sola vez para todas las tarjetas, sin consultas por tarjeta. Mientras carga no se infiere ninguna asignación; si falla, se informa sin bloquear las postulaciones ni su cancelación.

La vista autenticada consulta `GET /api/myworkgroups?eventId={EventId}` y muestra únicamente **nombre del evento, nombre del grupo y nombre del coordinador**, además del título y **Volver a Mis postulaciones** (`/myapplications`). No muestra integrantes, datos privados ni controles de edición o gestión, tampoco para Coordinator/Admin/SuperAdmin. No consulta la ruta de integrantes. Si hay varias asignaciones históricas devueltas para el evento, muestra todas, sin elegir arbitrariamente una. Sin asignación muestra un aviso informativo; ante un error muestra un aviso y conserva el retorno.

La consulta sigue disponible después de terminar el evento y no concede permisos de edición. Reutiliza el alcance personal de la API: para un Coordinator persistido son sus grupos coordinados; para integrantes, sus membresías. No envía `userId` ni modifica roles, permisos o contratos. El acceso global **Mis grupos de trabajo** sigue reservado a Coordinator en la navegación y conserva sus enlaces de gestión existentes.

## Gestión

El coordinador también puede acceder desde **Mis grupos de trabajo → Gestionar integrantes**. Cada grupo que coordina muestra el indicador **Sos coordinador** y un enlace a la pantalla de gestión existente. Si su rol persistido es Coordinator, solo se muestran los grupos que coordina, incluso cuando conserva membresías históricas en otros grupos. Se muestran todas sus coordinaciones, también al filtrar por evento; no se elige arbitrariamente el primer grupo. Los usuarios integrantes conservan su listado personal de membresías. **Mis postulaciones** conserva sus estados, cancelación y acceso a más eventos, y agrega la consulta personal descrita abajo.

`GET /api/myworkgroups` conserva los datos públicos del grupo y agrega `canManageMembers` (por defecto `false`), calculado con la identidad y el rol persistidos: indica si la persona es el coordinador asignado. Es una indicación para mostrar el acceso, no una autorización; las rutas de integrantes mantienen sus comprobaciones del servidor.

El coordinador vuelve desde la gestión a **Mis grupos de trabajo** (`/workgroups/mine`), nunca al listado administrativo del evento. **Eventos → Grupos de trabajo**, su creación y edición están reservados a Admin/SuperAdmin. El administrador conserva el retorno a los grupos del evento.

Desde sus accesos respectivos, el administrador (incluido el administrador principal) o el coordinador asignado al grupo puede:

- Consultar los integrantes actuales.
- Elegir personas con postulación **Aceptada** en el mismo evento.
- Agregar una o varias personas al grupo, sin duplicar su membresía.
- Eliminar integrantes del grupo sin eliminar las personas ni sus otras membresías. Para cambiar de grupo, elimine el vínculo y agregue la persona al grupo destino.

El listado administrativo y sus acciones se ocultan para usuarios no administradores o cuando falla la consulta del usuario actual, incluso al renderizar directamente el componente. El acceso personal de gestión solo aparece para el coordinador asignado. Ser coordinador de otro grupo no concede permiso. La API vuelve a comprobar la identidad, el grupo y la aceptación al agregar: manipular la selección del navegador no permite saltarse las reglas. Los candidatos con cualquier membresía o coordinación del mismo evento quedan excluidos, incluido el coordinador del propio grupo; estar asignado en otro evento no impide participar. Esta regla se vuelve a evaluar en cada consulta y escritura, de modo que una reasignación de coordinador afecta de inmediato la autorización y la elegibilidad. No hay transferencias, promociones de rol ni bajas automáticas por cambios posteriores.

Tras un alta o una baja confirmada, la pantalla vuelve a consultar integrantes y candidatos y limpia la selección. Mientras guarda, desactiva los controles y evita envíos simultáneos. Un rechazo muestra el error; un `403` oculta el formulario. Si se pierde la respuesta o vence el tiempo de espera, no se repite la escritura automáticamente: se pide actualizar la página antes de intentar de nuevo, porque el servidor podría haberla procesado.

## Cupo por grupo

Solo Admin/SuperAdmin persistidos configuran el **cupo máximo de integrantes**. El coordinador no consume una plaza: cupo 10 permite 10 integrantes más su coordinador. Los grupos nuevos exigen un entero positivo; los existentes mantienen `capacity: null` y se muestran como **Sin cupo definido**, sin inventar un límite.

La gestión muestra ocupados, máximo y **Faltan: N**, **Cupo completo** o **Exceso histórico: N**. No elimina integrantes históricos. Al llenarse, oculta el alta y limpia la selección; la baja sigue disponible mientras el evento no haya terminado. La vista personal **Mi equipo** conserva únicamente los tres nombres existentes, sin cupo ni integrantes.

El GET de integrantes agrega `capacity` nullable. Ambas rutas de alta cuentan solo integrantes y, tras comprobar permisos, fin del evento, duplicados y elegibilidad, exigen `integrantes actuales + nuevas personas únicas <= cupo`. Un lote que supera el cupo devuelve `409` con `El grupo no tiene cupo suficiente para agregar las personas seleccionadas.` y no agrega a nadie, tampoco para administradores. Los duplicados y candidatos no elegibles conservan sus respuestas anteriores. Un grupo sin cupo sigue permitiendo las altas anteriores.

Las altas individuales, lotes y ambas rutas de edición administrativa comparten una transacción SQL Server con bloqueo parametrizado `UPDLOCK, HOLDLOCK` de la fila del grupo **antes** de releer, contar y guardar. El bloqueo dura hasta commit; un rechazo o excepción revierte la transacción. No hay semáforos de proceso ni nuevo presupuesto de reintentos. Otros proveedores relacionales se rechazan; InMemory solo sirve para pruebas de reglas y no acredita concurrencia. Las bajas no necesitan reservar plazas: como máximo una reducción concurrente se rechaza conservadoramente y puede repetirse tras consultar de nuevo.

Ante rechazo de cupo del servidor, la interfaz refresca integrantes/cupo, limpia la selección y conserva el error, sin reintentar el POST.

## Evento terminado: solo lectura

Al alcanzar la fecha **y hora** `Event.EndDate` (`ahora >= fin`), nadie puede agregar ni eliminar integrantes: tampoco Admin, SuperAdmin ni el coordinador asignado. El servidor usa su reloj UTC convertido a **hora de Colombia (UTC−5, sin horario de verano)**. El valor almacenado de `EndDate` se interpreta como fecha/hora local colombiana, independientemente de su `DateTimeKind`; no se interpreta como UTC ni como la zona del servidor.

Las tres escrituras (alta individual, lote y baja) vuelven a consultar el fin del evento después de autorizar al actor y antes de preparar cambios. Responden `409` con `El evento ya terminó. No se pueden modificar los integrantes del grupo.` y no modifican grupos, integrantes ni usuarios. Si falta el evento, también se bloquean (`409`, `No se encontró el evento. No se pueden modificar los integrantes del grupo.`). Los permisos de actores ajenos siguen devolviendo `403`.

El GET conserva el grupo y los integrantes históricos, agrega `isReadOnly` (por defecto `false`) y `eventEndDate` (fecha/hora colombiana; nullable por compatibilidad) y devuelve candidatos vacíos cuando está bloqueado. La pantalla conserva integrantes y enlaces de retorno, muestra el mensaje de solo lectura y oculta formularios de alta y baja. Recomprueba la fecha al renderizar y en los callbacks, sin temporizadores: si vence mientras está abierta, el siguiente intento no envía una escritura cuando el reloj local ya alcanzó el corte. Si el servidor rechaza porque terminó después de la carga (o cambió la fecha), refresca la lectura y muestra el error sin éxito ni reintento automático. El reloj del navegador y el GET son indicaciones de interfaz, nunca autoridad de seguridad.

No se cambian creación/edición de eventos o grupos, horarios, roles ni asignaciones históricas.

## API

| Método y ruta | Resultado |
| --- | --- |
| `GET /api/workgroups/{groupId}/members` | Datos del grupo/coordinador, integrantes y personas elegibles para agregar. |
| `POST /api/workgroups/{groupId}/members` | Conserva el alta individual de un `userId` elegible. |
| `POST /api/workgroups/{groupId}/members/batch` | Agrega toda la selección `userIds` o no agrega nadie; devuelve identificadores y nombres. |
| `DELETE /api/workgroups/{groupId}/members/{userId}` | Elimina solo la membresía; devuelve `204` sin cuerpo. |

Cuerpo de alta individual:

```json
{ "userId": "id-de-la-persona" }
```

No se aceptan evento, coordinador ni grafos de usuarios en esta operación. Los datos de las personas se limitan a identificador y nombre completo; no se devuelven credenciales ni datos bancarios. Los errores no modifican la membresía: `400` para una persona no elegible, `403` para quien no administra el grupo, `404` para grupo inexistente y `409` para membresía duplicada. Sin autenticación, ASP.NET rechaza la solicitud con `401`.

Las rutas genéricas `POST/PUT /api/workgroups` rechazan escrituras de entidades completas. La creación y edición existentes usan `POST/PUT /api/workgroups/full`, exclusivamente para Admin/SuperAdmin persistidos. `DELETE /api/workgroups/{id}` también verifica ese rol persistido antes de llamar a la eliminación genérica: ni ser coordinador del propio grupo ni presentar una claim Admin permite crear o eliminar grupos. Los rechazos devuelven `403` sin modificar grupos, integrantes ni usuarios; sin autenticación devuelven `401`. Las lecturas administrativas y de integrantes agregan el cupo nullable; la consulta personal no cambia. Las operaciones de integrantes no cambian el nombre, el coordinador ni el evento; tampoco permiten agregar miembros mediante un objeto anidado.

## Selección múltiple y eliminación

La pantalla permite seleccionar varias personas (Ctrl/Cmd para ampliar la selección) y ofrece **Eliminar integrante** junto a cada miembro. El servidor aplica las mismas restricciones a ambas rutas de alta:

- Excluir candidatos que ya son integrantes o coordinadores de **cualquier grupo del mismo evento**, tanto al consultar como al escribir. Una asignación en otro evento no impide participar aquí. No se promueve automáticamente a un integrante a coordinador ni se elimina su membresía.
- Seleccionar varias personas y enviar una única solicitud `POST /api/workgroups/{groupId}/members/batch`, con `{ "userIds": ["persona-1", "persona-2"] }`. La ruta individual anterior se conserva.
- Validar toda la selección antes de guardar: una persona que dejó de ser elegible produce `409` y no se agrega nadie. El mensaje es `Una o más personas ya no son elegibles para este grupo.`. Una selección vacía produce `400`.
- Eliminar únicamente el vínculo mediante `DELETE /api/workgroups/{groupId}/members/{userId}` (`204` sin cuerpo). Solo Admin/SuperAdmin o el coordinador asignado pueden hacerlo. La persona y sus otras membresías permanecen; después puede agregarse a otro grupo. No hay transferencias automáticas, cambios de rol ni revocaciones implícitas.
- Refrescar tras escrituras confirmadas y mostrar los rechazos sin anunciar éxito; un `403` oculta los controles.

Un lote con una membresía existente también produce `409` sin agregar a las demás personas. La API valida toda la selección antes de preparar las inserciones y usa un único guardado transaccional de EF Core en SQL Server. La restricción única existente protege contra duplicados simultáneos de la misma membresía `(grupo, persona)`, no contra asignaciones simultáneas entre grupos o roles del evento. El alta individual conserva `409` y `La persona ya pertenece a este grupo.` para una membresía ya existente, incluso histórica; otras personas no elegibles reciben `400` y `Solo se pueden agregar personas aceptadas en este evento.`. La eliminación requiere que exista el grupo y la membresía (`404` si no existen), pero no requiere que la persona siga siendo elegible para un alta.

## Verificación local

Desde la raíz del repositorio:

```bash
# Desactivar la generación inicial del certificado SDK en el entorno local:
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --filter 'FullyQualifiedName~WorkGroup' --verbosity minimal
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --logger 'console;verbosity=minimal'
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln --no-restore -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
```

`WorkGroupEventEndTests` usa un `TimeProvider` controlado en el servidor HTTP aislado: comprueba el instante anterior, exacto y posterior al corte colombiano, las tres rutas y roles autorizados, lectura histórica, rechazo tras un GET previo al fin y conservación de grupos/integrantes/usuarios por interfaces públicas. Los eventos de fixtures de reglas activas usan fin en 2099 para evitar que el valor predeterminado 0001 los convierta en eventos terminados. Los tests renderizados cubren solo lectura, callbacks antiguos y refresco tras rechazo temporal.

Las pruebas de membresía usan EF Core InMemory, exclusivamente en el proyecto de tests, con una base nueva por caso. Comprueban autorización, aceptación por evento, duplicados, exclusividad entre grupos y roles, participación en otros eventos, conservación de registros históricos y preservación observable tras rechazos mediante las acciones públicas del controlador. Incluyen un servidor HTTP de prueba aislado con autenticación JWT real para comprobar el middleware y las rutas protegidas; no arrancan el `Program` de producción ni `SeedDb`.

Las pruebas de interfaz renderizan los componentes reales con `HtmlRenderer` y un `IRepository` simulado, sin paquetes de UI adicionales. Comprueban integrantes/candidatos, estados vacío/prohibido, visibilidad por rol y coordinador, conservación de enlaces/filtro/listado y callbacks públicos del formulario (refresco, selección, rechazo, envío simultáneo y respuesta incierta). No son clics ni una comprobación visual en navegador.

`WorkGroupCapacityTests` y `WorkGroupCapacityUiTests` cubren creación, permisos persistidos, límites individuales/lotes, edición, null histórico y presentación/callbacks de cupo. `WorkGroupCapacityMigrationTests` genera el SQL de la nueva migración con los servicios EF de SQL Server y un interceptor que prohíbe abrir conexiones; comprueba columna nullable sin default, metadatos y ausencia de operaciones destructivas en Up. No aplica migraciones.

No se ejecuta SQL Server en vivo. InMemory no prueba traducción SQL, restricciones ni concurrencia de SQL Server; la integración visual y el comportamiento en un navegador real quedan pendientes de comprobación manual.
