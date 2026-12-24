import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, mkdir, readFile, rm, symlink, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { stripVTControlCharacters } from 'node:util';

const frontend = fileURLToPath(new URL('../', import.meta.url));
const cli = path.join(frontend, 'node_modules/@tailwindcss/cli/dist/index.mjs');
const colors = {
  'brand-50': '#eef2ff', 'brand-100': '#e0e7ff', 'brand-500': '#6366f1',
  'brand-600': '#4f46e5', 'brand-700': '#4338ca',
  'accent-400': '#34d399', 'accent-500': '#10b981',
  surface: '#f8fafc', ink: '#0f172a', 'ink-muted': '#64748b',
};
const fonts = {
  display: '"Plus Jakarta Sans", ui-sans-serif, system-ui, sans-serif',
  sans: '"Inter", ui-sans-serif, system-ui, sans-serif',
};

async function put(root, name, contents) {
  const target = path.join(root, name);
  await mkdir(path.dirname(target), { recursive: true });
  await writeFile(target, contents);
}

function compile(root, input = 'Styles/input.css', output = 'output.css') {
  const result = spawnSync(process.execPath, [cli, '-i', input, '-o', output, '--minify'], {
    cwd: root, encoding: 'utf8', timeout: 60000,
  });
  assert.equal(result.error, undefined);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.stdout, '');
  assert.match(stripVTControlCharacters(result.stderr), /tailwindcss v4\.3\.5/);
}

async function fixture(run) {
  const scratch = await mkdtemp(path.join(tmpdir(), 'logistico-tailwind-'));
  try {
    for (const name of ['Styles/input.css', 'Styles/tailwind.css', 'wwwroot/css/legacy-app.css']) {
      await put(scratch, name, await readFile(path.join(frontend, name)));
    }
    // Resolve the real, locked packages without copying or changing them.
    await symlink(path.join(frontend, 'node_modules'), path.join(scratch, 'node_modules'), 'junction');
    await run(scratch);
  } finally {
    await rm(scratch, { recursive: true, force: true });
  }
}

