import { test } from 'node:test';
import assert from 'node:assert/strict';
import { initialize, mount } from '../wwwroot/js/stageNavigation.mjs';

class Target {
  listeners = new Map();
  addEventListener(type, fn) { if (!this.listeners.has(type)) this.listeners.set(type, new Set()); this.listeners.get(type).add(fn); }
  removeEventListener(type, fn) { this.listeners.get(type)?.delete(fn); }
  fire(type, props = {}) {
    const event = { target: this, preventDefault() { this.defaultPrevented = true; }, ...props };
    for (const fn of this.listeners.get(type) ?? []) fn(event);
    return event;
  }
}
class Element extends Target {
  children = []; attributes = new Map(); inert = false; hidden = false; disabled = false; isConnected = true; tabIndex = 0;
  constructor(doc, tag = 'div') { super(); this.ownerDocument = doc; this.tagName = tag.toUpperCase(); }
  append(...children) { for (const child of children) { child.parentElement = this; this.children.push(child); } }
  setAttribute(key, value) { this.attributes.set(key, String(value)); }
  getAttribute(key) { return this.attributes.get(key) ?? null; }
  removeAttribute(key) { this.attributes.delete(key); }
  hasAttribute(key) { return this.attributes.has(key); }
  contains(node) { return node === this || this.children.some(child => child.contains(node)); }
  querySelector(selector) { return this.querySelectorAll(selector)[0]; }
  querySelectorAll(selector) {
    return this.children.flatMap(child => [child, ...child.querySelectorAll('*')]).filter(child =>
      selector === '*' || (selector.startsWith('[data-') ? child.hasAttribute(selector.slice(1, -1)) :
        (child.tagName === 'A' && child.hasAttribute('href')) || child.tagName === 'BUTTON'));
  }
  closest(selector) {
    if (selector === 'a[href]') return this.tagName === 'A' && this.hasAttribute('href') ? this : this.parentElement?.closest(selector);
    if (selector.includes('inert') && this.inert || selector.includes('hidden') && this.hidden || selector.includes('aria-disabled') && this.getAttribute('aria-disabled') === 'true') return this;
    return this.parentElement?.closest(selector) ?? null;
  }
  getClientRects() { return this.hidden || this.parentElement?.closest('[hidden]') ? [] : [{}]; }
  focus() { if (!this.closest('[inert]') && this.getClientRects().length) { this.ownerDocument.activeElement = this; this.ownerDocument.focusMoves++; } }
}
function fixture(wide = false, start = initialize) {
  const media = new Target(); media.matches = wide;
  const doc = new Target(); doc.focusMoves = 0; doc.defaultView = { matchMedia: () => media };
  const make = (tag, data) => { const node = new Element(doc, tag); if (data) node.setAttribute(`data-${data}`, ''); return node; };
  doc.body = make('body');
  const app = make('div'), skip = make('a'), root = make('div'), outside = make('main');
  const toggle = make('button', 'nav-toggle'), panel = make('div', 'nav-panel'), backdrop = make('div', 'nav-backdrop');
  const close = make('button', 'nav-close'), link = make('a'), last = make('a'), disabled = make('button'), hidden = make('a');
  for (const node of [link, last, hidden]) node.setAttribute('href', '/events');
  disabled.disabled = true; hidden.hidden = true;
  doc.body.append(app); app.append(skip, root, outside); root.append(toggle, backdrop, panel); panel.append(close, link, last, disabled, hidden);
  doc.activeElement = toggle;
  const controller = start(root);
  return { doc, media, root, toggle, panel, backdrop, close, link, last, disabled, hidden, outside, skip, controller };
}
function assertClosed(f) {
  assert.equal(f.toggle.getAttribute('aria-expanded'), 'false');
  assert.equal(f.panel.hasAttribute('aria-modal'), false);
  assert.equal(f.panel.hasAttribute('role'), false);
  assert.equal(f.panel.hasAttribute('aria-label'), false);
  assert.equal(f.outside.inert, false); assert.equal(f.skip.inert, false);
}

