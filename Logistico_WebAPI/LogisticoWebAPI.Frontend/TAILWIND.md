# Electric Stage — Tailwind CSS v4 (opt-in)

`Styles/input.css` builds to **`wwwroot/css/app.css`**. Electric Stage now styles the
global shell/navigation/account controls and reusable UI primitives only; business
pages and authentication logic remain unchanged. Modern Web Guidance informs the responsive layout,
readable font fallbacks, keyboard behavior and contrast choices.

## Requirements

- Node.js **20 or newer** (required by `@tailwindcss/oxide`); use a supported Node LTS.
  The installation was verified with Node **24.12.0**, npm **11.6.2**.
- `tailwindcss` and `@tailwindcss/cli` remain pinned to **4.3.5** in the existing
  package files. Do not upgrade implicitly or omit optional native dependencies.
- New Tailwind styling targets **Safari 16.4+, Chrome 111+, Firefox 128+**.
  No legacy-browser polyfill is installed.
- Blazor remains **net8.0**; no .NET packages, MSBuild targets or CI changes.

## Build, watch and run Blazor

From `Logistico_WebAPI/LogisticoWebAPI.Frontend/`, use two terminals:

```sh
# Terminal 1: initial minified output, then continuous CSS updates (Ctrl+C to stop)
npm run build:css
npm run watch:css
```

```sh
# Terminal 2: Blazor development server
dotnet watch --project ./LogisticoWebAPI.Frontend.csproj run
```

Before delivery, stop the CSS watcher and run:

```sh
npm run test:css
npm run build:css
npm ls --depth=0
dotnet build ./LogisticoWebAPI.Frontend.csproj
```

For a fresh checkout, install the locked tooling with `npm ci --ignore-scripts`.
The CLI's platform-specific optional packages (Oxide, Lightning CSS and watcher)
provide native binaries; do not omit them. The verified Windows environment works
with lifecycle scripts disabled. Investigate a missing platform binary explicitly
rather than silently enabling arbitrary install scripts.

`app.css` is the checked-in, minified Blazor static asset. Rebuild and include it
whenever source class strings or input styles change. **`dotnet build` and publish
do not regenerate CSS or invoke npm.** Existing publish uses the checked-in output
without Node. `node_modules/` remains ignored in the frontend's `.gitignore`.

## Temporary Bootstrap compatibility

`wwwroot/css/legacy-app.css` preserves the original app.css bytes, including loading,
validation, button, link and error styles. The input imports it **without a layer**;
the CLI bundles/minifies those rules into app.css, so the browser needs no additional
legacy stylesheet request. Do not hand-edit generated app.css. Keep legacy styles
until the separately authorized cleanup, not during this phased migration.

The host keeps app.css in its original position after Bootstrap and before Leaflet.
Blazor isolated styles, icon stylesheets, Leaflet's local stylesheet/integrity and
all scripts retain their relative order. The old redundant tailwind.css link is
removed. `Styles/tailwind.css` remains as a forwarding import of input.css, avoiding
a second configuration. The earlier generated `wwwroot/css/tailwind.css` is retained
as an unused installation artifact, not regenerated or loaded.

Both Tailwind imports use `prefix(tw)`. Preflight is deliberately **not imported**:
no new reset of existing controls, margins or headings is added. Original legacy
reset-like declarations are retained, not mistaken for new Preflight. Normal
unlayered Bootstrap/legacy/isolated rules outrank layered Tailwind utilities on the
same property. Inspect that cascade when mixing styles; utilities are not promised
to override existing Bootstrap classes. Prefer opt-in classes on new components
and scoped component CSS rather than global element overrides.

## Theme and source detection

The exact Electric Stage palette and display/UI font stacks live in `@theme static`
in input.css. `static` emits all tokens even before components use them. Source
names such as `--color-brand-600` become **`--tw-color-brand-600`** in the generated
CSS; likewise use `var(--tw-font-display)` or `var(--tw-font-sans)` from scoped CSS.
Google Fonts loads Plus Jakarta Sans and Inter with `display=swap`; the stacks fall
back to UI/system sans-serif when offline or blocked. Loading fonts alone does not
change untouched pages' legacy typography.

