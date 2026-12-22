using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Frontend.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Frontend.Shared;

public partial class EventLocation
{
    [Parameter] public double? Latitude { get; set; }
    [Parameter] public double? Longitude { get; set; }
    [Parameter] public bool Editable { get; set; }
    [Parameter] public string? Place { get; set; }
    [Parameter] public EventCallback<string> PlaceChanged { get; set; }
    [Parameter] public EventCallback<EventLocationPoint> Changed { get; set; }
    [Inject] public IJSRuntime JS { get; set; } = null!;
    [Inject] public IServiceProvider Services { get; set; } = null!;

    private readonly string mapId = "event-location-" + Guid.NewGuid().ToString("N");
    private readonly SemaphoreSlim interop = new(1, 1);
    private ElementReference mapElement, placeElement;
    private IJSObjectReference? module, map, searchKeys;
    private CancellationTokenSource? searchCancellation;
    private int searchVersion;
    private string? previousPlace, searchStatus;
    private IReadOnlyList<EventLocationResultDTO> results = [];
    private DotNetObjectReference<EventLocation>? reference;
    private int generation, renderedGeneration = -1;
    private bool expanded, disposed, initialized, failed;
    private (double?, double?, bool) previous;
    private string? status;
    private string? NavigationUrl => EventLocationNavigation.Url(Latitude, Longitude);
    private bool ShowMap => Editable || (expanded && NavigationUrl is not null);

    protected override void OnParametersSet()
    {
        if (previousPlace != Place) { CancelSearch(); previousPlace = Place; }
        var current = (Latitude, Longitude, Editable);
        if (initialized && previous == current) return;
        CancelSearch();
        initialized = true;
        previous = current;
        generation++;

    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await interop.WaitAsync();
        try
        {
            if (disposed || failed) return;
            if (Editable && searchKeys is null)
            {
                module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/eventLocation.mjs");
                if (disposed) return;
                reference ??= DotNetObjectReference.Create(this);
                searchKeys = await module.InvokeAsync<IJSObjectReference>("bindSearch", placeElement, reference);
            }
            if (failed) return;
            if (map is not null && (!ShowMap || renderedGeneration != generation))
                await ReleaseMap();
            if (!ShowMap || map is not null) return;
            var version = generation;
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/eventLocation.mjs");
            if (disposed) return;
            reference ??= DotNetObjectReference.Create(this);
            // Public map settings are optional; text-only hosts need no map configuration service.
            var configuration = Services.GetService(typeof(IConfiguration)) as IConfiguration;
            map = await module.InvokeAsync<IJSObjectReference>("mount", mapElement, reference, new
            {
                latitude = Latitude, longitude = Longitude, readOnly = !Editable, generation = version,
                tileUrl = configuration?["EventMap:TileUrl"] ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png",
                attribution = configuration?["EventMap:Attribution"] ?? "&copy; <a href=\"https://www.openstreetmap.org/copyright\">OpenStreetMap</a> contributors",
                maxZoom = int.TryParse(configuration?["EventMap:MaxZoom"], out var zoom) ? zoom : 19
            });
            renderedGeneration = version;
            if (disposed) await ReleaseMap();
            else if (version != generation || !ShowMap) await InvokeAsync(StateHasChanged);
        }
        catch (JSException exception)
        {
            if (!disposed)
            {
                var logger = Services.GetService(typeof(ILogger<EventLocation>)) as ILogger<EventLocation>;
                logger?.LogError(exception, "The event map could not be loaded or updated.");
                failed = true;
                status = "No se pudo cargar el mapa. Conserva el lugar escrito o consulta con el organizador; Cómo llegar sigue disponible si hay un punto confirmado.";
                await InvokeAsync(StateHasChanged);
            }
        }
        finally { interop.Release(); }
    }

    [JSInvokable]
    public async Task PointChanged(int version, double latitude, double longitude)
    {
        if (disposed || !Editable || version != generation || EventLocationNavigation.Url(latitude, longitude) is null) return;
        CancelSearch();
        await Changed.InvokeAsync(new EventLocationPoint(latitude, longitude));
    }

    [JSInvokable]
    public Task MapStatus(int version, string message)
    {
        if (disposed || version != generation) return Task.CompletedTask;
        status = message;
        return InvokeAsync(StateHasChanged);
    }

