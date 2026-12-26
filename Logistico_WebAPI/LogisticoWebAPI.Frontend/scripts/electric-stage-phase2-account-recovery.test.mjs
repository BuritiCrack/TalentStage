import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const auth = new URL('../Pages/Auth/', import.meta.url);
const pages = [
  ['RecoverPassword', '/ForgotPassword', 'emailDTO', 'SendRecoverPasswordEmailTokenAsync', ['Email']],
  ['ResetPassword', '/api/accounts/ResetPassword', 'resetPasswordDTO', 'ChangePasswordAsync', ['Email', 'Password', 'ConfirmPassword']],
  ['ResendConfirmationEmailToken', '/ResendToken', 'emailDTO', 'ResendConfirmationEmailTokenAsync', ['Email']],
  ['ConfirmEmail', '/api/accounts/ConfirmEmail'],
];
const source = name => readFileSync(new URL(`${name}.razor`, auth), 'utf8');

for (const [name, route, model, handler, fields] of pages) {
  test(`${name}: centered Electric Stage card and accessible controls (S2,S5,S6)`, () => {
    const text = source(name);
    for (const token of ['tw:bg-surface', 'tw:font-sans', 'tw:text-ink', 'tw:mx-auto', 'tw:max-w-lg', 'tw:rounded-2xl', 'tw:bg-white', 'tw:shadow-sm', 'tw:font-display', 'tw:bg-brand-600', 'tw:rounded-xl', 'tw:min-h-11', 'tw:focus-visible:ring-2']) {
      assert.ok(text.includes(token), `${name} missing ${token}`);
    }
    assert.match(text, /<h1\b/);
    assert.doesNotMatch(text, /<style>|class="(?:card|btn |form-control)|animation|@code\b|<script/);
    assert.doesNotMatch(text, /<a\b[^>]*@onclick/);
    assert.match(text, /<button\b[^>]*type="button"[^>]*@onclick="(?:@)?\(\(\) => ShowLogin\(\)\)"/);
    for (const icon of text.matchAll(/<i\b[^>]*>/g)) assert.match(icon[0], /aria-hidden="true"/);
  });
  test(`${name}: preserved route, public form and navigation contracts (S7)`, () => {
    const text = source(name);
    assert.ok(text.includes(`@page "${route}"`));
    if (model) {
      assert.match(text, new RegExp(`<EditForm Model="${model}" OnValidSubmit="${handler}"`));
      assert.equal((text.match(/<DataAnnotationsValidator\s*\/>/g) ?? []).length, 1);
      assert.deepEqual([...text.matchAll(/@bind-Value="([^"]+)"/g)].map(m => m[1]), fields.map(f => `${model}.${f}`));
      assert.deepEqual([...text.matchAll(/<ValidationMessage For="@\(\(\) => ([^)]+)\)"/g)].map(m => m[1]), fields.map(f => `${model}.${f}`));
      assert.match(text, /type="submit"[^>]*disabled="@loading"/);
      assert.match(text, /href="\/Register"/);
      assert.doesNotMatch(text, /\brequired(?:[\s=>])|\bpattern=|@oninput|@bind-Value:event|OnInvalidSubmit|OnSubmit=/);
    } else {
      assert.match(text, /<button type="button"[^>]*@onclick="ConfirmAccountAsync"/);
      assert.doesNotMatch(text, /EditForm|loading|aria-busy|role="status"|fa-check-circle/);
      assert.match(text, /href="\/ResendToken"/);
    }
  });
  if (model) {
    test(`${name}: autofill, associated labels/errors and existing busy state (S3,S6)`, () => {
      const text = source(name);
      assert.match(text, /Context="formContext"/);
      for (const field of fields) {
        const input = [...text.matchAll(/<InputText\b[\s\S]*?\/>/g)].map(m => m[0]).find(s => s.includes(`@bind-Value="${model}.${field}"`));
        assert.ok(input);
        const id = input.match(/\bid="([^"]+)"/)?.[1];
        assert.ok(id);
        assert.ok(text.includes(`for="${id}"`));
        assert.ok(text.includes(`id="${id}-error"`));
        assert.ok(input.includes(`autocomplete="${field === 'Email' ? 'email' : 'new-password'}"`));
        assert.match(input, /aria-describedby=/);
        assert.ok(input.includes(`${id}-error`));
        assert.match(input, /aria-invalid=/);
        assert.ok(text.includes(`formContext.GetValidationMessages(() => ${model}.${field}).Any()`));
      }
      assert.match(text, /@if \(loading\)/);
      assert.match(text, /<span role="status">[^<]+<\/span>/);
      assert.doesNotMatch(text, /aria-live="assertive"|role="alert"|<ValidationMessage[^>]*aria-live/);
    });
  }
}

test('replaced isolated CSS cannot override utility presentation (S2,S5)', () => {
  for (const name of ['ConfirmEmail', 'ResendConfirmationEmailToken']) {
    const css = readFileSync(new URL(`${name}.razor.css`, auth), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').trim();
    assert.equal(css, '', name);
  }
});
