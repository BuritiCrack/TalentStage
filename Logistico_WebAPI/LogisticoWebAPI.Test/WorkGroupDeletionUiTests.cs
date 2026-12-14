using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
// SweetAlertService stores pending JS requests in a static, non-concurrent dictionary.
// Keep this real-service interop suite isolated from method-level test parallelism.
[DoNotParallelize]
public class WorkGroupDeletionUiTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConfirmedDeletionRefreshesCurrentFilteredPageAndDisplaysSuccess(bool lastGroup)
    {
        await WithIndexAsync(true, HttpStatusCode.NoContent, lastGroup, async (renderer, repository, js, navigation) =>
        {
            await renderer.ClickDeleteAsync();
            CollectionAssert.AreEqual(new[] { "/api/workgroups/7" }, repository.Deletes.ToArray());
            CollectionAssert.AreEqual(new[] { "api/accounts/currentuser", ListUrl, PagesUrl, "/api/events/3", "api/events/3/workgroups/unassigned", ListUrl, PagesUrl, "api/events/3/workgroups/unassigned" }, repository.Reads.ToArray());
            Assert.IsFalse(renderer.Markup().Contains("Equipo eliminado"));
            StringAssert.Contains(renderer.Markup(), lastGroup ? "Grupos de Trabajo no encontrados" : "Equipo restante");
            Assert.AreEqual(2, js.Alerts.Count);
            AssertConfirmation(js.Alerts[0]);
            Assert.AreEqual("Grupo de trabajo eliminado.", js.Alerts[1].Html);
            Assert.AreEqual("success", js.Alerts[1].Icon);
            Assert.AreEqual(true, js.Alerts[1].Toast);
            Assert.AreEqual(0, navigation.Destinations.Count);
        });
    }

    [TestMethod]
    public async Task CancelKeepsListAndDoesNotDeleteReloadOrShowSuccess()
    {
        await WithIndexAsync(false, HttpStatusCode.NoContent, false, async (renderer, repository, js, navigation) =>
        {
            var before = renderer.Markup();
            await renderer.ClickDeleteAsync();
            Assert.AreEqual(before, renderer.Markup());
            Assert.AreEqual(0, repository.Deletes.Count);
            AssertInitialReads(repository);
            Assert.AreEqual(1, js.Alerts.Count);
            AssertConfirmation(js.Alerts[0]);
            Assert.AreEqual(0, navigation.Destinations.Count);
        });
    }

    [DataTestMethod]
    [DataRow(400, "No se pudo eliminar.")]
    [DataRow(403, "Acceso prohibido. No tienes permiso para realizar esta acción.")]
    [DataRow(404, "")]
    public async Task RejectedDeletionDoesNotReloadRetryOrReportSuccess(int status, string message)
    {
        await WithIndexAsync(true, (HttpStatusCode)status, false, async (renderer, repository, js, navigation) =>
        {
            var before = renderer.Markup();
            await renderer.ClickDeleteAsync();
            Assert.AreEqual(before, renderer.Markup());
            CollectionAssert.AreEqual(new[] { "/api/workgroups/7" }, repository.Deletes.ToArray());
            AssertInitialReads(repository);
            AssertConfirmation(js.Alerts[0]);
            Assert.IsFalse(js.Alerts.Any(alert => alert.Icon == "success"));
            Assert.AreEqual(status == 404 ? 1 : 2, js.Alerts.Count);
            if (status == 404)
                CollectionAssert.AreEqual(new[] { "/workGroups" }, navigation.Destinations.ToArray());
            else
            {
                Assert.AreEqual("Error", js.Alerts[1].Title);
                Assert.AreEqual(message, js.Alerts[1].Text);
                Assert.AreEqual("error", js.Alerts[1].Icon);
                Assert.AreEqual(0, navigation.Destinations.Count);
            }
        });
    }

    private const string ListUrl = "api/workgroups?page=2&Id=3&filter=Equipo";
    private const string PagesUrl = "api/workgroups/totalPages?eventId=3&filter=Equipo";

    private static void AssertInitialReads(DeletionRepository repository) => CollectionAssert.AreEqual(
        new[] { "api/accounts/currentuser", ListUrl, PagesUrl, "/api/events/3", "api/events/3/workgroups/unassigned" }, repository.Reads.ToArray());

    private static void AssertConfirmation(ObservedAlert alert)
    {
        Assert.AreEqual("warning", alert.Icon);
        Assert.AreEqual(true, alert.ShowCancelButton);
        Assert.AreEqual("Cancelar", alert.CancelButtonText);
        StringAssert.Contains(alert.Text, "Equipo eliminado");
    }

    internal static async Task WithIndexAsync(bool confirm, HttpStatusCode status, bool lastGroup,
        Func<DeletionRenderer, DeletionRepository, DeletionJavaScript, DeletionNavigation, Task> assert)
    {
        var repository = new DeletionRepository(status, lastGroup);
        var js = new DeletionJavaScript(confirm);
        var navigation = new DeletionNavigation();
        var services = new ServiceCollection().AddLogging().AddSingleton<IRepository>(repository)
            .AddSingleton<IJSRuntime>(js).AddSingleton<NavigationManager>(navigation);
        services.AddSweetAlert2();
        services.AddAuthorizationCore();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new DeletionRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.StartAsync();
            StringAssert.Contains(renderer.Markup(), "Equipo eliminado");
            await assert(renderer, repository, js, navigation);
        });
    }

    // This test-only renderer intentionally uses Blazor's render tree to dispatch real clicks.
