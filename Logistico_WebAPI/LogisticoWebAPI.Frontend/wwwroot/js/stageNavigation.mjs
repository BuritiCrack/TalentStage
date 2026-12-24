// JS owns only drawer presentation attributes; Blazor owns the navigation tree.
const instances = new WeakMap();
// InvokeAsync<IJSObjectReference> wraps this controller; do not return a reference token.
export function mount(root) { return initialize(root); }

export function initialize(root) {
  if (instances.has(root)) return instances.get(root);
  const doc = root.ownerDocument;
  const wide = doc.defaultView.matchMedia('(min-width: 64rem)');
  const toggle = root.querySelector('[data-nav-toggle]');
  const panel = root.querySelector('[data-nav-panel]');
  const closeButton = root.querySelector('[data-nav-close]');
  const backdrop = root.querySelector('[data-nav-backdrop]');
  const listeners = [];
  let open = false, disposed = false;
  let outside = [];
  const reachable = () => [...panel.querySelectorAll('a[href], button')].filter(element =>
    !element.disabled && element.tabIndex >= 0 && !element.closest('[hidden], [inert], [aria-disabled="true"]') && element.getClientRects().length);
  function listen(target, type, handler) {
    target.addEventListener(type, handler);
    listeners.push(() => target.removeEventListener(type, handler));
  }
  function close(restore = true) {
    const wasOpen = open;
    open = false;
    toggle.setAttribute('aria-expanded', 'false');
    root.removeAttribute('data-open');
    panel.removeAttribute('role');
    panel.removeAttribute('aria-modal');
    panel.removeAttribute('aria-label');
    panel.hidden = !wide.matches;
    for (const [element, inert] of outside) element.inert = inert;
    outside = [];
    if (wasOpen && restore && toggle.isConnected) toggle.focus({ preventScroll: true });
  }
  function show() {
    if (disposed || wide.matches || open) return;
    open = true;
    panel.hidden = false;
    root.setAttribute('data-open', '');
    panel.setAttribute('role', 'dialog');
    panel.setAttribute('aria-label', 'Principal');
    panel.setAttribute('aria-modal', 'true');
    toggle.setAttribute('aria-expanded', 'true');
    // Inert siblings along the ancestor path, never a drawer ancestor.
    for (let node = panel; node !== doc.body; node = node.parentElement) {
      for (const sibling of node.parentElement.children) {
        if (sibling !== node && sibling !== backdrop) {
          outside.push([sibling, sibling.inert]);
          sibling.inert = true;
        }
      }
    }
    closeButton.focus({ preventScroll: true });
  }
  function resize() {
    const focus = doc.activeElement;
    const inside = panel.contains(focus);
    close(false);
    if (inside || wide.matches && focus === toggle) {
      if (wide.matches) reachable()[0]?.focus({ preventScroll: true });
      else toggle.focus({ preventScroll: true });
    }
  }
  listen(toggle, 'click', show); // Native button supplies Enter/Space activation.
  listen(closeButton, 'click', () => close());
  listen(backdrop, 'click', () => close());
  listen(panel, 'click', event => { if (event.target.closest('a[href]')) close(); });
  listen(wide, 'change', resize);
  listen(doc, 'keydown', event => {
    if (!open) return;
    if (event.key === 'Escape') { event.preventDefault(); close(); }
    if (event.key !== 'Tab') return;
    const items = reachable();
    const index = items.indexOf(doc.activeElement);
    if (index < 0 || event.shiftKey && index === 0 || !event.shiftKey && index === items.length - 1) {
      event.preventDefault();
      (event.shiftKey ? items.at(-1) : items[0])?.focus();
    }
  });
  root.setAttribute('data-ready', '');
  close(false);
  const controller = {
    close() { if (!disposed) close(); },
    dispose() {
      if (disposed) return;
      close();
      disposed = true;
      for (const remove of listeners) remove();
      root.removeAttribute('data-ready');
      panel.hidden = false;
      instances.delete(root);
    }
  };
  instances.set(root, controller);
  return controller;
}