Use complete, static **`tw:`** class names, with the prefix before variants:

```html
<div class="tw:bg-brand-50 tw:text-brand-700 tw:rounded-2xl tw:font-display">...</div>
<button class="tw:rounded-xl tw:font-sans tw:hover:bg-brand-100">...</button>
<span class="tw:rounded-full">...</span>
```

The same literals may appear in `.razor.cs` or `.cs`. Do not construct fragments
like `"tw:bg-" + color`; map values to complete class strings. Examples in this
document are not safelisted into production. Use brand-700 on brand-50 for text;
menta accents are not automatically suitable as small text on white. Check actual
contrast and provide non-color state cues when adopting the theme.

Automatic detection is disabled with `source(none)`. Explicit `@source` paths,
relative to input.css, scan root `.razor`/`.cs`, nested `.razor`/`.cs` in **Pages,
Shared and Layout** (including code-behind), and top-level `wwwroot/*.html`.
`bin`, `obj`, vendor/dependency assets, docs, scripts and generated CSS are excluded.
Add targeted sources only when future components live elsewhere.

## Global shell and navigation

The shell uses scoped CSS with the prefixed theme variables, Inter UI and Jakarta
branding. Its single main landmark has a keyboard skip link. Active navigation uses
brand-50/brand-700 plus an underline and leading border, with `aria-current="page"`.
Bootstrap remains available to all existing pages; these styles do not reset them.

At 64rem the single navigation tree is a regular sticky sidebar. Below that width,
`NavMenu` imports `js/stageNavigation.mjs` and exposes a fixed overlay drawer. This
is the navigation-drawer guide's sidebar fallback for Safari 16.4: no native desktop
dialog, popover polyfill, swipe or scroll-animation dependency. Without successful
initialization, links remain visible in normal flow rather than becoming unreachable.

JavaScript alone owns the drawer's presentation attributes (hidden, role, modal,
expanded and data state) and snapshots/restores outside inert state. Blazor owns the
navigation markup, role gates and routing. A shared close path handles the explicit
close button, Escape, backdrop, links, route changes, resizing and disposal. Native
buttons supply Enter/Space behavior. Focus wraps only among visible enabled links
and buttons; close restores the opener, while desktop resizing moves focus into the
visible navigation. Disposal removes the exact registered listeners idempotently.
No travel animation is used, so reduced motion requires no animated fallback.

Run focused shell checks from the repository root:

```sh
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --filter 'FullyQualifiedName~ElectricStage'
```

From the frontend directory:

```sh
node --test scripts/stageNavigation.test.mjs
```

Rendered MSTest checks cover role/link matrices, anonymous registration/login,
profile/photo claims, landmarks and native login activation through the existing
modal service. Node uses a small fake DOM to check drawer state, focus, inert
restoration, route close, resize and listener cleanup. These are not browser tests.

Before phase-two approval, use `dotnet watch` above and inspect `/`, `/events`,
`/mycredential`, `/myapplications`, `/users` and `EditUser` with the corresponding
existing roles. Verify the labels/routes/gates remain unchanged. At 320 CSS px and
200% zoom, check wrapping and absence of shell overflow. Use Tab/Shift+Tab,
Enter/Space, Escape, the close button and backdrop; navigate while open and resize
to desktop. Check focus restoration, active non-color cues, forced colors, reduced
motion, long profile names, missing/broken photos and blocked font requests. Check
existing Bootstrap pages and modals still work; full browser/build/suite evidence
belongs to the final phase-one integration step.

## Reusable UI primitives (not installed in pages yet)

The three components in `Shared/UI/` have no routes or dependencies on business
state. Import `LogisticoWebAPI.Frontend.Shared.UI` in a future consuming component.
These examples document the API only; this phase adds no gallery or page usages.

```razor
@using LogisticoWebAPI.Frontend.Shared.UI

<StatusPill Text="Pendiente de confirmación" />
<EmptyState Title="Sin resultados" Description="Prueba otra búsqueda." />
<SkeletonCard LoadingText="Cargando resultados" />
```

