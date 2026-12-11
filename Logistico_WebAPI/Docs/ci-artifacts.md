# CI y candidatos por SHA, sin despliegue

El único workflow es [ci-cd.yml](../../.github/workflows/ci-cd.yml). Valida PRs y publica candidatos de `main`; **ningún evento despliega**. La decisión humana posterior sobre hosting sustituye, por ahora, las etapas de release del [documento original](branching-strategy.md), que se conserva sin cambios. El punto 7.1 está fuera de esta implementación: no se configura OIDC, IAM, ambiente ni concurrencia.

## Ruta rápida

1. Para trabajo futuro, partir de `main` actualizado y crear una rama corta `<type>/<description>` o `<type>/<scope>/<description>`.
2. Abrir PR hacia `main` con título Conventional Commit; corregir los checks antes del Squash and merge.
3. Tras la integración, revisar la ejecución **CI/CD** y su resumen **Verified candidate**. Un candidato sólo es validado si la ejecución completa termina correctamente.
4. Conservar el recibo para identificar el paquete exacto. No crear un tag para desplegar: incluso `v1.0.0` falla explícitamente hasta definir hosting.

| Evento | Validación y compilación | Candidato | Despliegue |
| --- | --- | --- | --- |
| PR hacia `main`, incluida edición del título | Rama, título, pruebas del helper, build, analizadores y pruebas .NET | Ninguno | No |
| Push no eliminado a `main` | Helper, build, analizadores y pruebas .NET | `build-<SHA completo>`, primer intento solamente | No |
| Push de tag `v*`, incluido borrado | Job de bloqueo explícito; sin build | Ninguno | Bloqueado con error |

Los filtros `v*` no validan SemVer. Como todos los tags están bloqueados, no se implementa validación de release, descarga de candidatos ni integración productiva ficticia. Los tags ajenos al filtro tampoco tienen ruta de despliegue.

## Stages y dependencias

GitHub Actions representa los stages como jobs independientes, no como pasos dentro de un mismo job:

```text
PR / main:  1. Validation → 2. Build, test and package
Tag v*:     3. Deploy (blocked until hosting is selected) → error explícito
```

| Stage | Responsabilidad | Dependencia |
| --- | --- | --- |
| `validate` | Convenciones de rama/título en PR, pruebas del helper/workflow y guard inicial de candidatos en `main` | Ninguna |
| `build` | Compilación, analizadores y pruebas .NET; empaquetado y publicación del candidato sólo en `main` | `needs: validate` |
| `deployment-blocked` | Rechazar tags sin compilar, descargar artefactos ni desplegar | Independiente: debe fallar aunque los stages de CI no apliquen al tag |

Si la validación falla o se cancela, Build no comienza. Cada job tiene su propio runner: no se presupone que comparten disco. La compilación y el empaquetado permanecen juntos para reutilizar exactamente los binarios compilados, sin transferir `bin/obj` ni recompilar. Publicar un artefacto de Actions **no es desplegar**. No se agrega un stage vacío que finja un despliegue exitoso.

El futuro despliegue, una vez autorizado el hosting, deberá consumir el candidato existente por SHA, nunca reconstruirlo. Ese diseño sigue diferido: por ahora los PRs y pushes a `main` omiten Deploy, mientras que los tags ejecutan su bloqueo explícito.

## Checks y convenciones

Los checks que se deben exigir en GitHub son **1. Validation** y **2. Build, test and package**. Sustituyen los nombres anteriores **Branch and PR title** y **Build, tests and static analysis**: si ya estaban configurados como obligatorios, hay que actualizar las protecciones externas antes de integrar. Este cambio no modifica los ajustes del repositorio. Un fallo impide que ese job termine satisfactoriamente. No hay `continue-on-error`.

Tipos admitidos: `feat`, `fix`, `hotfix`, `build`, `chore`, `ci`, `docs`, `style`, `refactor`, `perf`, `test`.

