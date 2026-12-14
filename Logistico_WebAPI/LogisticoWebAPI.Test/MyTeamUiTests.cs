using System.Net;
using System.Text;
using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
public class MyTeamUiTests
{
    [DataTestMethod]
    [DataRow("User")]
    [DataRow("Coordinator")]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    public async Task EveryHistoricalAssignmentShowsOnlyNamesEvenWhenManagementIsAllowed(string role)
    {
        var repository = new PersonalTeamRepository
        {
            Read = url => Task.FromResult<object?>(new List<MyWorkGroupDTO>
            {
                new() { Id = 7, EventId = 3, Name = "Equipo uno", EventName = "Evento terminado", CoordinatorName = "Ana Coordinadora", CanManageMembers = true },
                new() { Id = 8, EventId = 3, Name = "Equipo dos", EventName = "Evento terminado", CoordinatorName = "Luis Coordinador", CanManageMembers = true },
                new() { Id = 9, EventId = 4, Name = "Equipo ajeno", EventName = "Evento ajeno", CoordinatorName = "Persona ajena" }
            })
        };
        await PersonalTeamHarness.WithAsync<MyTeam>(repository, new() { ["EventId"] = 3 }, async renderer =>
        {
            await renderer.Load;
            var html = renderer.Markup();
            foreach (var name in new[] { "Equipo uno", "Equipo dos", "Evento terminado", "Ana Coordinadora", "Luis Coordinador", "href=\"/myapplications\"" })
                StringAssert.Contains(html, name);
            foreach (var forbidden in new[] { "ajeno", "Persona ajena", "/workgroups/", "Gestionar", "integrantes", "<form", "Eliminar", "Editar", "Sos coordinador" })
                Assert.IsFalse(html.Contains(forbidden), forbidden);
            CollectionAssert.AreEqual(new[] { "api/myworkgroups?eventId=3" }, repository.Requests.ToArray());
            Assert.AreEqual(0, repository.Deletes.Count);
        }, role);
    }

    [DataTestMethod]
    [DataRow("empty")]
    [DataRow("403")]
    [DataRow("404")]
    [DataRow("network")]
    [DataRow("cancel")]
    public async Task EmptyAndFailedReadsGiveFeedbackWithoutTeamData(string failure)
    {
        var repository = new PersonalTeamRepository
        {
            Status = failure == "403" ? HttpStatusCode.Forbidden : failure == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK,
            Read = _ => failure switch
            {
                "network" => Task.FromException<object?>(new HttpRequestException()),
                "cancel" => Task.FromException<object?>(new OperationCanceledException()),
                _ => Task.FromResult<object?>(new List<MyWorkGroupDTO>())
            }
        };
        await PersonalTeamHarness.WithAsync<MyTeam>(repository, new() { ["EventId"] = 3 }, async renderer =>
        {
            await renderer.Load;
            StringAssert.Contains(renderer.Markup(), failure == "empty" ? "No tienes un equipo asignado para este evento." : "No se pudo cargar tu equipo. Intenta recargar la página.");
            StringAssert.Contains(renderer.Markup(), "href=\"/myapplications\"");
            Assert.IsFalse(renderer.Markup().Contains("card-title"));
            CollectionAssert.AreEqual(new[] { "api/myworkgroups?eventId=3" }, repository.Requests.ToArray());
        });
    }

    [TestMethod]
    public async Task PendingReadShowsLoadingAndRouteChangeClearsPreviousTeam()
    {
        var pending = new TaskCompletionSource<object?>();
        var repository = new PersonalTeamRepository { Read = url => url.EndsWith("=3")
            ? Task.FromResult<object?>(new List<MyWorkGroupDTO> { new() { Id = 7, EventId = 3, Name = "Equipo anterior" } })
            : pending.Task };
        await PersonalTeamHarness.WithAsync<MyTeam>(repository, new() { ["EventId"] = 3 }, async renderer =>
        {
            await renderer.Load;
            StringAssert.Contains(renderer.Markup(), "Equipo anterior");
            var load = renderer.SetParametersAsync(new() { ["EventId"] = 4 });
            StringAssert.Contains(renderer.Markup(), "Cargando equipo...");
            Assert.IsFalse(renderer.Markup().Contains("Equipo anterior"));
            pending.SetResult(new List<MyWorkGroupDTO>());
            await load;
            StringAssert.Contains(renderer.Markup(), "No tienes un equipo asignado para este evento.");
            CollectionAssert.AreEqual(new[] { "api/myworkgroups?eventId=3", "api/myworkgroups?eventId=4" }, repository.Requests.ToArray());
        });
    }

