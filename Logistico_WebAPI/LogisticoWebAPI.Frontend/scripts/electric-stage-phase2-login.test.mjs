import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

// Source contracts only: these do not prove rendered accessibility or autofill.
const source = readFileSync(new URL('../Pages/Auth/Login.razor', import.meta.url), 'utf8');
const css = readFileSync(new URL('../Pages/Auth/Login.razor.css', import.meta.url), 'utf8');

test('S2/S6 Login uses the Electric Stage card without viewport locking', () => {
  for (const token of ['tw:bg-surface', 'tw:font-sans', 'tw:text-ink', 'tw:rounded-2xl', 'tw:bg-white', 'tw:font-display', 'tw:bg-brand-600', 'tw:rounded-xl', 'tw:min-h-11', 'tw:focus-visible:ring-2']) assert.ok(source.includes(token), token);
  assert.doesNotMatch(source + css, /position:\s*fixed|100(?:d?vh|vw)|loading-overlay|@keyframes|@apply/);
});

test('S3/S6 Login labels, autofill and field errors follow existing validation state', () => {
  for (const [field, autocomplete, type] of [['Email', 'username', 'email'], ['Password', 'current-password', 'password']]) {
    const id = `login-${field.toLowerCase()}`;
    assert.ok(source.includes(`for="${id}"`));
    const input = [...source.matchAll(/<InputText\b[\s\S]*?\/>/g)].map(m => m[0]).find(s => s.includes(`loginDTO.${field}`));
    assert.ok(input.includes(`id="${id}"`));
    assert.ok(input.includes(`autocomplete="${autocomplete}"`));
    assert.ok(input.includes(`type="${type}"`));
    assert.ok(input.includes('aria-describedby='));
    assert.ok(input.includes(`GetValidationMessages(() => loginDTO.${field}).Any()`));
    assert.ok(source.includes(`id="${id}-error"`));
    assert.ok(source.includes(`For="@(() => loginDTO.${field})"`));
  }
  assert.equal((source.match(/aria-live="polite"/g) || []).length, 1);
  assert.match(source, /<ValidationSummary/);
  assert.doesNotMatch(source, /\srequired(?:\s|=|>)|\spattern=|@oninput|@code|<script/);
});

test('S7 Login preserves route, EditForm, links and callbacks; busy uses existing flag', () => {
  for (const contract of ['@page "/Login"', 'Model="loginDTO"', 'OnValidSubmit="LoginAsync"', '<DataAnnotationsValidator', '@bind-Value="loginDTO.Email"', '@bind-Value="loginDTO.Password"', '@onclick="CloseModalAsync"', 'href="/Register"', 'href="/ForgotPassword"', 'href="/ResendToken"']) assert.ok(source.includes(contract), contract);
  assert.equal((source.match(/disabled="@isLoading"/g) || []).length, 2);
  assert.match(source, /@if\s*\(isLoading\)[\s\S]*Verificando credenciales\.\.\./);
  assert.match(source, /<button type="submit"/);
  assert.match(source, /<button type="button"[^>]*@onclick="CloseModalAsync"/);
  assert.match(css, /::deep .*\.invalid/);
  assert.doesNotMatch(css, /:invalid|:valid\b/);
});
