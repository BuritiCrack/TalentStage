import { test } from 'node:test';
import assert from 'node:assert/strict';
import { create, mount, bindSearch } from '../LogisticoWebAPI.Frontend/wwwroot/js/eventLocation.mjs';

function fixture(readOnly = false, latitude = null, longitude = null, reject = false) {
    const events = {}, markerEvents = {}, tiles = {}, calls = [], markers = [];
    const map = { setView(p, z) { this.view = [p, z]; return this; }, on(n, f) { events[n] = f; return this; }, off() {}, remove() { this.removed = true; } };
    const L = { map: () => map, tileLayer(url, options) { tiles.url = url; tiles.options = options; return { addTo() { return this; }, on(n, f) { tiles[n] = f; return this; } }; },
        marker(point, options) { const marker = { point, options, addTo() { return this; }, on(n, f) { markerEvents[n] = f; return this; }, setLatLng(p) { this.point = p; }, getLatLng() { return { lat: this.point[0], lng: this.point[1] }; }, remove() { this.removed = true; } }; markers.push(marker); return marker; } };
    const callback = { invokeMethodAsync(...args) { calls.push(args); return reject ? Promise.reject(new Error('disposed callback')) : Promise.resolve(); } };
    const handle = create({}, callback, { readOnly, latitude, longitude, generation: 7, tileUrl: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png', attribution: 'OSM', maxZoom: 19 }, L);
    return { handle, events, markerEvents, map, calls, markers, tiles, L };
}

test('neutral Colombia viewport has no invented selection; click and drag publish only valid pairs', () => {
    const f = fixture();
    assert.deepEqual(f.map.view, [[4, -73], 5]);
    assert.equal(f.markers.length, 0);
    assert.equal(f.calls.length, 0);
    f.events.click({ latlng: { lat: 4.6, lng: -74 } });
    assert.deepEqual(f.markers[0].point, [4.6, -74]);
    assert.deepEqual(f.calls.pop(), ['PointChanged', 7, 4.6, -74]);
    f.markers[0].point = [0, 180]; f.markerEvents.dragend();
    assert.deepEqual(f.calls.pop(), ['PointChanged', 7, 0, 180]);
    f.events.click({ latlng: { lat: NaN, lng: 0 } });
    f.events.click({ latlng: { lat: 91, lng: 0 } });
    assert.equal(f.calls.length, 0);
});

test('set and clear never echo changes; disposal blocks stale handlers and is idempotent', () => {
    const f = fixture();
    f.handle.set(90, -180); assert.deepEqual(f.markers[0].point, [90, -180]);
    f.handle.set(null, null); assert.equal(f.markers[0].removed, true);
    assert.doesNotThrow(() => f.markerEvents.dragend());
    f.handle.set(1, null); assert.equal(f.markers.length, 1);
    assert.equal(f.calls.length, 0);
    f.handle.dispose(); f.handle.dispose();
    f.events.click({ latlng: { lat: 1, lng: 2 } }); f.handle.set(1, 2);
    assert.equal(f.calls.length, 0); assert.equal(f.markers.length, 1); assert.equal(f.map.removed, true);
});

test('readonly map displays confirmed point without editable handlers; instances are isolated', () => {
    const a = fixture(true, 0, 0), b = fixture();
    assert.deepEqual(a.markers[0].point, [0, 0]);
    assert.equal(a.markers[0].options.draggable, false);
    assert.equal(a.events.click, undefined); assert.equal(a.markerEvents.dragend, undefined);
    b.handle.set(2, 3); a.handle.dispose();
    assert.equal(b.map.removed, undefined); assert.equal(a.calls.length, 0);
    assert.equal(a.tiles.options.attribution, 'OSM'); assert.equal(a.tiles.options.maxZoom, 19);
});

test('tile failures report Spanish fallback status and ignore disposed events', () => {
    const f = fixture(); f.tiles.tileerror();
    assert.deepEqual(f.calls.pop(), ['MapStatus', 7, 'No se pudieron cargar las imágenes del mapa. Conserva el lugar escrito o consulta con el organizador; Cómo llegar sigue disponible si hay un punto confirmado.']);
    f.handle.dispose(); f.tiles.tileerror(); assert.equal(f.calls.length, 0);
});

test('rejected callback promises are handled during navigation/disposal', async () => {
    const f = fixture(false, null, null, true);
    f.events.click({ latlng: { lat: 1, lng: 2 } });
    f.tiles.tileerror();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(f.calls.length, 2);
    f.handle.dispose();
    assert.doesNotThrow(() => f.events.click({ latlng: { lat: 1, lng: 2 } }));
});

test('only explicit Enter searches and prevents event submission; disposal removes handler', () => {
    const listeners = {}, calls = [];
    const element = { value: 'calle tal # 23 - 45', addEventListener(n, f) { listeners[n] = f; }, removeEventListener(n, f) { assert.equal(listeners[n], f); delete listeners[n]; } };
    const handle = bindSearch(element, { invokeMethodAsync(...args) { calls.push(args); return Promise.resolve(); } });
    let prevented = 0;
    const event = key => ({ key, preventDefault() { prevented++; }, isComposing: false });
    listeners.keydown(event('a')); assert.equal(calls.length, 0);
    listeners.keydown(event('Enter'));
    assert.deepEqual(calls, [['SearchRequested', 'calle tal # 23 - 45']]);
    assert.equal(prevented, 1);
    handle.dispose(); assert.equal(listeners.keydown, undefined);
});

test('Blazor object-reference returns expose dispose for map replacement and search cleanup', async t => {
    assert.throws(() => create({}, {}, {}, undefined), /Leaflet no disponible/);
    const references = new Map();
    globalThis.DotNet = { createJSObjectReference(object) {
        const id = references.size + 1;
        references.set(id, object);
        return { __jsObjectId: id };
    } };
    // .NET 8 createJSCallResult wraps InvokeAsync<IJSObjectReference> returns once.
    const returnedObject = result => references.get(DotNet.createJSObjectReference(result).__jsObjectId);
    const dispose = object => {
        if (typeof object.dispose !== 'function') throw new Error("Could not find 'dispose' ('dispose' was undefined).");
        object.dispose();
    };
    try {
        await t.test('mount returns the actual map handle, including after result selection', () => {
            const first = fixture();
            globalThis.L = first.L;
            const handle = returnedObject(mount({}, { invokeMethodAsync() {} }, { generation: 7 }));
            dispose(handle);
            dispose(handle);
            assert.equal(first.map.removed, true);
            const selected = fixture();
            globalThis.L = selected.L;
            const replacement = returnedObject(mount({}, { invokeMethodAsync() {} }, {
                generation: 8, latitude: 2, longitude: 3
            }));
            assert.equal(typeof replacement.set, 'function');
            assert.deepEqual(selected.markers[0].point, [2, 3]);
            assert.deepEqual(selected.map.view, [[2, 3], 15]);
            assert.equal(selected.calls.length, 0);
            dispose(replacement);
            assert.equal(selected.map.removed, true);
        });
        await t.test('bindSearch returns the actual listener cleanup handle', () => {
            const listeners = {};
            const element = { addEventListener(n, f) { listeners[n] = f; }, removeEventListener(n, f) {
                assert.equal(listeners[n], f); delete listeners[n];
            } };
            const handle = returnedObject(bindSearch(element, { invokeMethodAsync() {} }));
            dispose(handle);
            assert.equal(listeners.keydown, undefined);
        });
    } finally { delete globalThis.L; delete globalThis.DotNet; }
});