    [TestMethod]
    public void RouteIsEventScopedAndRequiresAuthenticationNotManagementRole()
    {
        Assert.AreEqual("/myteam/{EventId:int}", typeof(MyTeam).GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>().Single().Template);
        var auth = typeof(MyTeam).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single();
        Assert.IsTrue(string.IsNullOrEmpty(auth.Roles));
    }
}

internal sealed class PersonalTeamRepository : IRepository
{
    public Func<string, Task<object?>> Read { get; init; } = _ => throw new NotSupportedException();
    public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
    public bool DenyTeamRead { get; init; }
    public List<string> Requests { get; } = [];
    public List<string> Deletes { get; } = [];
    public async Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
    {
        Requests.Add(url);
        var value = await Read(url);
        var status = DenyTeamRead && url == "api/myworkgroups" ? HttpStatusCode.Forbidden : Status;
        return new((T?)value, status != HttpStatusCode.OK, new HttpResponseMessage(status));
    }
    public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url)
    {
        Deletes.Add(url);
        return Task.FromResult(new HttpResponseWrapper<object>(null, false, new HttpResponseMessage(HttpStatusCode.NoContent)));
    }
    public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
}

internal static class PersonalTeamHarness
{
    public static async Task WithAsync<T>(PersonalTeamRepository repository, Dictionary<string, object?> parameters,
        Func<PersonalTeamRenderer, Task> assert, string role = "User", bool confirm = true) where T : IComponent
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<IRepository>(repository)
            .AddSingleton<NavigationManager, AdministrationNavigation>().AddSingleton<IJSRuntime>(new PersonalTeamJavaScript(confirm));
        services.AddAuthorizationCore();
        services.AddSweetAlert2();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new PersonalTeamRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            renderer.Start<T>(parameters, role);
            await assert(renderer);
        });
    }
}

// Dispatch the actual rendered button callback, not private component methods.
#pragma warning disable BL0006
internal sealed class PersonalTeamRenderer(IServiceProvider services, ILoggerFactory logger) : Renderer(services, logger)
{
    private int root;
    private Type componentType = null!;
    private string role = "User";
    public Task Load { get; private set; } = Task.CompletedTask;
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
    protected override void HandleException(Exception exception) => throw new InvalidOperationException("Component render failed", exception);
    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
    public void Start<T>(Dictionary<string, object?> parameters, string actorRole) where T : IComponent
    {
        componentType = typeof(T);
        role = actorRole;
        root = AssignRootComponentId(new AdministrationAuthenticatedHost());
        Load = SetParametersAsync(parameters);
    }
    public Task SetParametersAsync(Dictionary<string, object?> parameters) => RenderRootComponentAsync(root,
        ParameterView.FromDictionary(new Dictionary<string, object?> { ["ComponentType"] = componentType, ["Parameters"] = parameters, ["Role"] = role }));
    private IEnumerable<RenderTreeFrame> Frames(int id)
    {
        var frames = GetCurrentRenderTreeFrames(id);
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
            if (frame.FrameType == RenderTreeFrameType.Element) text.Append($"<{frame.ElementName}>");
            if (frame.FrameType == RenderTreeFrameType.Attribute) text.Append($" {frame.AttributeName}=\"{frame.AttributeValue}\"");
        }
        return text.ToString();
    }
    public Task ClickCancelAsync() => DispatchEventAsync(Frames(root).First(frame => frame.FrameType == RenderTreeFrameType.Attribute &&
        frame.AttributeName == "onclick" && frame.AttributeEventHandlerId != 0).AttributeEventHandlerId, null, new MouseEventArgs());
}
#pragma warning restore BL0006

internal sealed class PersonalTeamJavaScript(bool confirm) : IJSRuntime
{
    public async ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
    {
        if (identifier.EndsWith(".SendThemesToJS", StringComparison.Ordinal)) return default!;
        await SweetAlertService.ReceiveFireResult(args![0]!.ToString()!, new SweetAlertResult
        { IsConfirmed = confirm, IsDismissed = !confirm, Value = confirm ? "true" : null });
        return default!;
    }
    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args) => InvokeAsync<T>(identifier, args);
}
