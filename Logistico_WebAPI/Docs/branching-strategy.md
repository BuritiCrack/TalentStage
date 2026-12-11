# Estrategia de branching, versionamiento y CI/CD

## 1. Objetivo

Implementar Trunk-Based Development para un proyecto personal, con una única rama principal, integración exclusiva mediante Pull Requests y despliegues a producción exclusivamente a través de tags SemVer. Utilizar un único workflow de GitHub Actions y aplicar el principio **Build Once, Deploy Many**, promoviendo el artefacto validado del commit seleccionado sin recompilar.

Este documento establece los requisitos que el agente de IA debe respetar al implementar o modificar la estrategia. Debe adaptar los pasos de compilación, pruebas y despliegue a la tecnología real del repositorio y conservar las configuraciones existentes que no entren en conflicto con estos requisitos.

## 2. Modelo de branching

- La única rama permanente es `main`, que actúa como trunk y fuente de verdad.
- Las ramas de trabajo se crean desde `main` actualizado y se integran exclusivamente mediante Pull Requests con destino a `main`.
- No crear ramas permanentes `develop`, `release`, `production` ni adoptar GitFlow.
- Mantener las ramas de corta duración (idealmente uno o dos días). Dividir funcionalidades grandes en cambios incrementales y utilizar feature flags cuando corresponda.
- Mantener `main` en estado desplegable.
- Eliminar las ramas de trabajo después del merge.

### 2.1. Nomenclatura de ramas

Formatos:

```text
<type>/<description>
<type>/<scope>/<description>
```

El scope es opcional. Scope y descripción deben usar inglés, minúsculas, dígitos y kebab-case. No usar espacios, dos puntos ni barras adicionales.

| Tipo | Propósito | Ejemplo |
| --- | --- | --- |
| feat | Nueva funcionalidad | feat/user-authentication |
| fix | Corrección de errores | fix/login-validation |
| hotfix | Corrección urgente de producción | hotfix/payment-error |
| build | Compilación y dependencias | build/update-dependencies |
| chore | Mantenimiento | chore/clean-unused-files |
| ci | CI/CD | ci/minimal-deploy-permissions |
| docs | Documentación | docs/update-readme |
| style | Formato sin cambios funcionales | style/format-code |
| refactor | Reestructuración sin cambios funcionales | refactor/user-service |
| perf | Mejora de rendimiento | perf/optimize-queries |
| test | Pruebas | test/user-service-tests |

Ejemplo con scope: `ci/aws/minimal-deploy-permissions`.

Expresión regular obligatoria para validar el nombre de la rama de origen del PR:

```regex
^(feat|fix|hotfix|build|chore|ci|docs|style|refactor|perf|test)/([a-z0-9]+(-[a-z0-9]+)*/)?[a-z0-9]+(-[a-z0-9]+)*$
```

### 2.2. Protección de main

Configurar branch protection o rulesets, según las capacidades del repositorio:

- Prohibir pushes directos, force pushes y eliminación de main.
- Exigir Pull Request y checks de CI satisfactorios antes del merge.
- Checks obligatorios: nombre de rama, título de PR, compilación, pruebas y análisis estático aplicable.
- Mantener historial lineal y permitir exclusivamente Squash and merge.
- Configurar eliminación automática de ramas tras el merge.
- No exigir aprobaciones de terceros mientras el proyecto tenga un único desarrollador.
- No permitir bypass de los requisitos de integración para los flujos ordinarios, incluidos hotfixes.

Si la plataforma o el plan no permiten aplicar una protección, reportar la limitación explícitamente; no simular que está activa.

## 3. Convención de commits y Pull Requests

Utilizar Conventional Commits:

```text
<type>[optional scope]: <description>
```

Ejemplos:

```text
feat(auth): implement jwt authentication
fix(api): handle invalid responses
ci(aws): configure minimal deploy permissions
refactor: simplify repository implementation
docs: update deployment documentation
feat(api)!: change authentication contract
```

Los tipos permitidos son los mismos de las ramas. El scope es opcional; los cambios incompatibles se identifican con `!` o con el footer `BREAKING CHANGE:`.

Validar el título del PR y configurar el Squash and merge para que el mensaje del commit resultante conserve dicho título. No confundir la sintaxis de Conventional Commits con la de nombres de ramas.