// Tailwind's license banner is not a style rule.
const rules = css => css.replace(/\/\*![\s\S]*?\*\//g, '').trim();

test('builds static Razor, code-behind, C# and HTML candidates without Bootstrap collisions or added Preflight', async () => {
  await fixture(async scratch => {
    const entry = await readFile(path.join(scratch, 'Styles/input.css'), 'utf8');
    for (const directory of ['Pages', 'Shared', 'Layout']) {
      assert.ok(entry.includes(`@source "../${directory}/**/*.{razor,cs}";`));
    }
    await put(scratch, 'Pages/Nested/Probe.razor', '<div class="tw:flex tw:bg-red-500 container collapse flex btn"></div>');
    await put(scratch, 'Pages/Nested/Probe.razor.cs', 'class Probe { string Classes = "tw:p-4"; }');
    await put(scratch, 'Shared/Probe.cs', 'class Probe { string Classes = "tw:font-bold"; }');
    await put(scratch, 'Layout/Probe.razor', '<nav class="tw:hover:text-blue-600"></nav>');
    await put(scratch, 'App.razor', '<main class="tw:grid"></main>');
    await put(scratch, 'Root.cs', 'class Root { string Classes = "tw:italic"; }');
    await put(scratch, 'wwwroot/index.html', '<div class="tw:underline"></div>');
    for (const directory of ['bin', 'obj', 'vendor', 'wwwroot/css', 'scripts']) {
      await put(scratch, `${directory}/Ignored.razor`, '<div class="tw:opacity-25"></div>');
    }
    await put(scratch, 'Pages/Ignored.css', '/* tw:opacity-25 */');
    await put(scratch, 'TAILWIND.md', 'tw:opacity-25');
    compile(scratch);
    const css = await readFile(path.join(scratch, 'output.css'), 'utf8');
    for (const candidate of ['flex', 'bg-red-500', 'p-4', 'font-bold', 'grid', 'italic', 'underline']) {
      assert.ok(css.includes(`.tw\\:${candidate}`), `Missing ${candidate}`);
    }
    assert.ok(css.includes('.tw\\:hover\\:text-blue-600'));
    assert.ok(css.includes('--tw-color-red-500'), 'Theme variables must use the same prefix');
    assert.ok(!css.includes('.tw\\:opacity-25'), 'Excluded sources must not produce utilities');
    // Legacy may contain Bootstrap selectors/reset-like declarations; check only added styles.
    compile(scratch, 'wwwroot/css/legacy-app.css', 'legacy-only.css');
    const legacy = rules(await readFile(path.join(scratch, 'legacy-only.css'), 'utf8'));
    assert.ok(legacy.length > 0);
    assert.ok(css.includes(legacy), 'All legacy rules must remain contiguous and unlayered');
    const added = css.replace(legacy, '');
    for (const candidate of ['container', 'collapse', 'flex', 'btn']) {
      assert.doesNotMatch(added, new RegExp(`(^|[},])\\s*\\.${candidate}(?=[{,:\\s])`));
    }
    assert.doesNotMatch(added, /box-sizing:border-box|margin:0|font-family:inherit|border:0 solid/);
    assert.doesNotMatch(entry, /@import\s+["'](?:tailwindcss["']|tailwindcss\/preflight\.css)/);
    assert.match(entry, /@import "tailwindcss\/theme\.css" layer\(theme\) prefix\(tw\)/);
    assert.match(entry, /@import "tailwindcss\/utilities\.css" layer\(utilities\) prefix\(tw\) source\(none\)/);
    assert.match(entry, /@import "\.\.\/wwwroot\/css\/legacy-app\.css";/);
    compile(scratch);
    assert.equal(await readFile(path.join(scratch, 'output.css'), 'utf8'), css);
    compile(scratch, 'Styles/tailwind.css', 'forwarded.css');
    assert.equal(await readFile(path.join(scratch, 'forwarded.css'), 'utf8'), css);
    assert.equal(await readFile(path.join(scratch, 'App.razor'), 'utf8'), '<main class="tw:grid"></main>');
  });
});

test('emits every Electric Stage token even without consumers', async () => {
  await fixture(async scratch => {
    const entry = await readFile(path.join(scratch, 'Styles/input.css'), 'utf8');
    compile(scratch);
    const css = await readFile(path.join(scratch, 'output.css'), 'utf8');
    for (const [name, value] of Object.entries(colors)) {
      assert.ok(entry.includes(`--color-${name}: ${value};`), `Source token ${name}`);
      assert.ok(css.includes(`--tw-color-${name}:${value}`), `Emitted token ${name}`);
    }
    for (const [name, value] of Object.entries(fonts)) {
      assert.ok(entry.includes(`--font-${name}: ${value};`), `Font stack ${name}`);
      assert.ok(css.includes(`--tw-font-${name}:`), `Emitted font ${name}`);
      assert.ok(css.includes(name === 'display' ? 'Plus Jakarta Sans' : 'Inter'));
    }
    // New tokens do not globally restyle untouched pages.
    assert.doesNotMatch(css, /\.tw\\:(?:bg-brand-50|font-display|font-sans)[{]/);
  });
});

test('compiles theme utilities and requested geometry from temporary consumers', async () => {
  await fixture(async scratch => {
    const candidates = [
      ...Object.keys(colors).map(name => `bg-${name}`),
      'font-display', 'font-sans', 'rounded-2xl', 'rounded-xl', 'rounded-full',
    ];
    await put(scratch, 'Shared/UI/Probe.razor', `<div class="${candidates.map(c => `tw:${c}`).join(' ')}"></div>`);
    compile(scratch);
    const css = await readFile(path.join(scratch, 'output.css'), 'utf8');
    for (const candidate of candidates) assert.ok(css.includes(`.tw\\:${candidate}{`), candidate);
    assert.ok(css.includes('font-family:var(--tw-font-display)'));
    assert.ok(css.includes('font-family:var(--tw-font-sans)'));
  });
});

test('build and watch target the requested input and served output', async () => {
  const { scripts, devDependencies } = JSON.parse(await readFile(path.join(frontend, 'package.json'), 'utf8'));
  assert.equal(scripts['build:css'], 'tailwindcss -i ./Styles/input.css -o ./wwwroot/css/app.css --minify');
  assert.equal(scripts['watch:css'], 'tailwindcss -i ./Styles/input.css -o ./wwwroot/css/app.css --watch');
  assert.equal(scripts['test:css'], 'node --test scripts/test-tailwind.mjs');
  assert.deepEqual(devDependencies, { '@tailwindcss/cli': '4.3.5', tailwindcss: '4.3.5' });
});

test('loads Google Fonts with swap and generated CSS without disturbing existing host assets', async () => {
  const html = await readFile(path.join(frontend, 'wwwroot/index.html'), 'utf8');
  const links = [...html.matchAll(/<link\b[^>]*href="([^"]+)"[^>]*>/g)].map(match => match[1]);
  const fontLinks = links.filter(link => link.startsWith('https://fonts.googleapis.com/css2?'));
  assert.equal(fontLinks.length, 1);
  const fontUrl = new URL(fontLinks[0].replaceAll('&amp;', '&'));
  assert.equal(fontUrl.searchParams.get('display'), 'swap');
  const families = fontUrl.searchParams.getAll('family');
  assert.ok(families.some(family => family.startsWith('Inter:wght@')));
  assert.ok(families.some(family => family.startsWith('Plus Jakarta Sans:wght@')));
  assert.match(html, /style-src[^;]*https:\/\/fonts\.googleapis\.com/);
  assert.match(html, /font-src[^;]*https:\/\/fonts\.gstatic\.com/);
  assert.deepEqual(links.filter(link => !fontLinks.includes(link)), [
    'css/bootstrap/bootstrap.min.css',
    'css/app.css',
    'lib/leaflet/leaflet.css',
    'favicon.png',
    'LogisticoWebAPI.Frontend.styles.css',
    'https://cdn.jsdelivr.net/npm/bootstrap-icons@1.11.1/font/bootstrap-icons.css',
    'https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css',
  ]);
  assert.match(html, /href="lib\/leaflet\/leaflet\.css" integrity="sha256-p4NxAoJBhIIN\+hmNHrzRCf9tD\/miZyoHS5obTRR9BMY="/);
  assert.deepEqual([...html.matchAll(/<script src="([^"]+)"/g)].map(match => match[1]), [
    'lib/leaflet/leaflet.js', '_framework/blazor.webassembly.js',
    '_content/CurrieTechnologies.Razor.SweetAlert2/sweetAlert2.min.js',
    'https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js',
  ]);
  assert.deepEqual([...html.matchAll(/\bid="([^"]+)"/g)].map(match => match[1]), ['app', 'blazor-error-ui']);
});
