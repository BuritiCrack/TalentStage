# Electric Stage Phase 2 — Home and public Auth
Implement only the authorized production UI phase, using existing .NET8/C#12/Tailwind4.3.5 configuration; stop for human visual approval before Phase3.
Base: 0f5cf7a8155d62cfbbaef7697c7ee4064cea0b65; feature branch feat/electric-stage-phase2. Local work-unit commits only; no push/PR/main merge authorized for this phase.

## Specs
S1. User requirement (verbatim):
> REGLA CRÍTICA DE ALCANCE:
> - Ejecuta ÚNICAMENTE la Fase 2.
> - NO modifiques `UserCredential.razor`, `UserDetails.razor`, `EditUser.razor`, `EditUserByAdmin.razor`, `UsersIndex.razor`, `ChangePassword.razor`, ni las carpetas `Pages/Events/`, `Pages/WorkGroups/` o `Shared/EventLocation.razor`.
> - Al terminar la Fase 2, detente, resume exactamente qué archivos cambiaste, cómo probar los flujos visuales y espera mi aprobación antes de pasar a la Fase 3.

S2. User requirement (verbatim):
> IDENTIDAD VISUAL ("Electric Stage" — Opción A: Índigo + Menta):
> - Ya configurada en `Styles/input.css` con Tailwind CSS v4 (`@theme`).
> - Estilo: moderno, juvenil, limpio y luminoso (modo claro primero), esquinas redondeadas (`rounded-2xl` en cards, `rounded-xl` en botones/inputs, `rounded-full` en pills).
> - Tipografía: `Plus Jakarta Sans` (`font-display`) para títulos e `Inter` (`font-sans`) para cuerpo/UI.
> - Colores: `brand-50/100/500/600/700` (índigo) como primario, `accent-400/500` (menta) para acentos/disponibilidad, `surface` (`#f8fafc`), `ink` (`#0f172a`) e `ink-muted` (`#64748b`).

S3. User requirement (verbatim):
> GUÍAS DE `modern-web-guidance` A APLICAR EN ESTA FASE:
> - `guides/forms/forms.md`
> - `guides/forms/autofill-sign-in-form.md` y `guides/forms/autofill-sign-up-form.md`
> - `guides/forms/validate-input-after-interaction.md` y `guides/forms/required-field-feedback.md`
> - `guides/accessibility/accessible-error-announcement.md`
> - `guides/ui-components/card.md`

S4. User requirement (verbatim):
> 1. Rediseña `Pages/Home.razor` (y limpia/retira reglas reemplazadas en `Home.razor.css`):
>    - Hero moderno y juvenil con gradiente suave (`brand-50` hacia blanco), badge tipo pill arriba, título principal en `font-display`, subtítulo legible y CTAs claros (principal en `brand-600`, secundario sutil).
>    - Tarjetas y secciones de información limpias, responsive y con buena jerarquía visual (sin exceso de bordes pesados).

S5. User requirement (verbatim):
> 2. Rediseña las pantallas públicas de `Pages/Auth/` (manteniendo intacta la lógica de sus archivos `.razor.cs`, validaciones, rutas y llamadas a la API):
>    - `Login.razor` (limpia `Login.razor.css`)
>    - `Register.razor`
>    - `RecoverPassword.razor`
>    - `ResetPassword.razor`
>    - `ConfirmEmail.razor` (limpia `ConfirmEmail.razor.css`)
>    - `ResendConfirmationEmailToken.razor` (limpia `ResendConfirmationEmailToken.razor.css`)

S6. User requirement (verbatim):
> 3. En todos los formularios de Auth:
>    - Usa un contenedor visual coherente tipo card centrada sobre fondo `surface` con acento sutil de marca.
>    - Asegura atributos `autocomplete` correctos (`email`, `current-password`, `new-password`, etc.), etiquetas `<label>` asociadas con `for`/`id`, mensajes de error claros y accesibles, y estados de carga visibles en botones de envío.
>    - En `Register.razor`, organiza el formulario en secciones claras (datos personales, ubicación/contacto, seguridad, etc.) para que no se sienta abrumador ni en escritorio ni en móvil.