## 4. Versionamiento y tags

Aplicar Semantic Versioning 2.0.0. Los tags desplegables usan el formato `vMAJOR.MINOR.PATCH`:

- MAJOR: cambios incompatibles en el contrato público.
- MINOR: funcionalidad compatible.
- PATCH: corrección compatible.

Ejemplos válidos: `v1.0.0`, `v1.2.0`, `v1.2.1`.

Regex de validación estricta:

```regex
^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$
```

- Solo tags de versiones estables pueden desplegar a producción.
- Tags alpha, beta, RC, con metadatos de build, formatos incorrectos o ceros a la izquierda no son desplegables.
- Recomendar tags anotados; resolver siempre el SHA del commit real, no el SHA del objeto tag.
- Los tags publicados son inmutables: prohibir modificación y eliminación.
- Restringir la creación de tags de release a identidades autorizadas.
- Un tag debe apuntar a un commit del historial de main que tenga un artefacto válido.
- No crear automáticamente tags en cada merge: la publicación del tag representa la decisión explícita de liberar una versión.

## 5. Pipeline único de CI/CD

Mantener toda la orquestación en un único workflow:

```text
.github/workflows/ci-cd.yml
```

No dividir CI y CD en workflows independientes. Usar jobs, condiciones y dependencias para ejecutar únicamente las etapas necesarias de acuerdo con el evento.

```yaml
name: CI/CD

on:
  pull_request:
    branches:
      - main
  push:
    branches:
      - main
    tags:
      - 'v*'
```

El filtro `v*` es un filtro de eventos, no una validación SemVer. Validar la expresión regular estricta antes de desplegar. Los eventos de eliminación de tags nunca deben desplegar.

| Evento | Validación | Build y pruebas | Artefacto | Deploy |
| --- | --- | --- | --- | --- |
| Pull Request hacia main | Sí | Sí | No publicar candidato | No |
| Push a main por merge | Sí | Sí | Publicar candidato por SHA | No |
| Push de tag SemVer válido | Validar tag, SHA y procedencia | No | Recuperar candidato existente | Solo PROD |

### 5.1. Jobs propuestos

| Job | Evento | Responsabilidad |
| --- | --- | --- |
| validate-branch | pull_request | Validar rama de origen y título del PR |
| validate-code | pull_request, push a main | Lint, análisis estático y otras validaciones |
| build | pull_request, push a main | Restaurar, compilar y ejecutar pruebas |
| publish-artifact | push a main | Empaquetar y publicar el artefacto validado |
| validate-release | push de tag | Validar SemVer, commit y procedencia |
| retrieve-artifact | push de tag | Seleccionar y verificar el artefacto exacto |
| deploy-production | push de tag | Desplegar el artefacto sin recompilar |

Los nombres de jobs son orientativos. Se pueden agrupar etapas de compilación, pruebas y publicación en un mismo job para conservar los archivos generados en el mismo runner. Si se usan jobs separados, transferir explícitamente los archivos: los sistemas de archivos de los runners no se comparten. No repetir la compilación para publicar un artefacto.

Asegurar que las dependencias entre jobs condicionados no hagan que se omitan accidentalmente los checks obligatorios o el despliegue. No usar condiciones que permitan ignorar fallos.

## 6. Generación y retención de artefactos

Al integrarse código en main:

1. Ejecutar validaciones, compilación y pruebas sobre el SHA resultante del merge (no sobre el SHA de la rama del PR).
2. Generar el paquete final desplegable.
3. Publicarlo solo si las validaciones requeridas fueron exitosas.
4. Identificarlo mediante el SHA completo del commit.
5. Guardarlo en GitHub Actions durante un máximo de 15 días desde su publicación.

Convención:

```text
build-<commit-sha>
```

Ejemplo de parámetros para la acción oficial de upload:

```yaml
with:
  name: build-${{ github.sha }}
  path: ./publish
  retention-days: 15
  if-no-files-found: error
  overwrite: false
```

Adaptar la ruta al proyecto real. Fijar las acciones de terceros y oficiales a revisiones verificadas e inmutables cuando sea posible.

