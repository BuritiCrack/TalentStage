# Optional event coordinates

`Place` remains the required written address. Existing address-only events remain valid;
coordinates do not replace the address. Explicit place/address search is available only to event writers; no search runs automatically.

Send the existing event payload to `POST /api/events/full` or `PUT /api/events/full`,
including `id` for updates. For example:

```json
{
  "name": "Team meeting",
  "description": "Arrival at the main entrance",
  "place": "Main entrance, Bogotá",
  "latitude": 4.60971,
  "longitude": -74.08175,
  "startDate": "2030-01-01T08:00:00",
  "endDate": "2030-01-01T18:00:00",
  "paymentDate": "2030-01-02T00:00:00",
  "mealType": "Lunch",
  "payment": 100
}
```

- Omit both coordinates, or send both as `null`, for address-only events.
- Both must be finite numbers: latitude from -90 to 90 and longitude from -180 to
  180, inclusive. Zero is a valid coordinate, not an absent value.
- Partial pairs, out-of-range values and nonfinite JSON inputs are rejected with
  HTTP 400. Rejected updates do not change the saved event.
- Updates are full replacements, not patches: both `null` (or both omitted) clear
  a saved coordinate pair. Continue sending all other required event fields.
- Successful writes and `GET /api/events/{id}`, `GET /api/events` and
  `GET /api/events/full` return `latitude` and `longitude`, including `null` when absent.
- Inherited `POST /api/events` and `PUT /api/events` enforce the same coordinate
  rules while retaining their existing generic entity behavior. Use the `full`
  write routes for the existing photo handling workflow. Authentication is unchanged.

## Database rollout

`20260721000000_AddEventCoordinates` adds only nullable SQL Server `float` columns
`Latitude` and `Longitude` to `Events`, without defaults or data rewrites. Existing
rows have no coordinates. The prior nullable workgroup capacity model is retained.
The EF Core 9.0.6 designer and snapshot accompany the migration; dependencies and
.NET 8 targets are unchanged.

This search increment does not apply migrations. Apply the coordinate migration only through a
separately authorized deployment process before running the updated backend
against an unmigrated SQL Server database. Rollback removes the two columns and loses saved coordinates.
Tests use isolated InMemory state and generate migration SQL without connecting
to a database; they do not establish live SQL Server deployment behavior.

## Seleccionar y consultar el punto (T12, S15–S16; conserva S1–S4)

En Crear Evento y Editar Evento, **Lugar o dirección del evento** es el mismo
`Place` obligatorio (máximo 100 caracteres), no un segundo campo duplicado. Escribe,
por ejemplo, `estadio atanacio girardot` o `calle tal # 23 - 45` y pulsa **Buscar**
o Enter en ese campo. Enter no envía el formulario del evento. No hay autocompletado,
búsqueda por pulsación, precarga ni selección automática. Se muestran hasta cinco
candidatos con su etiqueta completa como texto y botones accesibles por teclado.
Seleccionar uno confirma el punto y centra el mapa; comprueba el resultado y
ajústalo haciendo clic en el mapa o arrastrando el marcador. No se garantiza la
precisión de la dirección. Las coordenadas son internas, no controles ni texto visible.

Se conserva siempre el texto humano de `Place`: ni seleccionar una etiqueta larga
ni arrastrar el marcador lo recorta o reescribe. No hay geocodificación inversa.
**Quitar punto** borra solo el punto. Cambiar el texto, seleccionar/ajustar un punto,
iniciar otra búsqueda o salir invalida las respuestas pendientes; ningún resultado
obsoleto confirma un punto. Mientras carga o ante cero resultados, timeout o error,
el texto y punto existentes se conservan. Si falla el mapa o la búsqueda, guarda
solo el lugar escrito y acuerda la llegada con el organizador.

Guarda el formulario para persistir. Texto y punto notifican los campos correspondientes
del EditContext existente, conservando las advertencias por cambios sin guardar.
Abrir el formulario no confirma un punto: la vista general de Colombia no tiene
marcador ficticio ni solicita geolocalización. Los eventos antiguos siguen siendo válidos.

En Eventos y Mis postulaciones, el lugar escrito sigue visible. **Cómo llegar**
abre una pestaña externa de Google Maps con destino exclusivamente en el punto
confirmado, por ejemplo:
`https://www.google.com/maps/dir/?api=1&destination=4.60971%2C-74.08175`.
No se fija un origen ni se solicita geolocalización desde esta aplicación; Google
Maps gestiona la elección posterior de origen/ruta. Los eventos sin un par válido
muestran **Sin punto confirmado** y no ofrecen un destino basado en la dirección.
**Ver ubicación** carga un mapa de solo lectura bajo demanda; no hay un mapa
activo por cada tarjeta. Cerrar la vista libera el mapa. Abrir otra tarjeta no
comparte marcadores, identificadores ni estado editable.