S7. User requirement (verbatim):
> 4. Conserva intactos los `id`, `data-testid`, nombres de campos, `EditForm`/validaciones y cualquier flujo de `AuthenticationProviderJWT.cs` o navegación.
> 5. Verifica que `npx @tailwindcss/cli` compile `wwwroot/css/app.css`, que `dotnet build` no tenga errores y que las pruebas existentes sigan pasando.

S8. User requirement (verbatim):
> Entregables al terminar:
> - Lista corta de archivos modificados.
> - Comandos ejecutados y resultado del build.
> - Puntos visuales y de experiencia de usuario que debo revisar (en desktop y móvil) antes de aprobar la Fase 3.

## Tasks
T1 | S1-S8 | route: three gentle-ai-worker subunits in parallel (Home; Login/Register; Recovery/Confirmation), disjoint source/test surfaces, context backstop | done (source implementation and focused contracts observed; global checks owned by T4) | commits: 4cc59a61caa698187421727357f40dd10ee56f67 (Home/assets); a552d4fd9d716bcb8fec7388813eb4e880b430df (Login); 236361c7082f6db62dd6d756e7df96940dd0d357 (Recovery/Confirmation); b68ed83d060e609b293c32bb572d61ed0e496048 (Register).
T2 | S1-S3,S5-S8 | dropped: Login/Register execution is grouped under T1's parallel orchestration; scope retained, not cancelled.
T3 | S1-S3,S5-S8 | dropped: Recovery/Confirmation execution is grouped under T1's parallel orchestration; scope retained, not cancelled.
T4 | S1-S8 | route: parent serialized integration, generated CSS/full existing tests/build/scope audit, native ASSESS per work-unit; independent verifier only for an actual named high-risk change | done | commit: 4cc59a61caa698187421727357f40dd10ee56f67 (generated CSS), b68ed83d060e609b293c32bb572d61ed0e496048 (final verified source boundary); checks/checklist in this record.

## Log
L1. User original request (verbatim):
Usa la skill `modern-web-guidance` para continuar con la renovación incremental del frontend de TalentStage en `Logistico_WebAPI/LogisticoWebAPI.Frontend` (Blazor WebAssembly).

REGLA CRÍTICA DE ALCANCE:
- Ejecuta ÚNICAMENTE la Fase 2.
- NO modifiques `UserCredential.razor`, `UserDetails.razor`, `EditUser.razor`, `EditUserByAdmin.razor`, `UsersIndex.razor`, `ChangePassword.razor`, ni las carpetas `Pages/Events/`, `Pages/WorkGroups/` o `Shared/EventLocation.razor`.
- Al terminar la Fase 2, detente, resume exactamente qué archivos cambiaste, cómo probar los flujos visuales y espera mi aprobación antes de pasar a la Fase 3.

IDENTIDAD VISUAL ("Electric Stage" — Opción A: Índigo + Menta):
- Ya configurada en `Styles/input.css` con Tailwind CSS v4 (`@theme`).
- Estilo: moderno, juvenil, limpio y luminoso (modo claro primero), esquinas redondeadas (`rounded-2xl` en cards, `rounded-xl` en botones/inputs, `rounded-full` en pills).
- Tipografía: `Plus Jakarta Sans` (`font-display`) para títulos e `Inter` (`font-sans`) para cuerpo/UI.
- Colores: `brand-50/100/500/600/700` (índigo) como primario, `accent-400/500` (menta) para acentos/disponibilidad, `surface` (`#f8fafc`), `ink` (`#0f172a`) e `ink-muted` (`#64748b`).

GUÍAS DE `modern-web-guidance` A APLICAR EN ESTA FASE:
- `guides/forms/forms.md`
- `guides/forms/autofill-sign-in-form.md` y `guides/forms/autofill-sign-up-form.md`
- `guides/forms/validate-input-after-interaction.md` y `guides/forms/required-field-feedback.md`
- `guides/accessibility/accessible-error-announcement.md`
- `guides/ui-components/card.md`

