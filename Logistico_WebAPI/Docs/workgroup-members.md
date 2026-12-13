# Integrantes de grupos de trabajo

Un evento puede tener varios grupos y cada grupo conserva un único coordinador. Una misma persona puede pertenecer a más de un grupo; esta funcionalidad no impone exclusividad entre grupos.

## Gestión

En **Eventos → Grupos de trabajo → Gestionar miembros**, el administrador (incluido el administrador principal) o el coordinador asignado al grupo puede:

- Consultar los integrantes actuales.
- Elegir personas con postulación **Aceptada** en el mismo evento.
- Agregar una persona al grupo, sin duplicar su membresía.

El enlace de gestión solo aparece para Admin/SuperAdmin o el coordinador asignado; se oculta si no se puede consultar el usuario actual, sin ocultar la lista de grupos. Ser coordinador de otro grupo no concede permiso. La API vuelve a comprobar la identidad, el grupo y la aceptación al agregar: manipular la selección del navegador no permite saltarse las reglas. No se implementan eliminación de integrantes, reasignación de coordinador ni bajas automáticas por cambios posteriores de postulación.

Tras un alta confirmada, la pantalla vuelve a consultar integrantes y candidatos y limpia la selección. Mientras guarda, desactiva los controles y evita envíos simultáneos. Un rechazo muestra el error; un `403` oculta el formulario. Si se pierde la respuesta o vence el tiempo de espera, no se repite el alta automáticamente: se pide actualizar la página antes de intentar de nuevo, porque el servidor podría haberla procesado.

## API

| Método y ruta | Resultado |
| --- | --- |
| `GET /api/workgroups/{groupId}/members` | Datos del grupo/coordinador, integrantes y personas elegibles para agregar. |
| `POST /api/workgroups/{groupId}/members` | Agrega el `userId` aceptado en ese evento. |

Cuerpo de alta:

```json
{ "userId": "id-de-la-persona" }
```

No se aceptan evento, coordinador ni grafos de usuarios en esta operación. Los datos de las personas se limitan a identificador y nombre completo; no se devuelven credenciales ni datos bancarios. Los errores no modifican la membresía: `400` para una persona no elegible, `403` para quien no administra el grupo, `404` para grupo inexistente y `409` para membresía duplicada. Sin autenticación, ASP.NET rechaza la solicitud con `401`.

Las rutas genéricas `POST/PUT /api/workgroups` rechazan escrituras de entidades completas. La creación y edición existentes usan `POST/PUT /api/workgroups/full`; la edición no cambia el coordinador, el evento ni los miembros. Así se evita agregar miembros mediante un objeto anidado sin pasar por la operación protegida.

## Verificación local

Desde la raíz del repositorio:

```bash
# Desactivar la generación inicial del certificado SDK en el entorno local:
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --filter FullyQualifiedName~WorkGroupManageTests --logger 'console;verbosity=minimal'
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore --logger 'console;verbosity=minimal'
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln --no-restore -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
```

Las pruebas de membresía usan EF Core InMemory, exclusivamente en el proyecto de tests, con una base nueva por caso. Comprueban autorización, aceptación por evento, duplicados, múltiples grupos y preservación observable tras rechazos mediante las acciones públicas del controlador. Incluyen un servidor HTTP de prueba aislado con autenticación JWT real para comprobar el middleware y las rutas protegidas; no arrancan el `Program` de producción ni `SeedDb`.

Las pruebas de interfaz renderizan los componentes reales con `HtmlRenderer` y un `IRepository` simulado, sin paquetes de UI adicionales. Comprueban integrantes/candidatos, estados vacío/prohibido, visibilidad por rol y coordinador, conservación de enlaces/filtro/listado y callbacks públicos del formulario (refresco, selección, rechazo, envío simultáneo y respuesta incierta). No son clics ni una comprobación visual en navegador.

No se ejecutan SQL Server ni migraciones. InMemory no prueba traducción SQL, restricciones ni concurrencia de SQL Server; la integración visual y el comportamiento en un navegador real quedan pendientes de comprobación manual.
