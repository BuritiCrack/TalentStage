import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const home = readFileSync(new URL('../Pages/Home.razor', import.meta.url), 'utf8');
const css = readFileSync(new URL('../Pages/Home.razor.css', import.meta.url), 'utf8');
const classes = tag => [...tag.matchAll(/class="([^"]*)"/g)].flatMap(match => match[1].split(/\s+/));

test('Home uses the light Electric Stage hero, pill and display hierarchy', () => {
  for (const token of ['tw:bg-surface', 'tw:font-sans', 'tw:text-ink', 'tw:bg-linear-to-br', 'tw:from-brand-50', 'tw:to-white', 'tw:rounded-full', 'tw:font-display']) {
    assert.ok(classes(home).includes(token), `missing ${token}`);
  }
  assert.equal((home.match(/<h1\b/g) ?? []).length, 1);
  assert.match(home, /<h1[^>]*tw:font-display/);
});

test('Home actions are native, touch-sized and visibly focusable', () => {
  const controls = [...home.matchAll(/<(a|button)\b((?:"[^"]*"|[^>])*)>([\s\S]*?)<\/\1>/g)];
  assert.equal(controls.length, 10);
  for (const [, tag, attributes] of controls) {
    for (const token of ['tw:min-h-11', 'tw:rounded-xl', 'tw:focus-visible:ring-2', 'tw:focus-visible:ring-brand-600', 'tw:focus-visible:ring-offset-2']) {
      assert.ok(classes(attributes).includes(token), `missing ${token}`);
    }
    assert.ok(tag === 'button' ? attributes.includes('type="button"') : attributes.includes('href='));
  }
  assert.match(home, /<button[\s\S]*?@onclick="\(\(\) => ShowLogin\(\)\)"[\s\S]*?>[\s\S]*?Iniciar Sesión[\s\S]*?<\/button>/);
  for (const icon of home.matchAll(/<i\b([^>]*)>/g)) assert.match(icon[1], /aria-hidden="true"/);
  assert.match(home, /tw:bg-brand-600/);
  assert.match(home, /tw:bg-white[^"\n]*tw:text-brand-700/);
});

test('Home cards reflow without floating animation, invented metrics or legacy styles', () => {
  assert.ok((home.match(/<article\b/g) ?? []).length >= 10);
  assert.match(home, /tw:sm:grid-cols-2/);
  assert.match(home, /tw:lg:grid-cols-3/);
  assert.match(home, /tw:rounded-2xl[^"\n]*tw:bg-white/);
  assert.doesNotMatch(home, /500\+|10K\+|98%|10,000|miles de organizadores|animated-bg|floating-card|\bmin-vh-100\b/);
  assert.ok(classes(home).every(token => !/^(?:btn(?:-.*)?|container-fluid|row|col-lg-\d+|text-white)$/.test(token)), 'no conflicting Bootstrap classes');
  assert.doesNotMatch(css, /:root|@apply|@keyframes|\.hero-|\.feature-|\.floating-/);
  assert.doesNotMatch(home, /tw:(?:truncate|overflow-hidden|animate-|h-screen|fixed)/);
});

test('PRESERVE: Home route, title and every navigation destination retain order and multiplicity', () => {
  assert.match(home, /@page "\/"/);
  assert.match(home, /<PageTitle>TalentStage - Gestión Integral de Eventos<\/PageTitle>/);
  assert.deepEqual([...home.matchAll(/href="([^"]*)"/g)].map(match => match[1]), [
    '/events/create', '/users', '/events', '/myapplications', '/Register',
    '/Register', '/events', '/events', '/events/create'
  ]);
});

test('PRESERVE: every authorization context, role and branch stays in source order', () => {
  assert.deepEqual([...home.matchAll(/<AuthorizeView([^>]*)>/g)].map(match => match[1].trim()), [
    'Context="mainAuth"', 'Roles="Admin" Context="adminAuth"',
    'Roles="SuperAdmin" Context="superadminAuth"', 'Roles="User" Context="userAuth"',
    'Roles="Coordinator" Context="coordinatorAuth"', 'Roles="Admin" Context="adminButtons"',
    'Roles="User" Context="userButtons"', 'Context="ctaAuth"', 'Roles="Admin" Context="ctaAdminAuth"'
  ]);
  assert.equal((home.match(/<Authorized>/g) ?? []).length, 9);
  assert.equal((home.match(/<NotAuthorized>/g) ?? []).length, 2);
  assert.match(home, /var userName = mainAuth.User.FindFirst\("FirstName"\)\?\.Value;/);
  assert.match(home, /@userName/);
});

test('PRESERVE: Home modal invocation and callback remain unchanged; no forms or business logic added', () => {
  assert.equal(home.slice(home.indexOf('@code')).replace(/\r\n/g, '\n').replace(/[ \t]+$/gm, '').trim(), `@code{
    [CascadingParameter] private IModalService Modal { get; set; } = default!;


    private void ShowLogin()
    {
        Modal.Show<Login>("Iniciar Sesión");
    }

}`);
  assert.equal((home.match(/@onclick=/g) ?? []).length, 1);
  assert.doesNotMatch(home, /<EditForm|<input|data-testid=|\bid=|@bind/);
});

test('PRESERVE: event categories, feature headings and role labels remain meaningful', () => {
  for (const text of ['Eventos Musicales', 'Eventos Corporativos', 'Eventos Recreativos', 'Eventos Culturales',
    'Gestión Completa de Eventos', 'Administración de Talento', 'Analytics y Reportes', 'Acceso Multiplataforma',
    'Seguridad Enterprise', 'Soporte Dedicado', 'Administrador', 'Super Administrador', 'Usuario', 'Coordinador',
    'Potencia tu Gestión de Eventos', '¿Listo para Revolucionar tus Eventos?']) {
    assert.ok(home.includes(text), `missing ${text}`);
  }
});
