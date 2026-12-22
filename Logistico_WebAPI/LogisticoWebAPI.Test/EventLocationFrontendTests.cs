using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Pages.Events;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Frontend.Repositories;
using System.Net;
using Microsoft.AspNetCore.Components.Forms;
using LogisticoWebAPI.Frontend.Shared;
using LogisticoWebAPI.Frontend.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
[DoNotParallelize]
public class EventLocationFrontendTests
{
    [TestMethod]
    public async Task PickerRendersBeforeInteropAndOnlyExplicitValidCurrentSelectionChangesState()
    {
        var changes = new List<EventLocationPoint>();
        var js = new MapJs();
        await using var renderer = NewRenderer(js);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            await renderer.Start(component, new() { ["Editable"] = true,
                ["Changed"] = EventCallback.Factory.Create<EventLocationPoint>(new object(), (EventLocationPoint p) => changes.Add(p)) });
            Assert.IsTrue(renderer.Text().Contains("Sin punto confirmado"));
            Assert.IsTrue(js.Created);
            Assert.AreEqual(0, changes.Count);
            await component.PointChanged(js.Generation, 0, 180);
            CollectionAssert.AreEqual(new[] { new EventLocationPoint(0, 180) }, changes);
            await component.PointChanged(js.Generation - 1, 4, 5);
            await component.PointChanged(js.Generation, double.NaN, 5);
            Assert.AreEqual(1, changes.Count);
            await component.DisposeAsync();
            await component.PointChanged(js.Generation, 4, 5);
            Assert.AreEqual(1, changes.Count);
            Assert.IsTrue(js.Disposed);
        });
    }

    [TestMethod]
    public async Task ReadonlyHasLazyMapNavigationAndCannotPublishChanges()
    {
        var js = new MapJs(); var changes = 0;
        await using var renderer = NewRenderer(js);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            await renderer.Start(component, new() { ["Latitude"] = 4.6, ["Longitude"] = -74d,
                ["Changed"] = EventCallback.Factory.Create<EventLocationPoint>(new object(), (EventLocationPoint _) => changes++) });
            Assert.IsFalse(js.Created);
            Assert.IsFalse(renderer.Text().Contains("Buscar"));
            Assert.IsFalse(renderer.Text().Contains("Latitud"));
            Assert.IsFalse(renderer.Text().Contains("Longitud"));
            StringAssert.Contains(renderer.Text(), "Cómo llegar");
            StringAssert.Contains(renderer.Text(), "destination=4.6%2C-74");
            await component.PointChanged(js.Generation, 1, 2);
            Assert.AreEqual(0, changes);
            await renderer.Click();
            Assert.IsTrue(js.Created);
            await component.MapStatus(js.Generation, "No se pudieron cargar las imágenes del mapa.");
            StringAssert.Contains(renderer.Text(), "No se pudieron cargar");
            StringAssert.Contains(renderer.Text(), "destination=4.6%2C-74");
        });
    }

    [TestMethod]
    public async Task LegacyNullCoordinatesHaveNoNavigationOrMapAndNoInventedPoint()
    {
        var js = new MapJs();
        await using var renderer = NewRenderer(js);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Start(new EventLocation(), new());
            StringAssert.Contains(renderer.Text(), "Sin punto confirmado");
            Assert.IsFalse(renderer.Text().Contains("maps/dir"));
            Assert.IsFalse(js.Created);
        });
    }

    [TestMethod]
    public async Task JavaScriptFailureLeavesHumanAddressAndSpanishStatus()
    {
        await using var renderer = NewRenderer(new MapJs { Fail = true });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Start(new EventLocation(), new() { ["Editable"] = true });
            StringAssert.Contains(renderer.Text(), "No se pudo cargar el mapa");
            StringAssert.Contains(renderer.Text(), "Lugar o dirección");
            StringAssert.Contains(renderer.Text(), "Buscar");
            Assert.IsFalse(renderer.Text().Contains("Latitud"));
            Assert.IsFalse(renderer.Text().Contains("Longitud"));
        });
    }

    [TestMethod]
    public async Task ExplicitHumanSearchRequiresSelectionPreservesQueryAndClearOnlyClearsPoint()
    {
        var changes = new List<EventLocationPoint>();
        var provider = new SearchProvider();
        await using var renderer = NewRenderer(new MapJs(), http: new HttpClient(provider) { BaseAddress = new Uri("https://app.example/") });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Start(new EventLocation(), new() { ["Editable"] = true, ["Place"] = "Entrada norte",
                ["Changed"] = EventCallback.Factory.Create<EventLocationPoint>(new object(), (EventLocationPoint p) => changes.Add(p)) });
            await renderer.Input(0, "ab");
            await renderer.Click();
            Assert.AreEqual(0, provider.Calls);
            StringAssert.Contains(renderer.Text(), "3 y 100");
            await renderer.Input(0, "estadio atanacio girardot");
            Assert.AreEqual(0, provider.Calls, "No autocomplete");
            await renderer.Click();
            Assert.AreEqual(1, provider.Calls);
            Assert.AreEqual(0, changes.Count, "No automatically selected point");
            StringAssert.Contains(renderer.Text(), provider.Label);
            StringAssert.Contains(renderer.Text(), "openstreetmap.org/copyright");
            await renderer.Click(2);
            CollectionAssert.AreEqual(new[] { new EventLocationPoint(6.2, -75.5) }, changes);
            StringAssert.Contains(renderer.Text(), "estadio atanacio girardot");
            await renderer.Click(1);
            CollectionAssert.AreEqual(new[] { new EventLocationPoint(6.2, -75.5), new EventLocationPoint(null, null) }, changes);
        });
    }

    [DataTestMethod]
    [DataRow(200)]
    [DataRow(502)]
    public async Task EnterSearchRendersResultsAndProviderErrorsWithoutParentRender(int statusCode)
    {
        // Arrange: identical query/Place bypasses PlaceChanged and any parent render.
        const string query = "estadio atanacio girardot";
        var provider = new SearchProvider { Status = (HttpStatusCode)statusCode };
        var changes = 0;
        var placeChanges = 0;
        await using var renderer = NewRenderer(new MapJs(), http: new HttpClient(provider) { BaseAddress = new Uri("https://app.example/") });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            await renderer.Start(component, new() { ["Editable"] = true, ["Place"] = query,
                ["Latitude"] = 4d, ["Longitude"] = -73d,
                ["PlaceChanged"] = EventCallback.Factory.Create<string>(new object(), (string _) => placeChanges++),
                ["Changed"] = EventCallback.Factory.Create<EventLocationPoint>(new object(), (EventLocationPoint _) => changes++) });
            Assert.AreEqual(0, provider.Calls);

            // Act: the JS entrypoint is not a dispatched Blazor button event.
            await component.SearchRequested(query);

            // Assert: inspect existing frames, without a forced rerender or another UI action.
            Assert.AreEqual(1, provider.Calls);
            StringAssert.Contains(renderer.Text(), statusCode == 200 ? provider.Label : "No se pudo buscar el lugar.");
            StringAssert.Contains(renderer.Text(), query);
            StringAssert.Contains(renderer.Text(), "destination=4%2C-73");
            Assert.AreEqual(0, changes, "Enter must not automatically confirm a result.");
            Assert.AreEqual(0, placeChanges, "Rendering must not depend on a parent callback.");
        });
    }

    [TestMethod]
    public async Task EnterSearchRendersLoadingWithoutRevivingStaleOrDisposedResults()
    {
        // Arrange: the provider deliberately ignores cancellation, exercising late-response guards.
        const string query = "calle tal # 23 - 45";
        var provider = new SearchProvider { Pending = new TaskCompletionSource<HttpResponseMessage>() };
        await using var renderer = NewRenderer(new MapJs(), http: new HttpClient(provider) { BaseAddress = new Uri("https://app.example/") });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            await renderer.Start(component, new() { ["Editable"] = true, ["Place"] = query });

            // Act: pause the direct JS callback while its request is pending.
            var searching = component.SearchRequested(query);
            try
            {
                // Assert: loading must render without a button event or parent notification.
                StringAssert.Contains(renderer.Text(), "Buscando lugares…");
                await renderer.Input(0, "Nueva entrada");
            }
            finally
            {
                provider.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SearchProvider.Valid) });
                await searching;
            }
            StringAssert.Contains(renderer.Text(), "Nueva entrada");
            Assert.IsFalse(renderer.Text().Contains(provider.Label));
            Assert.IsFalse(renderer.Text().Contains("Buscando lugares…"));

            provider.Pending = new TaskCompletionSource<HttpResponseMessage>();
            searching = component.SearchRequested("Nueva entrada");
            await component.DisposeAsync();
            var beforeCompletion = renderer.Text();
            provider.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SearchProvider.Valid) });
            await searching;
            Assert.AreEqual(beforeCompletion, renderer.Text(), "Disposal must not trigger a late render.");
            await component.SearchRequested(query);
            Assert.AreEqual(2, provider.Calls);
        });
    }

    [TestMethod]
    public async Task SearchFailureEmptyAndLateResponseRetainAddressAndPoint()
    {
        var provider = new SearchProvider();
        var changes = new List<EventLocationPoint>();
        await using var renderer = NewRenderer(new MapJs(), http: new HttpClient(provider) { BaseAddress = new Uri("https://app.example/") });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            await renderer.Start(component, new() { ["Editable"] = true, ["Place"] = "calle tal # 23 - 45", ["Latitude"] = 4d, ["Longitude"] = -73d,
                ["Changed"] = EventCallback.Factory.Create<EventLocationPoint>(new object(), (EventLocationPoint p) => changes.Add(p)) });
            provider.Json = "[]";
            await renderer.Click();
            StringAssert.Contains(renderer.Text(), "No se encontraron");
            provider.Status = HttpStatusCode.GatewayTimeout;
            await renderer.Click();
            StringAssert.Contains(renderer.Text(), "tiempo");
            provider.Status = HttpStatusCode.BadGateway;
            await renderer.Click();
            StringAssert.Contains(renderer.Text(), "Conserva el lugar escrito");
            Assert.AreEqual(0, changes.Count);
            StringAssert.Contains(renderer.Text(), "destination=4%2C-73");
            provider.Pending = new TaskCompletionSource<HttpResponseMessage>();
            var searching = renderer.Click();
            StringAssert.Contains(renderer.Text(), "Buscando");
            await renderer.Input(0, "Nueva entrada");
            provider.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SearchProvider.Valid) });
            await searching;
            Assert.IsFalse(renderer.Text().Contains(provider.Label));
            StringAssert.Contains(renderer.Text(), "Nueva entrada");
            Assert.AreEqual(0, changes.Count);
            await component.DisposeAsync();
        });
    }

    [TestMethod]
    public async Task DisposeDuringPendingMapCreationReleasesReturnedMapAndRejectsLateCallbacks()
    {
        var js = new MapJs { Pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var renderer = NewRenderer(js);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = new EventLocation();
            var rendering = renderer.Start(component, new() { ["Editable"] = true });
            Assert.IsTrue(js.Created);
            var disposal = component.DisposeAsync().AsTask();
            Assert.IsFalse(disposal.IsCompleted);
            js.Pending.SetResult();
            await rendering;
            await disposal;
            Assert.IsTrue(js.Disposed);
            await component.MapStatus(js.Generation, "actualización obsoleta");
            Assert.IsFalse(renderer.Text().Contains("actualización obsoleta"));
        });
    }

    [TestMethod]
    public async Task SharedFormSelectionMarksBothFieldsDirtyAndPreservesOtherFieldsAcrossParentRenders()
    {
        var js = new MapJs();
        await using var renderer = NewRenderer(js);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var dto = new EventDTO { Name = "Evento", Place = "Entrada norte", Photo = "https://example.org/photo.jpg",
                StartDate = new DateTime(2030, 1, 1, 8, 0, 0) };
            await renderer.StartForm(dto);
            var context = renderer.Components<EditForm>().Single().EditContext!;
            Assert.IsFalse(context.IsModified());
            var picker = renderer.Components<EventLocation>().Single();
            await picker.PointChanged(js.Generation, 4.6, -74);
            Assert.AreEqual(4.6, dto.Latitude);
            Assert.AreEqual(-74, dto.Longitude);
            Assert.IsTrue(context.IsModified(context.Field(nameof(dto.Latitude))));
            Assert.IsTrue(context.IsModified(context.Field(nameof(dto.Longitude))));
            await renderer.RerenderForm(dto);
            Assert.AreSame(context, renderer.Components<EditForm>().Single().EditContext);
            Assert.IsTrue(context.IsModified());
            Assert.AreEqual("Entrada norte", dto.Place);
            Assert.AreEqual("Evento", dto.Name);
            Assert.AreEqual("https://example.org/photo.jpg", dto.Photo);
            Assert.AreEqual(new DateTime(2030, 1, 1, 8, 0, 0), dto.StartDate);
            await picker.Changed.InvokeAsync(new EventLocationPoint(null, null));
            Assert.IsNull(dto.Latitude); Assert.IsNull(dto.Longitude);
            Assert.AreEqual("Entrada norte", dto.Place);
            await picker.PlaceChanged.InvokeAsync("calle tal # 23 - 45");
            Assert.AreEqual("calle tal # 23 - 45", dto.Place);
            Assert.IsNull(dto.Latitude); Assert.IsNull(dto.Longitude);
            Assert.IsTrue(context.IsModified(context.Field(nameof(dto.Place))));
            await renderer.RerenderForm(dto);
            Assert.AreSame(context, renderer.Components<EditForm>().Single().EditContext);
        });
    }

    [DataTestMethod]
    [DataRow(null, null)]
    [DataRow(0d, 0d)]
    [DataRow(4.6, -74d)]
    public async Task EditReconstructionPreservesCoordinatesAndExistingAddressFields(double? latitude, double? longitude)
    {
        var saved = new Event { Id = 3, Name = "Evento guardado", Place = "Entrada escrita", Latitude = latitude,
            Longitude = longitude, Description = "Descripción", Photo = "https://example.org/photo.jpg", Payment = 123 };
        await using var renderer = NewRenderer(new MapJs(), new EventRepository(saved));
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.StartEdit();
            var dto = renderer.Components<EventForm>().Single().EventDTO;
            Assert.AreEqual(latitude, dto.Latitude); Assert.AreEqual(longitude, dto.Longitude);
            Assert.AreEqual(saved.Place, dto.Place); Assert.AreEqual(saved.Name, dto.Name);
            Assert.AreEqual(saved.Description, dto.Description); Assert.AreEqual(saved.Photo, dto.Photo);
            Assert.AreEqual(saved.Payment, dto.Payment);
            Assert.IsFalse(renderer.Components<EditForm>().Single().EditContext!.IsModified());
        });
    }

    private static MapRenderer NewRenderer(MapJs js, IRepository? repository = null, HttpClient? http = null)
    {
        var collection = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(js)
            .AddSingleton<NavigationManager>(new MapNavigation())
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        if (repository is not null) collection.AddSingleton(repository);
        if (http is not null) collection.AddSingleton(http);
        collection.AddSweetAlert2();
        var services = collection.BuildServiceProvider();
        return new MapRenderer(services, services.GetRequiredService<ILoggerFactory>());
    }