test('mount returns a controller callable after .NET 8 automatic object-reference wrapping', () => {
  const previousDotNet = globalThis.DotNet;
  const references = new Map();
  globalThis.DotNet = { createJSObjectReference(object) {
    const id = references.size + 1;
    references.set(id, object);
    return { __jsObjectId: id };
  } };
  // Same createJSCallResult semantics as the existing EventLocation bridge test:
  // InvokeAsync<IJSObjectReference> automatically wraps the JS result once.
  const returnedObject = result => references.get(DotNet.createJSObjectReference(result).__jsObjectId);
  const invoke = (object, method) => {
    if (typeof object[method] !== 'function') throw new Error(`Could not find '${method}' ('${method}' was undefined).`);
    object[method]();
  };
  let f;
  try {
    f = fixture(false, mount);
    const handle = returnedObject(f.controller);
    f.toggle.fire('click');
    assert.equal(f.toggle.getAttribute('aria-expanded'), 'true');
    assert.equal(f.outside.inert, true);
    assert.equal(f.doc.activeElement, f.close);
    invoke(handle, 'dispose');
    assertClosed(f);
    assert.equal(f.doc.activeElement, f.toggle);
    assert.equal(f.panel.hidden, false);
    const replacement = returnedObject(mount(f.root));
    f.toggle.fire('click');
    invoke(replacement, 'close');
    assertClosed(f);
    assert.equal(f.doc.activeElement, f.toggle);
    f.toggle.fire('click');
    invoke(replacement, 'dispose');
    invoke(replacement, 'dispose');
    assertClosed(f);
    const moves = f.doc.focusMoves;
    f.toggle.fire('click'); f.doc.fire('keydown', { key: 'Escape' }); f.media.fire('change');
    assert.equal(f.doc.focusMoves, moves);
    for (const target of [f.toggle, f.close, f.panel, f.backdrop, f.doc, f.media])
      assert.equal([...target.listeners.values()].reduce((count, handlers) => count + handlers.size, 0), 0);
  } finally {
    if (f) initialize(f.root).dispose();
    if (previousDotNet === undefined) delete globalThis.DotNet;
    else globalThis.DotNet = previousDotNet;
  }
});

test('one state owner: native activation opens, modal focus and reachable Tab/ShiftTab wrap', () => {
  const f = fixture();
  f.toggle.fire('click'); // Native buttons synthesize click for Enter and Space; no redundant key handler.
  assert.equal(f.toggle.getAttribute('aria-expanded'), 'true');
  assert.equal(f.panel.getAttribute('role'), 'dialog'); assert.equal(f.panel.getAttribute('aria-modal'), 'true');
  assert.equal(f.panel.getAttribute('aria-label'), 'Principal');
  assert.equal(f.outside.inert, true); assert.equal(f.skip.inert, true); assert.equal(f.panel.closest('[inert]'), null);
  assert.equal(f.doc.activeElement, f.close);
  assert.equal(f.doc.fire('keydown', { key: 'Tab', shiftKey: true }).defaultPrevented, true);
  assert.equal(f.doc.activeElement, f.last);
  f.doc.fire('keydown', { key: 'Tab' }); assert.equal(f.doc.activeElement, f.close);
  f.doc.fire('keydown', { key: 'Escape' }); assertClosed(f); assert.equal(f.doc.activeElement, f.toggle);
  f.controller.dispose();
});

test('close button, outside click, link activation and route close restore coherent state', () => {
  const f = fixture();
  for (const dismiss of [() => f.close.fire('click'), () => f.backdrop.fire('click'), () => f.panel.fire('click', { target: f.link }), () => f.controller.close()]) {
    f.toggle.fire('click'); dismiss(); assertClosed(f); assert.equal(f.doc.activeElement, f.toggle);
  }
  f.controller.dispose();
});

test('desktop resize removes modality without focusing hidden controls and narrow reset is closed', () => {
  const f = fixture(); f.toggle.fire('click');
  f.media.matches = true; f.close.hidden = true; f.toggle.hidden = true; f.media.fire('change');
  assertClosed(f); assert.equal(f.doc.activeElement, f.link); assert.equal(f.panel.hidden, false);
  f.media.matches = false; f.media.fire('change'); assertClosed(f); assert.equal(f.panel.hidden, true);
  f.controller.dispose();
});

test('reinitialization and repeated disposal leave no doubled listeners, focus or inert mutations', () => {
  const f = fixture();
  const second = initialize(f.root);
  f.toggle.fire('click'); assert.equal(f.toggle.getAttribute('aria-expanded'), 'true');
  assert.equal(f.doc.focusMoves, 1);
  f.controller.dispose(); f.controller.dispose(); second.dispose();
  assertClosed(f);
  const moves = f.doc.focusMoves;
  f.toggle.fire('click'); f.doc.fire('keydown', { key: 'Escape' }); f.media.fire('change');
  assert.equal(f.doc.focusMoves, moves);
  assert.equal([...f.doc.listeners.values()].reduce((n, handlers) => n + handlers.size, 0), 0);
  assert.equal([...f.media.listeners.values()].reduce((n, handlers) => n + handlers.size, 0), 0);
});

test('resize with focus on closed mobile opener moves focus to a reachable desktop link', () => {
  const f = fixture();
  f.media.matches = true; f.close.hidden = true; f.toggle.hidden = true; f.media.fire('change');
  assertClosed(f); assert.equal(f.doc.activeElement, f.link);
  f.controller.dispose();
});

test('pre-existing inert outside state survives close and disposal; desktop is not a dialog', () => {
  const f = fixture(true); assertClosed(f); assert.equal(f.panel.hidden, false);
  f.media.matches = false; f.media.fire('change'); f.outside.inert = true;
  f.toggle.fire('click'); f.controller.close(); assert.equal(f.outside.inert, true);
  f.controller.dispose(); assert.equal(f.outside.inert, true);
});