- Rama: regex exacta del documento original, scope opcional, minúsculas/dígitos y kebab-case. Ejemplos: `feat/user-authentication`, `ci/aws/minimal-deploy-permissions`. Se rechazan barras adicionales, espacios y guiones vacíos.
- Título: `<type>[optional scope][!]: <description>`. Ejemplos: `fix(api): handle invalid responses`, `feat(api)!: change authentication contract`. La descripción no puede estar vacía. No es la sintaxis de una rama.
- Las entradas del PR se leen como JSON desde `GITHUB_EVENT_PATH`, nunca como código shell.

Se usa Ubuntu para permitir pruebas de enlaces simbólicos de directorio sin elevación. Se compila una sola vez la solución .NET 8 en `Release`, con `EnableNETAnalyzers=true`, `RunAnalyzersDuringBuild=true`, `AnalysisLevel=8.0` y `CodeAnalysisTreatWarningsAsErrors=true`. Los diagnósticos de analizadores habilitados bloquean el build; no se impone un nuevo baseline de formato ni se convierten indiscriminadamente todos los warnings del compilador o NuGet en errores. Las pruebas usan `--no-build --no-restore -c Release`.

Backend y frontend se publican secuencialmente con esa misma configuración y `--no-build --no-restore`. Compilación, pruebas .NET y empaquetado ocurren en el stage Build para reutilizar los binarios; Validation corre antes en otro runner. No existe job de publicación que recompile. No se ejecutan la aplicación, SQL, SeedDb ni servicios productivos. No se inyectan secretos de producción en build o publish.

## Identidad y retención

El paquete final contiene `backend/`, `frontend/` y `manifest.json`. El manifiesto registra el SHA completo, el run ID y SHA256 de cada archivo final de ambos componentes, incluidos archivos ocultos. Se rechazan componentes vacíos y enlaces/archivos especiales dentro de ellos. El manifiesto se crea de forma exclusiva, sin reescritura.

`actions/upload-artifact` publica con `retention-days: 15`, `overwrite: false` e `if-no-files-found: error`. El resumen verificado combina los outputs oficiales con `GET /repos/{owner}/{repo}/actions/artifacts/{artifact_id}`:

| Campo del recibo | Verificación |
| --- | --- |
| `sha`, `runId`, `name` | SHA completo y ejecución actual de push a `main`; nombre exacto `build-<sha>` |
| `artifactId` | ID exacto devuelto por upload y por la API |
| `createdAt`, `expiresAt` | Fechas reales de API, expiración posterior y ventana máxima de 15 días |
| `digest` | SHA256 del archivo comprimido oficial, coincidente entre output y API |

Se verifica además que el artefacto no esté expirado y que `workflow_run.id`, `head_sha` y `head_branch` correspondan al origen esperado. Metadatos ausentes, incorrectos o errores de API fallan de forma cerrada; no se sustituye el origen por una estimación. El digest del ZIP y los hashes por archivo tienen propósitos distintos y no deben confundirse. El ID/fecha de publicación sólo se conocen después de subir, por eso el recibo está en el resumen, no dentro del manifiesto previo.

Si upload termina pero la verificación posterior falla, puede quedar un artefacto publicado **no validado**: esa ejecución fallida no acredita un candidato válido. No se elimina ni reemplaza automáticamente; integrar un nuevo commit en `main`.

### Reintentos y duplicados

- `run_attempt > 1` nunca publica, aunque el primer intento haya fallado antes de upload. Recuperación: nuevo commit integrado y validado en `main`; no reejecución tardía para renovar fechas.
- Antes del build y de nuevo inmediatamente antes de upload, se consulta el listado de artefactos del repositorio por nombre, recorriendo las páginas de 100. Un duplicado encontrado, incluso expirado, bloquea la publicación. Respuestas incompletas o cambiantes también la bloquean.
- `overwrite: false` evita reemplazos dentro de una ejecución; **no garantiza por sí solo inmutabilidad entre ejecuciones**. La consulta no es una reserva atómica: no cubre una carrera entre dos primeras ejecuciones del mismo SHA ni artefactos ya borrados de la API. Se requiere mantener las protecciones externas de `main` y no generar ejecuciones alternativas para el mismo SHA. No se promete un registro permanente de unicidad ni almacenamiento inmutable externo.
- La API puede aplicar una retención menor por política del repositorio; se registra la expiración real, nunca se amplía manualmente. Tras expirar, generar otro candidato desde un nuevo commit, no recompilar en un flujo de release.