Registrar SHA, identificador de ejecución (run ID), identificador del artefacto, fecha de publicación, expiración y checksum/digest. El artefacto de release debe ser inmutable. No seleccionar artefactos por nombre sin verificar su ejecución de origen. En caso de reintentos, evitar sobrescribir el artefacto ya publicado y no utilizar reintentos tardíos para extender artificialmente la ventana original de publicación.

## 7. Despliegue a producción

El único ambiente desplegable es `production`.

Cuando se publique un tag:

1. Verificar que el evento es la publicación de un tag de release y que este cumple SemVer estable.
2. Resolver el SHA completo del commit al que apunta el tag (incluidos los tags anotados).
3. Obtener el historial necesario y verificar que el commit pertenece a `origin/main`; por ejemplo, mediante `git merge-base --is-ancestor <sha> origin/main`.
4. Consultar las ejecuciones del workflow `ci-cd.yml` filtradas por:
   - workflow esperado;
   - `event=push`;
   - `branch=main`;
   - `head_sha=<sha>`;
   - conclusión `success`.
5. Localizar el artefacto `build-<sha>` no expirado dentro de la ejecución válida. Resolver inequívocamente su ID y run ID. Si hay ambigüedad de procedencia, bloquear el despliegue.
6. Descargarlo mediante la API de GitHub Actions o la acción oficial de descarga, indicando el run ID y un token con permiso de lectura de Actions.
7. Comprobar la identidad y la integridad del paquete. Usar un digest/checksum verificable y abortar si no coincide. No depender solo de advertencias de la herramienta de descarga.
8. Desplegar los bytes validados del artefacto original **sin recompilar, volver a publicar desde el código fuente ni utilizar el artefacto más reciente como sustituto**.
9. Ejecutar verificaciones posteriores al despliegue y registrar el tag, SHA, run ID de origen, ID del artefacto y resultado del despliegue.

Ejemplo de consulta de ejecuciones (esquema, adaptar al repositorio):

```bash
gh api --method GET \
  "repos/$GITHUB_REPOSITORY/actions/workflows/ci-cd.yml/runs" \
  -f branch=main -f event=push -f status=success -f head_sha="$COMMIT_SHA"
```

Un tag puede apuntar a un commit anterior al HEAD de main, siempre que esté integrado en main y tenga un artefacto elegible. No usar el HEAD actual de main como fuente del despliegue.

### 7.1. Seguridad y control de concurrencia

- Aplicar permisos mínimos al GITHUB_TOKEN por job (por ejemplo, `contents: read` y `actions: read` solo donde se necesiten).
- Restringir `id-token: write`, el ambiente `production` y la autenticación OIDC hacia AWS al job de despliegue autorizado.
- Configurar en AWS una trust policy OIDC específica para el repositorio y el contexto autorizado de producción; proteger el ambiente y limitar los tags permitidos. Si el plan no permite ese control, reportar la limitación antes de habilitar el despliegue.
- Los jobs de PR y compilación no deben recibir credenciales de producción.
- Validar entradas de eventos como datos, no interpolarlas directamente como código de shell.
- Serializar los despliegues a producción mediante un grupo de concurrencia compartido; no cancelar un despliegue en curso. No asumir que esto garantiza orden FIFO o que retiene todas las ejecuciones pendientes.
- Fallar de forma segura ante cualquier validación incorrecta. No conceder credenciales productivas antes de superar los checks de release.

## 8. Fallos y casos límite

| Caso | Resultado esperado |
| --- | --- |
| PR desde rama inválida | Check fallido; impedir merge |
| PR o push a main con pruebas fallidas | No publicar candidato |
| Tag inválido | No desplegar |
| Tag en commit ajeno a main | No desplegar |
| Build de main pendiente | No desplegar; esperar de forma acotada o reejecutar el job de release después |
| Artefacto inexistente o expirado | Bloquear; no recompilar automáticamente |
| Artefacto de PR u otro commit | Rechazar |
| Ejecución de origen fallida | Rechazar |
| Digest incorrecto | Rechazar |
| Tag publicado previamente | No modificarlo; reintentar la ejecución original cuando corresponda |
| Fallo en producción | Registrar y aplicar el procedimiento de recuperación autorizado |

Si expiró el artefacto, liberar un nuevo candidato integrado, validado y empaquetado por el flujo regular de main. No mover el tag ni generar un build sustituto dentro del flujo de despliegue.