#pragma warning disable BL0006
    private sealed class MapRenderer : Renderer
    {
        private readonly IServiceProvider services;
        public MapRenderer(IServiceProvider services, ILoggerFactory logger) : base(services, logger) => this.services = services;
        private int root;
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override void HandleException(Exception exception) => throw new InvalidOperationException("Render failed", exception);
        protected override Task UpdateDisplayAsync(in RenderBatch batch) => Task.CompletedTask;
        public Task Start(EventLocation component, Dictionary<string, object?> parameters)
        {
            component.JS = services.GetRequiredService<IJSRuntime>();
            component.Services = services;
            root = AssignRootComponentId(component);
            return RenderRootComponentAsync(root, ParameterView.FromDictionary(parameters));
        }
        public Task StartEdit()
        {
            root = AssignRootComponentId(InstantiateComponent(typeof(EventEdit)));
            return RenderRootComponentAsync(root, ParameterView.FromDictionary(new Dictionary<string, object?> { ["Id"] = 3 }));
        }
        public Task StartForm(EventDTO dto)
        {
            root = AssignRootComponentId(InstantiateComponent(typeof(EventForm)));
            return RerenderForm(dto);
        }
        public Task RerenderForm(EventDTO dto) => RenderRootComponentAsync(root,
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["EventDTO"] = dto }));
        private IEnumerable<RenderTreeFrame> Frames(int id)
        {
            var frames = GetCurrentRenderTreeFrames(id);
            foreach (var frame in frames.Array.Take(frames.Count))
            {
                yield return frame;
                if (frame.FrameType == RenderTreeFrameType.Component)
                    foreach (var child in Frames(frame.ComponentId)) yield return child;
            }
        }
        public IEnumerable<T> Components<T>() => Frames(root).Where(f => f.FrameType == RenderTreeFrameType.Component)
            .Select(f => f.Component).OfType<T>();
        public string Text() => string.Join(" ", Frames(root)
            .Select(f => f.FrameType switch { RenderTreeFrameType.Text => f.TextContent, RenderTreeFrameType.Markup => f.MarkupContent,
                RenderTreeFrameType.Attribute => f.AttributeValue?.ToString(), _ => "" }));
        public Task Click(int index = 0) => Dispatch("onclick", index, new MouseEventArgs());
        public Task Input(int index, string value) => Dispatch("oninput", index, new ChangeEventArgs { Value = value });
        private Task Dispatch(string name, int index, EventArgs args)
        {
            var handler = Frames(root).Where(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name).ElementAt(index);
            return DispatchEventAsync(handler.AttributeEventHandlerId, null, args);
        }
    }