#pragma warning disable BL0006
    internal sealed class DeletionRenderer(IServiceProvider services, ILoggerFactory logger) : Renderer(services, logger)
    {
        private int root;
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override void HandleException(Exception exception) => throw new InvalidOperationException("Component render failed", exception);
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        public Task StartAsync()
        {
            root = AssignRootComponentId(new DeletionAuthenticatedHost());
            return RenderRootComponentAsync(root, ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["ComponentType"] = typeof(WorkGroupsIndex), ["Role"] = "Admin",
                ["Parameters"] = new Dictionary<string, object?> { ["EventId"] = 3, ["Filter"] = "Equipo", ["Page"] = "2" }
            }));
        }

        private IEnumerable<RenderTreeFrame> Frames(int component)
        {
            var frames = GetCurrentRenderTreeFrames(component);
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                yield return frame;
                if (frame.FrameType == RenderTreeFrameType.Component)
                    foreach (var child in Frames(frame.ComponentId)) yield return child;
            }
        }

        public string Markup()
        {
            var text = new StringBuilder();
            foreach (var frame in Frames(root))
            {
                if (frame.FrameType == RenderTreeFrameType.Text) text.Append(frame.TextContent);
                if (frame.FrameType == RenderTreeFrameType.Markup) text.Append(frame.MarkupContent);
                if (frame.FrameType == RenderTreeFrameType.Attribute) text.Append($" {frame.AttributeName}=\"{frame.AttributeValue}\"");
            }
            return text.ToString();
        }

        public Task ClickDeleteAsync() => ClickAsync("btn btn-danger btn-sm");
        public Task TogglePeopleAsync() => ClickAsync("btn btn-outline-primary");

        private Task ClickAsync(string buttonClass)
        {
            var handler = Frames(root).SkipWhile(frame => frame.FrameType != RenderTreeFrameType.Attribute ||
                frame.AttributeName != "class" || !Equals(frame.AttributeValue, buttonClass))
                .First(frame => frame.FrameType == RenderTreeFrameType.Attribute &&
                    frame.AttributeName == "onclick" && frame.AttributeEventHandlerId != 0);
            return DispatchEventAsync(handler.AttributeEventHandlerId, null, new MouseEventArgs())
                .WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

#pragma warning restore BL0006

    private sealed class DeletionAuthenticatedHost : ComponentBase
    {
        [Parameter] public Type ComponentType { get; set; } = null!;
        [Parameter] public Dictionary<string, object?> Parameters { get; set; } = [];
        [Parameter] public string Role { get; set; } = "Admin";

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CascadingValue<Task<AuthenticationState>>>(0);
            builder.AddAttribute(1, "Value", Task.FromResult(new AuthenticationState(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.Name, "actor@example.test"), new Claim(ClaimTypes.Role, Role)], "test")))));
            builder.AddAttribute(2, "ChildContent", (RenderFragment)(child =>
            {
                child.OpenComponent<DynamicComponent>(0);
                child.AddAttribute(1, "Type", ComponentType);
                child.AddAttribute(2, "Parameters", Parameters);
                child.CloseComponent();
            }));
            builder.CloseComponent();
        }
    }

    internal sealed class ObservedAlert
    {
        public string? Title { get; set; }
        public string? Text { get; set; }
        public string? Html { get; set; }
        public string? Icon { get; set; }
        public bool? Toast { get; set; }
        public bool? ShowCancelButton { get; set; }
        public string? CancelButtonText { get; set; }
    }

    internal sealed class DeletionJavaScript(bool confirm) : IJSRuntime
    {
        public List<ObservedAlert> Alerts { get; } = [];
        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier.EndsWith(".FireSettings", StringComparison.Ordinal))
                Alerts.Add(JsonSerializer.Deserialize<ObservedAlert>(JsonSerializer.Serialize(args![1]),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!);
            else if (identifier.EndsWith(".Fire", StringComparison.Ordinal))
                Alerts.Add(new ObservedAlert { Title = (string?)args![1], Text = (string?)args[2], Icon = args[3]?.ToString() });
            else if (identifier.EndsWith(".SendThemesToJS", StringComparison.Ordinal))
                return default!;
            else throw new NotSupportedException(identifier);

            // Deliver the same public JS-invokable completion callback used by the packaged JS.
            var confirmed = confirm && Alerts.Count == 1;
            await SweetAlertService.ReceiveFireResult(args![0]!.ToString()!, new SweetAlertResult
            {
                Value = confirmed ? "true" : null,
                IsConfirmed = confirmed,
                IsDismissed = !confirmed
            });
            return default!;
        }
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken token, object?[]? args)
            => InvokeAsync<TValue>(identifier, args);
    }

    internal sealed class DeletionNavigation : NavigationManager
    {
        public List<string> Destinations { get; } = [];
        public DeletionNavigation() => Initialize("http://localhost/", "http://localhost/events/workgroups/3");
        protected override void NavigateToCore(string uri, bool forceLoad) => Destinations.Add(uri);
    }

    internal sealed class DeletionRepository(HttpStatusCode status, bool lastGroup) : IRepository
    {
        public List<string> Reads { get; } = [];
        public List<string> Deletes { get; } = [];
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Reads.Add(url);
            if (url == "api/events/3/workgroups/unassigned")
                return Task.FromResult(new HttpResponseWrapper<T>(JsonSerializer.Deserialize<T>(
                    "{\"TotalAccepted\":5,\"Assigned\":3,\"Unassigned\":2,\"People\":[{\"FullName\":\"Ana Persona\",\"UserType\":2},{\"FullName\":\"Luis Persona\",\"UserType\":3}]}")!,
                    false, new HttpResponseMessage(HttpStatusCode.OK)));
            object response = url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "admin", UserType = "Admin" },
                ListUrl => Deletes.Count > 0 && status == HttpStatusCode.NoContent
                    ? lastGroup ? new List<WorkGroup>() : [new WorkGroup { Id = 8, Name = "Equipo restante" }]
                    : new List<WorkGroup> { new() { Id = 7, Name = "Equipo eliminado" } },
                PagesUrl => Deletes.Count > 0 && lastGroup ? 0 : 2,
                "/api/events/3" => new Event { Id = 3, Name = "Evento de prueba" },
                _ => throw new NotSupportedException(url)
            };
            return Task.FromResult(new HttpResponseWrapper<T>((T)response, false, new HttpResponseMessage(HttpStatusCode.OK)));
        }
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url)
        {
            Deletes.Add(url);
            return Task.FromResult(new HttpResponseWrapper<object>(null, status != HttpStatusCode.NoContent,
                new HttpResponseMessage(status) { Content = new StringContent("No se pudo eliminar.") }));
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
    }
}