TAREAS DE LA FASE 2:
1. Rediseña `Pages/Home.razor` (y limpia/retira reglas reemplazadas en `Home.razor.css`):
   - Hero moderno y juvenil con gradiente suave (`brand-50` hacia blanco), badge tipo pill arriba, título principal en `font-display`, subtítulo legible y CTAs claros (principal en `brand-600`, secundario sutil).
   - Tarjetas y secciones de información limpias, responsive y con buena jerarquía visual (sin exceso de bordes pesados).
2. Rediseña las pantallas públicas de `Pages/Auth/` (manteniendo intacta la lógica de sus archivos `.razor.cs`, validaciones, rutas y llamadas a la API):
   - `Login.razor` (limpia `Login.razor.css`)
   - `Register.razor`
   - `RecoverPassword.razor`
   - `ResetPassword.razor`
   - `ConfirmEmail.razor` (limpia `ConfirmEmail.razor.css`)
   - `ResendConfirmationEmailToken.razor` (limpia `ResendConfirmationEmailToken.razor.css`)
3. En todos los formularios de Auth:
   - Usa un contenedor visual coherente tipo card centrada sobre fondo `surface` con acento sutil de marca.
   - Asegura atributos `autocomplete` correctos (`email`, `current-password`, `new-password`, etc.), etiquetas `<label>` asociadas con `for`/`id`, mensajes de error claros y accesibles, y estados de carga visibles en botones de envío.
   - En `Register.razor`, organiza el formulario en secciones claras (datos personales, ubicación/contacto, seguridad, etc.) para que no se sienta abrumador ni en escritorio ni en móvil.
4. Conserva intactos los `id`, `data-testid`, nombres de campos, `EditForm`/validaciones y cualquier flujo de `AuthenticationProviderJWT.cs` o navegación.
5. Verifica que `npx @tailwindcss/cli` compile `wwwroot/css/app.css`, que `dotnet build` no tenga errores y que las pruebas existentes sigan pasando.

Entregables al terminar:
- Lista corta de archivos modificados.
- Comandos ejecutados y resultado del build.
- Puntos visuales y de experiencia de usuario que debo revisar (en desktop y móvil) antes de aprobar la Fase 3.