## 9. Hotfixes y rollback

- Los hotfixes nacen desde main, usan `hotfix/<description>`, pasan los mismos checks y se integran mediante PR.
- Publicar un nuevo tag SemVer después del merge y de la generación exitosa del artefacto.
- No saltar validaciones para una corrección urgente.
- Tener presente que un hotfix desde main puede incluir cambios aún no desplegados. Usar feature flags y mantener main desplegable.

La retención de 15 días limita la disponibilidad del artefacto original de GitHub Actions. Si se necesita rollback más allá de este plazo, se recomienda conservar separadamente los paquetes efectivamente liberados en almacenamiento de releases inmutable (por ejemplo, S3 o ECR según la arquitectura), sin prolongar la retención de candidatos.

Esta retención independiente es una recomendación pendiente de definir, no una autorización para crear nueva infraestructura o agregar otro workflow. Cualquier mecanismo de rollback debe respetar la política de despliegue por tags y reutilizar exactamente el artefacto original; por ejemplo, reejecutar una ejecución de release autorizada si el paquete sigue disponible. No mover ni reutilizar un tag para señalar otro commit. Revisar compatibilidad de migraciones antes de revertir.

## 10. Flujo de trabajo de ejemplo

```bash
git switch main
git pull --ff-only origin main
git switch -c ci/minimal-deploy-permissions

# Realizar los cambios
git add .
git commit -m "ci: configure minimal deploy permissions"
git push -u origin ci/minimal-deploy-permissions

# Crear PR, esperar checks y ejecutar Squash and merge.
# Esperar a que el workflow de main publique el candidato exitosamente.

git switch main
git pull --ff-only origin main
git tag -a v1.1.0 <commit-sha-validado> -m "Release v1.1.0"
git push origin v1.1.0
```

La publicación del tag activa una nueva ejecución del mismo workflow. Esa ejecución recupera el artefacto de la ejecución anterior asociada al SHA y lo despliega.

## 11. Criterios de aceptación para el agente

- [ ] Existe un único workflow de CI/CD para orquestar esta estrategia.
- [ ] main solo admite integración mediante PR con los checks requeridos.
- [ ] Se valida la nomenclatura de ramas y títulos de PR.
- [ ] Solo se permite Squash and merge y se eliminan las ramas integradas.
- [ ] El PR ejecuta CI pero no publica un candidato de producción ni despliega.
- [ ] El merge a main genera y publica un artefacto validado por SHA con retención de 15 días.
- [ ] Un merge a main nunca despliega a producción.
- [ ] Únicamente un tag SemVer estable, autorizado y asociado a main puede activar un despliegue.
- [ ] Se recupera el artefacto exacto de una ejecución exitosa de main, incluso cuando hay commits posteriores.
- [ ] No se recompila durante el despliegue.
- [ ] Un artefacto inexistente, expirado o de origen incorrecto bloquea el despliegue.
- [ ] Los permisos de producción se restringen al job de despliegue.
- [ ] Las versiones y artefactos son inmutables y los despliegues tienen trazabilidad.
- [ ] Se comprueban los escenarios positivos y negativos sin realizar despliegues reales de prueba a producción.

## 12. Instrucciones de implementación

Antes de modificar el proyecto, inspeccionar su estructura, instrucciones locales, workflows, comandos de build/test y mecanismo de despliegue existente. Reutilizar componentes existentes y evitar introducir servicios, ambientes o dependencias innecesarios. No crear tags, fusionar PRs ni ejecutar despliegues reales sin autorización específica. Informar las reglas que requieren configuración externa (protección de ramas/tags, ambiente e IAM) y comprobar cuáles pudieron aplicarse.

## Referencias

- Git: https://git-scm.com/docs/git-check-ref-format
- Conventional Commits: https://www.conventionalcommits.org/en/v1.0.0/
- SemVer: https://semver.org/
- GitHub Actions - workflow runs: https://docs.github.com/en/rest/actions/workflow-runs
- GitHub Actions - artifacts: https://docs.github.com/en/rest/actions/artifacts
- GitHub upload-artifact: https://github.com/actions/upload-artifact
- GitHub download-artifact: https://github.com/actions/download-artifact
