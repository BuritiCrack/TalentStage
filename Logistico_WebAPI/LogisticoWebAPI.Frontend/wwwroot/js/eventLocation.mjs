// Leaflet is loaded locally by index.html; adapter injection keeps tests tile/network-free.
export function mount(element, callback, options) {
    return DotNet.createJSObjectReference(create(element, callback, options));
}

// The input has no event-form owner, so Enter cannot submit an event even if map loading fails.
export function bindSearch(element, callback) {
    const keydown = event => {
        if (event.key !== 'Enter' || event.isComposing) return;
        event.preventDefault();
        Promise.resolve(callback.invokeMethodAsync('SearchRequested', element.value)).catch(() => {});
    };
    element.addEventListener('keydown', keydown);
    return DotNet.createJSObjectReference({ dispose() { element.removeEventListener('keydown', keydown); } });
}

export function create(element, callback, options, L = globalThis.L) {
    if (!L) throw new Error('Leaflet no disponible');
    let disposed = false, marker;
    const valid = (lat, lng) => Number.isFinite(lat) && Number.isFinite(lng) && Math.abs(lat) <= 90 && Math.abs(lng) <= 180;
    const notify = (method, ...args) => {
        if (!disposed) Promise.resolve(callback.invokeMethodAsync(method, options.generation, ...args)).catch(() => {});
    };
    const map = L.map(element).setView([4, -73], 5);
    try {
        L.tileLayer(options.tileUrl, { attribution: options.attribution, maxZoom: options.maxZoom })
            .addTo(map).on('tileerror', () => notify('MapStatus', 'No se pudieron cargar las imágenes del mapa. Conserva el lugar escrito o consulta con el organizador; Cómo llegar sigue disponible si hay un punto confirmado.'));
        function set(lat, lng) {
            if (disposed) return;
            if (!valid(lat, lng)) { marker?.remove(); marker = undefined; return; }
            if (marker) marker.setLatLng([lat, lng]);
            else {
                marker = L.marker([lat, lng], { draggable: !options.readOnly }).addTo(map);
                const selectedMarker = marker;
                if (!options.readOnly) marker.on('dragend', () => {
                    if (disposed || marker !== selectedMarker) return;
                    const point = selectedMarker.getLatLng();
                    if (valid(point.lat, point.lng)) notify('PointChanged', point.lat, point.lng);
                });
            }
            map.setView([lat, lng], 15);
        }
        set(options.latitude, options.longitude);
        if (!options.readOnly) map.on('click', ({ latlng }) => {
            if (disposed || !valid(latlng.lat, latlng.lng)) return;
            set(latlng.lat, latlng.lng);
            notify('PointChanged', latlng.lat, latlng.lng);
        });
        return { set, dispose() { if (disposed) return; disposed = true; map.off(); map.remove(); marker = undefined; } };
    } catch (error) { map.remove(); throw error; }
}