L2. Exploration my4ueb8m-2-l626: Home363lines with AuthorizeView/role CTAs and ShowLogin must preserve flow. Login/Register do not reference excluded standalone UserCredential; no exception needed. Auth forms already expose existing loading state. ConfirmEmail is NOT an EditForm and has no loading flag; retain existing button callback (no fake spinner/new confirmation business logic). All .razor.cs untouched. Register preserves personal/professional/banking/health/security/photo controls, selects, state-city/image handlers and bindings; group visually without removing fields.
L3. Modern Web Guidance search/retrieve via exact modern-web-guidance1.0.5 succeeded. Explorer fully read retrieved task guidance files C:/Users/jmbur/AppData/Local/Temp/gpmL0ppk/mwg-guide-15588-1798315209790.md (forms/sign-in/sign-up/accessibility,1311lines) and mwg-guide-10684-1798315221378.md (interaction/required/error/card/CSS/responsive,1765lines). Writers must read requested bundled guides at resolved .pi skill paths or matching retrieved sections in full. Blazor DataAnnotations/field-change timing remain authoritative: no new native required/pattern constraints, validation timing changes or JS ARIA/DOM mutations. Use existing EditContext validation state only for presentational errors/ARIA; no API or model changes. Meaningful state must not be faked.
L4. Gentle-design skill loaded: explicitly excludes production-stack implementation, so no unsolicited artboards/canvas/system sync. gentle-ui-design references composition-and-feedback/adaptive-interfaces apply. Existing brand direction already chosen; no product/design question remains.
L5. Preserve unrelated modified .gitignore and odd/tasks/event-location.md and all untracked .pi/,AGENTS.md,unused frontend/wwwroot/css/tailwind.css,odd/evidence/ and other task docs. No blanket stage/clean/stash/restore/reset. Phase1 PR12 open/mergeable:true but unstable at0f5cf7a; do not change it or investigate CI. Prior browser setup failed before probes; do not retry browser, install browser dependencies or equate source checks with visual/runtime proof. Human requested desktop/mobile review checklist; deliver that honestly. No native recovery/retry of historical Phase1 transaction.
L6. Parallel writers edit disjoint page/CSS/Node contract-test paths only, no generated CSS/global tokens/config/.razor.cs/Git operations. They observe a meaningful source/asset-contract RED before visual edits and GREEN afterward, explicitly structural not browser-functional proof; existing public/backend tests cover unchanged logic at serialized integration. No parallel dotnet builds/shared obj contention. Parent runs Tailwind once after all writers finish, focused contracts + existing Node/CSS/.NET suites, build and protected-scope/ID/binding snapshots. Do not commit tests reading Git history or .atl snapshots. No new dependencies/test-framework changes.
L7. Created branch feat/electric-stage-phase2 from0f5cf7a and original-state snapshot .atl/electric-stage-phase2/baseline.json (324 tracked hashes +7 target page sources) before source edits. Visible T1 groups all three parallel writers so exactly one parent task is active; original T2/T3 execution rows are dropped only as redundant tracking, their full required scope is retained under T1. T4 owns serialized compilation/checks, work-unit commits and human handoff. Feature doc has2 active tasks (T1,T4),2 superseded tracking rows; no source changes yet.
L8. Launched disjoint background writers: Home=my4uqeyj-3-3esq; Login/Register=my4uqfcs-4-3qzc; Recovery/Confirmation=my4uqfin-5-g5j1. All read T1/S# by reference and own only named target Razor/CSS + separate dependency-free Node structural tests. No writer compiles .NET/Tailwind or touches Git state. Parent resumes integration automatically after all results, preserving each worker's bounded correction outcome.
L9. Recovery/Confirmation worker my4uqfin-5-g5j1 completed7 owned files (four Razor pages, ConfirmEmail/Resend CSS cleanup, one Node contract script). RED3pass/9fail->GREEN12/12, scope diffcheck0,44 preservation groups passed after EOL normalization,4 .razor.cs unchanged. No fabricated confirmation loading. All compiler/generated-CSS/full-suite/runtime proof deferred; no browser attempt. Other two writers still lack completion receipts, so do not stage/freeze partial concurrent changes or start native review; assess each coherent committed work unit after serialized integration. T1 remains active.
L10. Home worker my4uqeyj-3-3esq completed3 owned files: Home Razor, retired isolated CSS (comment only), seven-contract Node test. RED4pass/3intendedfail -> GREEN7/7; one post-edit test-parser correction round, not a behavior correction. Preserved9hrefs/40authorization-tree tokens/1callback/route+title/full normalized @code/31feature entries. Removed unsupported numeric marketing metrics, no backend/navigation changes. Scope diffcheck0; frontend runtime/zoom/keyboard/contrast not proven. Login/Register writer remains active without completion receipt; keep T1 active and await it, do not poll or run shared builds yet.
L11. Login/Register worker my4uqfcs-4-3qzc completed6 owned files. RED0/6->GREEN6/6,70 markup contracts preserved, both .razor.cs unchanged after EOL normalization; focused diffcheck0. Shared LoadingButton supports CssClass, no helper change; actual emitted theme CSS vars use --tw- prefix. Existing InputImg hidden/click-only upload behavior remains unchanged/out-of-scope, no runtime accessibility claim. All3 writers now have completed receipts;25 aggregate focused source contracts green (7Home+6entry+12recovery). T1 source work done, T4 serialized compile/full suites/scope audit/commits active. Compiler failures, if any, reopen only affected owned unit; no worker budget is reset.
L12. Serialized integration launched as job13: pinned local npx Tailwind compile, all existing/new frontend Node tests, net8 frontend build --no-restore, full existing MSTest suite --no-restore. Await completion; do not poll or claim results before receipt. Independent parent snapshot audit passed312 non-target tracked files byte-for-byte, including all excluded pages/auth code-behind/provider, global theme/package/project files and unrelated dirty tracked files. Scoped diffcheck0 (LF/CRLF advisories only). New/target source changes are bounded to authorized7 pages/isolated styling plus4 test scripts; generated app.css is integration-owned.
L13. Integration job13 exited0: Tailwind4.3.5 compiled in812ms;37 frontend Node contracts passed; net8 frontend build0errors/6warnings; full MSTest378/378,0skips. Four NEW Register CS8603 warnings at91/92/98/99 came from nullable field-identification presentation lambdas; two WorkGroups CS0649/CS0414 warnings are pre-existing/excluded and untouched. All children confirmed completed before continuation. Minimal Register-only correction delegated within original2-round budget to my4v7qur-6-3vsf. First continuation envelope rejected before launch because prose remained in Allowed-edit-surfaces; resubmitted unchanged except canonical heading separator, no worker run/budget consumed by validation failure. No new compiler proof yet. Prior Node selector covered frontend only; separately ran existing Test/eventLocation.test.mjs (outside frontend folder),9/9pass. Aggregate observed Node46/46 (37+9); no CI script tests apply to unchanged CI. Native assessments will bind exact committed work-unit ranges, never partial concurrent candidate state.
L14. Local work-unit boundary Home=4cc59a61caa698187421727357f40dd10ee56f67 (base0f5cf7a),4files/279add+795delete=1074 changed lines. Generated CSS includes the complete Phase2 utility set from already-integrated sources; unused future-unit utilities are passive, and theme/legacy cascade remain unchanged. Delivery stays local on feature branch, no PR/push. The origin/main slice warning includes earlier Phase1 commits: current Phase2 baseline is0f5cf7a, NOT all prior branch history. One honest split pass keeps Home,Login,Recovery workflow,Register coherent with own tests. Home exceeds400 because retiring472-line old CSS plus replacing obsolete markup; splitting CSS from its page/tests would create a noncohesive file-type slice, so report this overage rather than code-golf or invent a repo size exception. Subsequent commits use prior unit as boundary; no accumulated-branch native candidate.
L15. Native ASSESS on Home's committed range returned nativeRisk=unassessable (untracked files need explicit declaration), fallback medium/writerSelfVerification=true/independentVerifier=false, reviewDue not available. No inspection/START/lineage/approval performed, no automatic retry of this unavailable assessment or historical transaction. Functional checks remain valid; no actual named high-risk behavior was introduced (existing auth logic/providers/shared helpers untouched). Keep this outside-view limitation explicit, not a green review claim.
L16. Additional local work-unit boundaries: Login a552d4fd9d716bcb8fec7388813eb4e880b430df (base4cc59a6),3files/124add+265delete=389lines; Recovery236361c7082f6db62dd6d756e7df96940dd0d357 (basea552d4f),7files/240add+503delete=743lines. Recovery's4 small linked email/password screens retain one coherent workflow/test unit; deletion of old inline/CSS bulk explains overage, no artificial file-type slicing or code-golf. No publish/PR/native approval claimed.
L17. Register continuation my4v7qur-6-3vsf completed: four compiler-only ! annotations on nullable Email/PhoneNumber field-identification expressions (no coercion, runtime/validation/IDs/bindings unchanged), extra regression assertion. RED5/6->GREEN6/6, diffcheck0. Original writer budget now2/2used,0remaining. Coordinator may run pending compiler/tests, but any further source correction requires an explicit new bounded human decision; no automatic reroute/limit reset. Compiler warning removal still unverified until final job receipt.
L18. Final job14 launched after all source writers completed: exact npx --no-install @tailwindcss/cli -i ./Styles/input.css -o ./wwwroot/css/app.css --minify; node --test --test-reporter=spec scripts/stageNavigation.test.mjs scripts/test-tailwind.mjs scripts/electric-stage-phase2-{account-recovery,home,login,register}.test.mjs ../LogisticoWebAPI.Test/eventLocation.test.mjs; dotnet build LogisticoWebAPI.Frontend.csproj --no-restore -v minimal; dotnet test ../LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --no-restore -v minimal (cwd frontend). Await final compiler/46Node/378MSTest receipt; no active writer or automatic source corrections remain.
L19. Human visual checklist after successful checks: from frontend run dotnet watch --project ./LogisticoWebAPI.Frontend.csproj run --launch-profile http (expected localhost5058, usual backend running). Review1280px desktop/360-390px mobile/200%zoom: Home hero/card reflow and anonymous/Admin/User CTAs; Login both modal and existing direct route, keyboard tab/focus/autofill/error+busy state; Register7groups/all original selectors/country-state-city/photo fields, error timing only after interaction/submit and new-password autofill; Recover/Resend email with current loading feedback; Reset/Confirm through valid test-account links with existing navigation/modal callbacks. Real submissions only in user's test environment. ConfirmEmail action preserves existing async confirmation, no invented spinner/success state. Existing shared photo upload's click-only behavior remains inherited/out-of-scope and must not be represented as new full keyboard accessibility. Automated rendered/browser/a11y/visual evidence not obtained; human review is required before Phase3.
L20. Final integration job14 exited0: pinned Tailwind4.3.5 compiled829ms; Node46/46,0fail/skip (including existing EventLocation9); net8 frontend build0errors/2warnings, NEW Register CS8603 warnings all gone; full existing MSTest378/378,0fail/skip. Remaining WorkGroupsForm CS0649/WorkGroupCreate CS0414 warnings are pre-existing/excluded, unchanged. Final312 protected tracked hashes exact/no drift; generated app.css identical to first integrated compilation (git diff exit0), no global-theme/package/config/AuthProvider/shared-helper/forbidden-page changes. git diff --check0, EOL advisories only. All writer/compiler checks complete, no worker active or uncertain; no additional source fixes authorized automatically on exhausted Login/Register budget2/2.
L21. Register work-unit boundary b68ed83d060e609b293c32bb572d61ed0e496048 (base236361c),3files/361add+263delete=624changed lines. It is one complete form with its control styles and tests, kept coherent after the one honest slicing pass; no tests/docs/comment compression or fabricated size-policy exception. Phase2 has4 local source units on feat/electric-stage-phase2, no push/PR/main merge; original Phase1 PR12 remains untouched.
L22. Exact changed-file inventory relative to0f5cf7a: frontend Pages/Home.razor,Pages/Home.razor.css; Pages/Auth/Login.razor,Login.razor.css,Register.razor,Register.razor.css,RecoverPassword.razor,ResetPassword.razor,ConfirmEmail.razor,ConfirmEmail.razor.css,ResendConfirmationEmailToken.razor,ResendConfirmationEmailToken.razor.css; wwwroot/css/app.css; scripts/electric-stage-phase2-home.test.mjs,electric-stage-phase2-login.test.mjs,electric-stage-phase2-register.test.mjs,electric-stage-phase2-account-recovery.test.mjs; plus root odd/tasks/electric-stage-phase2.md. Seventeen frontend files + one feature record. All original unrelated tracked modifications/untracked files remain untouched/uncommitted.
L23. Phase2 implementation/checks closed. Risk: none for the authored UI delta (no changed shared logic, contracts, credentials, auth APIs, concurrency or stored data; all protected source byte-identical). Do not claim rendered accessibility/autofill/keyboard proof or native review approval. Native ASSESS was unavailable for untracked declaration and its fallback plan accepted writer verification/no separate verifier; no native retry/START/recovery performed. Human must review desktop/mobile flows perL19 before authorizing any Phase3; do not start Phase3 or publish implicitly.