Si falla JavaScript o la descarga de imágenes, se muestra un estado en español.
El lugar escrito y el enlace de navegación siguen disponibles; la búsqueda y sus
botones de selección permiten confirmar un resultado con teclado aunque falle el mapa. No se
inyecta contenido de eventos o usuarios en HTML de Leaflet ni se crean popups.

### Diagnosticar un fallo del mapa (S21)

Si aparece el fallback, reinicia/recarga la aplicación, selecciona un resultado y
busca en la consola del navegador la entrada de error de `EventLocation` con el
prefijo `The event map could not be loaded or updated.` Copia esa entrada con su
excepción para diagnosticarla; la interfaz conserva el mensaje genérico en español.
Se usa el logger estándar de Blazor WebAssembly, sin añadir datos del lugar,
consulta, coordenadas ni URL del proveedor al mensaje.

Los bloqueos CSP de fuentes del depurador .NET (`debug.ts`, `invoke-js.ts`,
`invoke-cs.ts` en `raw.githubusercontent.com`) no identifican la causa del fallo de
Leaflet. No cambies la CSP para intentar resolverlo. Se conserva este registro diagnóstico.

### Contrato de referencias JS corregido (T16, S22)

El error observado `Could not find 'dispose' ('dispose' was undefined).` ocurría
al liberar el mapa antes de reconstruirlo con el resultado seleccionado. `mount`
y `bindSearch` devolvían un token creado con `DotNet.createJSObjectReference`;
.NET volvía a envolver ese token, por lo que `dispose` se buscaba en el token y
no en el objeto original. Ahora ambos exports devuelven directamente sus objetos
con métodos, dejando una única conversión al framework.