- `StatusPill.Text` is required caller-provided readable status text, never a
  color-only signal. One static brand-50/brand-700 treatment keeps the API small:
  there is no variant/color builder, inferred business status or live region.
- `EmptyState.Title` and `Description` are required plain text. The title is an
  `h2`, intended below a page's existing `h1`. Optional `Action` is a caller-owned
  `RenderFragment`; absent actions produce no empty action wrapper. Text parameters
  are Razor-escaped, not interpreted as HTML. Only trusted authored fragments
  should be passed as actions, never untrusted `MarkupString` content.
- `SkeletonCard.LoadingText` names an indeterminate `progressbar`; the default is
  `Cargando contenido`. There is no fabricated percentage, keyboard stop or live
  region. All three decorative bars are hidden from assistive technology. They
  are deliberately static for everyone, including reduced-motion users. Remove
  the skeleton when content resolves; a grid should generally use one loading
  description rather than a named skeleton for every future item.

Optional action example for a future consumer with its own `Retry` callback:

```razor
<EmptyState Title="Sin resultados" Description="Vuelve a intentarlo.">
    <Action>
        <button type="button" class="tw:rounded-xl tw:px-4 tw:py-2" @onclick="Retry">
            Reintentar
        </button>
    </Action>
</EmptyState>
```

Actions keep their native semantics and caller-owned behavior/focus styling; the
component does not wrap them in another button or hide them from assistive tech.
Use `.75rem` (`rounded-xl`) action corners, accessible text/background contrast and
visible native or explicit focus outlines when adopting actions. Rebuild CSS after
adding actual consumers: classes shown only in documentation are not scanned.

Pills use rounded-full, cards rounded-2xl, Inter UI and Jakarta headings. Type uses
rem units, explicit unitless leading and wrapping without fixed text heights.
The few `!` heading/margin utilities override unlayered Bootstrap defaults locally;
there are no global element resets or isolated CSS files. Brand-700 on brand-50
and ink/ink-muted on surface provide readable text; mint remains an accent, not
small light text. Static utilities use only the existing Electric Stage tokens.

From the repository root, run the rendered MSTest checks:

```sh
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --filter 'FullyQualifiedName~ElectricStageComponent'
```

They render the real components through .NET 8 `HtmlRenderer` and check supplied
text/escaping, heading hierarchy, optional action markup, static theme classes,
indeterminate naming, hidden decorative bars and absence of interactivity/live
regions. For the parent spot-check, inspect these renders and generated utilities;
when pages adopt them later, verify 320px/200% zoom reflow with long labels, font
fallbacks, text contrast, forced colors and the action's keyboard focus in context.
No component visual/browser certification is claimed without that integration.

## Verification and visual spot checks

The existing Node runner compiles isolated system-temp Razor/C#/HTML fixtures with
the installed CLI. It checks source scanning/exclusions, prefixes, collisions, no
added Preflight, all tokens without consumers, theme utilities/geometry, exact
script targets, host assets, forwarding-entry equivalence and deterministic output.
It separately compiles the legacy source and checks that its entire minified rule
sequence survives unlayered in the combined output. Fixtures are removed in teardown;
no demo classes, git history or parent-only baseline files are test dependencies.

In the browser before approving later phases:

- Confirm app.css loads once, tailwind.css is not requested, and Google Fonts uses
  swap; disable font requests to check usable system fallbacks on migrated content.
- Confirm existing forms, Bootstrap modals, loading/error UI and Leaflet map controls
  still look/work as before; T1 intentionally does not globally recolor these pages.
- Once the shell/components adopt the tokens, review headings/body hierarchy,
  320px reflow, 200% zoom, keyboard focus and text/state contrast. These require
  browser checks; the CSS tests are not a visual or accessibility certification.

References: [CLI](https://tailwindcss.com/docs/installation/tailwind-cli),
[Preflight and prefix imports](https://tailwindcss.com/docs/preflight),
[theme variables](https://tailwindcss.com/docs/theme),
[source detection](https://tailwindcss.com/docs/detecting-classes-in-source-files),
[browser compatibility](https://tailwindcss.com/docs/compatibility).