    private async Task PlaceInput(ChangeEventArgs args)
    {
        if (disposed || !Editable) return;
        CancelSearch();
        Place = args.Value?.ToString() ?? "";
        previousPlace = Place;
        await PlaceChanged.InvokeAsync(Place);
    }

    [JSInvokable]
    public async Task SearchRequested(string query)
    {
        if (disposed || !Editable) return;
        if (Place != query) await PlaceInput(new ChangeEventArgs { Value = query });
        // JS callbacks do not get Blazor's automatic event-handler renders.
        var searching = Search();
        var version = searchVersion;
        Task RenderCurrentSearch() => InvokeAsync(() =>
        {
            if (!disposed && version == searchVersion) StateHasChanged();
        });
        await RenderCurrentSearch();
        await searching;
        await RenderCurrentSearch();
    }

    private async Task Search()
    {
        if (disposed || !Editable) return;
        CancelSearch();
        var query = Place?.Trim() ?? "";
        if (query.Length is < 3 or > 100)
        {
            searchStatus = "Escribe un lugar o dirección de entre 3 y 100 caracteres.";
            return;
        }
        var version = searchVersion;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        searchCancellation = cancellation;
        searchStatus = "Buscando lugares…";
        try
        {
            var http = Services.GetService(typeof(HttpClient)) as HttpClient;
            if (http is null) throw new HttpRequestException();
            using var response = await http.GetAsync("/api/events/locations/search?query=" + Uri.EscapeDataString(query), cancellation.Token);
            if (disposed || version != searchVersion) return;
            if (response.StatusCode == HttpStatusCode.GatewayTimeout)
            {
                searchStatus = "La búsqueda agotó el tiempo de espera. Conserva el lugar escrito o elige un punto en el mapa.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var found = await response.Content.ReadFromJsonAsync<List<EventLocationResultDTO>>(cancellationToken: cancellation.Token) ?? [];
            if (disposed || version != searchVersion) return;
            results = found.Where(r => !string.IsNullOrWhiteSpace(r.Label) &&
                EventLocationNavigation.Url(r.Latitude, r.Longitude) is not null).Take(5).ToArray();
            searchStatus = results.Count == 0 ? "No se encontraron lugares. Conserva el texto, prueba otra dirección o elige un punto en el mapa." : "Selecciona un resultado para confirmar el punto.";
        }
        catch (OperationCanceledException)
        {
            if (!disposed && version == searchVersion)
                searchStatus = "La búsqueda agotó el tiempo de espera. Conserva el lugar escrito o elige un punto en el mapa.";
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException)
        {
            if (!disposed && version == searchVersion)
                searchStatus = "No se pudo buscar el lugar. Conserva el lugar escrito o consulta con el organizador.";
        }
        finally { if (ReferenceEquals(searchCancellation, cancellation)) searchCancellation = null; }
    }

    private async Task Select(EventLocationResultDTO result)
    {
        if (disposed || !Editable || !results.Contains(result)) return;
        CancelSearch();
        // Keep the human's Place/query, including when the full provider label exceeds Place's 100 characters.
        await Changed.InvokeAsync(new EventLocationPoint(result.Latitude, result.Longitude));
    }

    private void CancelSearch()
    {
        searchVersion++;
        searchCancellation?.Cancel();
        results = [];
        searchStatus = null;
    }

    private Task Clear()
    {
        CancelSearch();
        return Changed.InvokeAsync(new EventLocationPoint(null, null));
    }

    private async Task ReleaseMap()
    {
        if (map is null) return;
        try { await map.InvokeVoidAsync("dispose"); }
        finally { await map.DisposeAsync(); map = null; }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        CancelSearch();
        generation++;
        await interop.WaitAsync();
        try
        {
            try { await ReleaseMap(); }
            finally
            {
                if (searchKeys is not null)
                {
                    await searchKeys.InvokeVoidAsync("dispose");
                    await searchKeys.DisposeAsync();
                }
                if (module is not null) await module.DisposeAsync();
            }
        }
        catch (JSException) { /* Browser navigation can disconnect pending interop. */ }
        finally { reference?.Dispose(); interop.Release(); }
    }
}
