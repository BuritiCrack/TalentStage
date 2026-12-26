import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, existsSync } from 'node:fs';

// Source contracts only: browser, keyboard and screen-reader checks remain manual.
const source = readFileSync(new URL('../Pages/Auth/Register.razor', import.meta.url), 'utf8');
const cssPath = new URL('../Pages/Auth/Register.razor.css', import.meta.url);
const css = existsSync(cssPath) ? readFileSync(cssPath, 'utf8') : '';
const fields = ['Document', 'Email', 'FirstName', 'LastName', 'PhoneNumber', 'Address', 'Gender', 'Height', 'Age', 'TShirtSize', 'Experience', 'CityId', 'Skills', 'Bank', 'AccountType', 'AccountNumber', 'Eps', 'PensionFund', 'Password', 'PasswordConfirm'];

test('S2/S6 Register has responsive Electric Stage card and meaningful groups', () => {
  for (const token of ['tw:bg-surface', 'tw:font-sans', 'tw:text-ink', 'tw:bg-white', 'tw:rounded-2xl', 'tw:font-display', 'tw:bg-brand-600', 'tw:rounded-xl', 'tw:min-h-11', 'tw:focus-visible:ring-2', 'tw:md:grid-cols-2', 'tw:min-w-0']) assert.ok(source.includes(token), token);
  const legends = [...source.matchAll(/<legend[^>]*>(.*?)<\/legend>/gs)].map(m => m[1]);
  assert.deepEqual(legends, ['Información Personal', 'Ubicación y contacto', 'Información Profesional', 'Información Bancaria', 'Información de Salud', 'Seguridad', 'Foto de Perfil']);
  assert.doesNotMatch(source + css, /@apply|position:\s*fixed|@keyframes|overflow:\s*hidden/);
});

test('S3/S6 every Register field retains validation and has explicit error association', () => {
  // Quoted attributes can contain C# lambda arrows (=>), not tag boundaries.
  const controls = [...source.matchAll(/<(?:InputText|InputTextArea|InputSelect)\b(?:[^">]|"[^"]*")*\/?\s*>/g)].map(m => m[0]);
  assert.equal(controls.length, fields.length);
  for (const field of fields) {
    const control = controls.find(c => c.includes(`@bind-Value="userDTO.${field}"`));
    assert.ok(control, field);
    const id = `register-${field.toLowerCase()}`;
    assert.ok(control.includes(`id="${id}"`), field);
    assert.ok(source.includes(`for="${id}"`), field);
    assert.ok(source.includes(`id="${id}-error"`), field);
    assert.ok(control.includes('aria-describedby='), field);
    // Nullable Identity fields still identify the same member; ! has no runtime effect.
    const member = `userDTO.${field}${['Email', 'PhoneNumber'].includes(field) ? '!' : ''}`;
    assert.equal(control.split(`GetValidationMessages(() => ${member}).Any()`).length - 1, 2, field);
    assert.ok(source.includes(`For="@(() => userDTO.${field})"`), field);
  }
  for (const token of ['given-name', 'family-name', 'tel', 'street-address', 'address-level1', 'address-level2', 'email']) assert.ok(source.includes(`autocomplete="${token}"`), token);
  assert.equal((source.match(/autocomplete="new-password"/g) || []).length, 2);
  assert.equal((source.match(/aria-live="polite"/g) || []).length, 1);
  assert.match(source, /<ValidationSummary/);
  assert.doesNotMatch(source, /\srequired(?:\s|=|>)|\spattern=|@oninput|@code|<script/);
});

test('S7 Register preserves public route, submit, options, dependent location and photo', () => {
  for (const token of ['@page "/Register"', 'Model="userDTO"', 'OnValidSubmit="CreateUserAsync"', '<DataAnnotationsValidator', '@onchange="StateChangedAsync"', 'value="0"', 'value=""', 'Enum.GetValues<GenderEnum>()', 'Enum.GetValues<TShirtSize>()', 'Enum.GetValues<BankName>()', 'Enum.GetValues<AccountType>()', '@gender.GetDescription()', '@size.GetDescription()', '@bank.ToString()', '@accountType.GetDisplayName()', '@state.Id', '@state.Name', '@city.Id', '@city.Name', 'ImageURL="@imageUrl"', 'ImageSelected="ImageSelected"', 'Label="Seleccionar Foto"', 'href="/"', 'IsLoading="@isLoading"', 'Text="Registrarse"', 'LoadingText="Registrando..."', 'Icon="fa fa-user-plus"', 'ButtonType="submit"']) assert.ok(source.includes(token), token);
  assert.match(source, /<select[^>]*id="register-state"[^>]*@onchange="StateChangedAsync"/);
  assert.match(source, /<label[^>]*for="register-state"/);
  assert.match(css, /::deep .*\.invalid/);
  assert.doesNotMatch(css, /:invalid|:valid\b/);
});