Las llamadas sólo leen la API oficial y usan el token de Actions, sin modificar permisos por workflow. Si las restricciones existentes no permiten leer artefactos, el guard falla; no se relajan automáticamente los ajustes del repositorio.

## Comprobación local

Desde la raíz, con Node 24 y SDK .NET compatible con net8.0:

```bash
node --test .github/scripts/ci.test.mjs .github/scripts/ci-workflow.test.mjs
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
dotnet test Logistico_WebAPI/Logistico_WebAPI.sln --no-build --no-restore -c Release
dotnet publish Logistico_WebAPI/LogisticoWebAPI.Backend/LogisticoWebAPI.Backend.csproj --no-build --no-restore -c Release
dotnet publish Logistico_WebAPI/LogisticoWebAPI.Frontend/LogisticoWebAPI.Frontend.csproj --no-build --no-restore -c Release
git diff --check
```

Sin `-o`, las publicaciones locales quedan en `bin/Release/.../publish`, ignorado por Git. En CI el candidato vive en `runner.temp`. `CANDIDATE_DIR` se define en el `env` de los pasos de publicación y manifiesto: GitHub permite el contexto `runner` allí, pero no en `jobs.<job>.env`. Los tests del helper usan temporales del sistema con limpieza en teardown y fixtures de API; no suben artefactos reales. `node .github/scripts/ci.mjs help` enumera los comandos. `guard` requiere contexto GitHub y token de lectura; `manifest` usa `CANDIDATE_DIR`; `metadata` usa `ARTIFACT_ID`, `ARTIFACT_DIGEST` y `GITHUB_STEP_SUMMARY`. No ejecutar manualmente estos comandos con credenciales productivas.

Para validar la sintaxis y disponibilidad de contextos de GitHub antes del push, usar [actionlint](https://github.com/rhysd/actionlint) 1.7.7:

```bash
actionlint -shellcheck= -pyflakes= .github/workflows/ci-cd.yml
```

Este comando valida el workflow, incluidos los contextos de expresiones; no ejecuta jobs ni sube artefactos. Los flags desactivan únicamente las integraciones externas de ShellCheck y Pyflakes, no la validación de GitHub Actions.

## Configuración externa pendiente (no aplicada ni verificable aquí)

No hay `gh` disponible ni autorización para modificar ajustes remotos. Este archivo y el workflow **no activan** las siguientes reglas:

- [ ] Proteger `main`: PR obligatorio, prohibir push directo/force-push/borrado, historial lineal y checks **1. Validation** y **2. Build, test and package**. Sin bypass ordinario, incluidos hotfixes; sin exigir aprobación ajena para un único desarrollador.
- [ ] Permitir sólo Squash and merge, conservar el título del PR como mensaje resultante y activar eliminación automática de ramas integradas.
- [ ] Proteger tags publicados contra modificación/borrado y restringir su creación a identidades autorizadas. Recomendar tags anotados cuando se autorice liberar.
- [ ] Comprobar disponibilidad de estas reglas según plan y permisos, lectura de Actions API y política de retención. Reportar cualquier limitación real.
- [ ] Decidir hosting y autorizar por separado el futuro diseño de release, ambiente e IAM. No se crea configuración de esos sistemas en esta unidad.

La topología actual tampoco se migra automáticamente: `origin/main` estaba cacheado en el commit inicial y la aplicación existente llevaba 129 commits adicionales. Esta rama parte de `18d8119` para conservarla. Integrar esa historia a `main` y planificar el PR de migración es una decisión manual posterior; no se ha hecho fetch/merge/reset ni se afirma que las protecciones ya estén activas.

## Límites de la entrega

Las acciones oficiales están fijadas a SHAs inmutables comprobados mediante `git ls-remote` contra sus repositorios oficiales (refs `v4`); actualizar un pin exige volver a comprobar el upstream y ejecutar los tests. La validación local no sustituye una ejecución real de GitHub Actions: upload, disponibilidad de metadatos y política remota quedan pendientes de verificación independiente. Los commits y ramas locales se organizan en cortes revisables. No se publican ramas ni se crean tags, PRs, releases, infraestructura o despliegues sin autorización específica.