En [.NET 8.0.33, Microsoft.JSInterop.ts](https://github.com/dotnet/aspnetcore/blob/v8.0.33/src/JSInterop/Microsoft.JSInterop.JS/src/src/Microsoft.JSInterop.ts#L652-L658),
`createJSCallResult` convierte un retorno `JSObjectReference` mediante
`createJSObjectReference(returnValue)`. Los tests reproducen esa conversión con
tokens `{ __jsObjectId: id }` y comprueban la liberación del mapa, su reemplazo
con las coordenadas elegidas y la retirada del listener de búsqueda. No cambian
la selección, clic/arrastre, generaciones, proveedor ni fallback.

La aceptación visual posterior a esta corrección sigue pendiente: recarga sin
caché, selecciona un resultado y comprueba que el marcador aparece o cambia de
punto sin el error de `dispose`. Los tests no constituyen esa prueba en navegador.

## Proveedor, privacidad y operación

Leaflet dibuja mapas, pero no provee imágenes, búsqueda de direcciones ni rutas.
La versión **1.9.4** está vendorizada localmente con licencia BSD-2-Clause en
`LogisticoWebAPI.Frontend/wwwroot/lib/leaflet/`; consulta `PROVENANCE.md` para
URLs fijadas y hashes SHA-256. No hay ejecución remota de Leaflet desde CDN,
instalación npm/NuGet ni cambios de versiones del proyecto (.NET 8 / C# 12).
**Risk: item 5 — nueva dependencia frontend Leaflet**; requiere seguimiento de
avisos y revisión independiente antes de entrega.

Los ajustes públicos `EventMap` en `wwwroot/appsettings.json` controlan `TileUrl`,
`Attribution` y `MaxZoom`. No almacenes credenciales en ese archivo público. El
valor inicial es `https://tile.openstreetmap.org/{z}/{x}/{y}.png`, zoom máximo 19,
con atribución visible y enlace al copyright de OpenStreetMap. La atribución es
HTML de configuración confiable, nunca texto del evento. Al cambiar proveedor,
respeta su licencia, atribución, zoom y política de uso. La CSP existente permite
imágenes HTTPS; no se amplía para ejecutar código remoto del proveedor.

El mapa solicita imágenes externas al abrir el selector o expandir una ubicación;
al desplazarse o ampliar solicita las imágenes correspondientes. El proveedor
recibe la IP, el referente habitual del navegador y las teselas que describen la
zona consultada. Se conserva el caché y referente normales del navegador: no hay
proxy, precarga masiva, descarga sin conexión ni caché offline especial. Google
recibe las coordenadas al seguir el enlace externo. Los tests usan un adaptador
Leaflet simulado y no generan tráfico automatizado a OpenStreetMap.

Las teselas estándar de OSM son un servicio comunitario de mejor esfuerzo, **sin
SLA** y sujeto a https://operations.osmfoundation.org/policies/tiles/. Úsalas solo
para tráfico interactivo modesto acorde con esa política. Antes de producción,
evalúa volumen y concurrencia, cobertura/detalle local, privacidad, condiciones,
cuotas, presupuesto y necesidad de SLA; configura un proveedor compatible si el
tráfico lo exige. No se ha contratado ni elegido un servicio de pago.

### Búsqueda explícita con Nominatim (S15–S16)

`GET /api/events/locations/search?query=...` requiere JWT con rol `Admin` o
`SuperAdmin`, los roles de Crear/Editar Evento. No es un proxy público genérico.
El controlador de eventos existente exige JWT pero no declara esos roles en sus
rutas de escritura; esta tarea no cambia esa arquitectura ni amplía sus permisos.
La consulta recortada debe tener de 3 a 100 caracteres (400 si no); devuelve una
lista de `{ label, latitude, longitude }`, hasta cinco resultados, o lista vacía.
Fallo/malformación del proveedor: 502; timeout: 504. Las pantallas de lectura no buscan.

El backend usa `https://nominatim.openstreetmap.org/search`, `format=jsonv2`,
`limit=5`, `accept-language=es`, consulta escapada y User-Agent
`LogisticoWebAPI/1.0 (event-place-search)`. El timeout externo es 8 segundos;
la cancelación de una solicitud se respeta en cola y durante la llamada. No hay
reintentos, consultas masivas ni prefetch. Se valida tamaño de respuesta (64 KiB),
lista/etiquetas y coordenadas finitas dentro de rango antes de cachear.

El servicio singleton serializa **todas** las consultas y separa el inicio de las
llamadas externas al menos un segundo con reloj monotónico, incluso después de
un fallo o cancelación durante el envío. Para no confundir una marca anterior al
envío con el inicio real del proveedor, espera conservadoramente un segundo desde
la finalización del intento anterior (incluida la lectura de respuesta). Redondea
las esperas fraccionarias hacia arriba y vuelve a comprobar el plazo monotónico
tras cada espera; no depende de la precisión de un único temporizador. Esto puede
reducir la frecuencia por debajo de una llamada por segundo; no hay SLA de latencia.
Los aciertos de caché, duplicados y cancelaciones antes de enviar no consumen otro
turno ni reinician ese plazo. Caché en memoria de hasta 128 consultas durante 10 minutos, normalizadas
por espacios exteriores/mayúsculas; incluye resultados vacíos válidos. Una segunda
comprobación dentro de la cola evita llamadas duplicadas concurrentes.
**Se requiere UNA instancia de backend para este límite de aplicación.** Varias
réplicas/procesos deben usar un limitador coordinado o cambiar de servicio antes
de producción; el limitador en memoria NO ofrece seguridad distribuida.

Configura `EventLocationSearch:BaseUrl` exclusivamente en configuración confiable
del backend (por ejemplo variable `EventLocationSearch__BaseUrl`); se recarga mediante
las opciones de configuración, sin recompilar. Debe ser un endpoint HTTPS compatible
con el formato de búsqueda Nominatim, sin query, fragmento ni credenciales. No admite
URLs aportadas por usuarios ni sigue redirecciones. El caché se separa por proveedor.
No se añaden paquetes, infraestructura distribuida ni proveedores de pago.

Atribución visible junto a resultados: Nominatim / [OpenStreetMap contributors](https://www.openstreetmap.org/copyright).
Cumple https://operations.osmfoundation.org/policies/nominatim/: búsqueda explícita,
sin autocomplete, identificación, caché, atribución y máximo agregado 1 solicitud/segundo.
Es un servicio comunitario de mejor esfuerzo **sin SLA**. Evalúa tráfico, cobertura,
precisión local, privacidad, condiciones, cuotas y presupuesto antes de producción.

Al proveedor se envía solo el texto de consulta como dato del usuario, no JWT,
credenciales ni identificadores de usuario; también recibe la IP del servidor y
la identificación de la aplicación. No introduzcas datos personales/confidenciales.
No se registran consultas en el servicio y se desactiva el logging del HttpClient
externo. Mantén los logs de peticiones ASP.NET/proxy/APM sin URL/query de esta ruta
(por ejemplo categoría `Microsoft.AspNetCore.Hosting.Diagnostics` en Warning),
y no actives trazas de payloads privados. El caché es volátil y se pierde al reiniciar.

## Verificación y límites

- `node --test Logistico_WebAPI/LogisticoWebAPI.Test/eventLocation.test.mjs`:
  clic/arrastre, pares inválidos, set/clear, marcadores obsoletos, solo lectura,
  instancias aisladas, error de teselas, rechazo de callbacks y liberación.
- `dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --filter FullyQualifiedName~EventLocation --nologo`:
  búsqueda con proveedor simulado (sin red externa), JWT/roles, consulta escapada,
  caché acotado/TTL, espaciado concurrente, errores del proveedor, navegación
  invariante, límites/cero/nulos, renderizado y fallback, teclado,
  respuestas/callbacks obsoletos, creación interop pendiente, reconstrucción del DTO y
  EditContext modificado sin alterar dirección, foto u otros campos.
- El renderer determinista no prueba interacción visual real, CSS ni carga de
  teselas reales. No había navegador/runner local disponible; queda pendiente
  verificar en navegador tamaños, atribución, clic/arrastre, teclado y navegación
  crear/editar/listados. En automatización futura se deben simular las teselas.