#pragma warning restore BL0006

    private sealed class SearchProvider : HttpMessageHandler
    {
        public const string Valid = "[{\"label\":\"Estadio, Medellín, Colombia, entrada completa que no se recorta aunque la etiqueta del proveedor tenga más de cien caracteres\",\"latitude\":6.2,\"longitude\":-75.5}]";
        public string Label => "Estadio, Medellín, Colombia, entrada completa que no se recorta aunque la etiqueta del proveedor tenga más de cien caracteres";
        public int Calls;
        public string Json = Valid;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public TaskCompletionSource<HttpResponseMessage>? Pending;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            StringAssert.Contains(request.RequestUri!.PathAndQuery, "/api/events/locations/search?query=");
            return Pending?.Task ?? Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Json) });
        }
    }

    private sealed class MapNavigation : NavigationManager
    {
        public MapNavigation() => Initialize("http://localhost/", "http://localhost/events/edit/3");
        protected override void SetNavigationLockState(bool value) { }
        protected override void NavigateToCore(string uri, bool forceLoad) { }
    }

    private sealed class EventRepository(Event saved) : IRepository
    {
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Assert.AreEqual("/api/events/3", url);
            return Task.FromResult(new HttpResponseWrapper<T>((T)(object)saved, false, new HttpResponseMessage(HttpStatusCode.OK)));
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => throw new NotSupportedException();
    }

    private sealed class MapJs : IJSRuntime, IJSObjectReference
    {
        public bool Created, Disposed, Fail;
        public int Generation;
        public TaskCompletionSource? Pending;
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
        {
            if (Fail) throw new JSException("offline");
            if (identifier == "mount")
            {
                Created = true;
                var options = args![2]!;
                Generation = (int)options.GetType().GetProperty("generation")!.GetValue(options)!;
                if (Pending is not null) return new ValueTask<T>(WaitForCreation<T>());
            }
            if (identifier == "dispose") Disposed = true;
            return ValueTask.FromResult(identifier is "import" or "mount" or "bindSearch" ? (T)(object)this : default!);
        }
        private async Task<T> WaitForCreation<T>() { await Pending!.Task; return (T)(object)this; }
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args) => InvokeAsync<T>(identifier, args);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
