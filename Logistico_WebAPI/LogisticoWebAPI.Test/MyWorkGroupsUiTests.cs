using System.Net;
using System.Security.Claims;
using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Pages.Events;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
public class MyWorkGroupsUiTests
{
    [TestMethod]
    public async Task PersonalPageRendersEveryServerGroupWithoutManagementOrPrivateFields()
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url == "api/myworkgroups" ? new List<MyWorkGroupDTO>
            {
                new() { Id = 1, Name = "Equipo uno", EventId = 3, EventName = "Evento visible", CoordinatorName = "Ana Coordinadora" },
                new() { Id = 2, Name = "Equipo dos", EventId = 3, EventName = "Evento visible", CoordinatorName = "Luis Coordinador" }
            } : throw new NotSupportedException(url)
        };
        await AdministrationUiHarness.WithAsync<MyWorkGroups>(repository, [], (html, _) =>
        {
            StringAssert.Contains(html(), "Equipo uno");
            StringAssert.Contains(html(), "Equipo dos");
            StringAssert.Contains(html(), "Evento visible");
            StringAssert.Contains(html(), "Ana Coordinadora");
            StringAssert.Contains(html(), "Luis Coordinador");
            Assert.IsFalse(html().Contains("/workgroups/manage/"));
            Assert.IsFalse(html().Contains("/workgroups/edit/"));
            CollectionAssert.AreEqual(new[] { "api/myworkgroups" }, repository.Requests.ToArray());
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task PersonalPageLinksOnlyCoordinatedGroupsToExistingMemberManagement()
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url == "api/myworkgroups" ? new List<MyWorkGroupDTO>
            {
                new() { Id = 1, Name = "Entrada", EventName = "Evento uno", CanManageMembers = true },
                new() { Id = 2, Name = "Perímetro", EventName = "Evento dos", CanManageMembers = false }
            } : throw new NotSupportedException(url)
        };
        await AdministrationUiHarness.WithAsync<MyWorkGroups>(repository, [], (html, _) =>
        {
            StringAssert.Contains(html(), "href=\"/workgroups/manage/1\"");
            StringAssert.Contains(html(), "Gestionar integrantes");
            StringAssert.Contains(html(), "Sos coordinador");
            Assert.IsFalse(html().Contains("/workgroups/manage/2"));
            Assert.IsFalse(html().Contains("/workgroups/edit/"));
            Assert.AreEqual(1, html().Split("Gestionar integrantes").Length - 1);
            Assert.AreEqual(1, html().Split("Sos coordinador").Length - 1);
            StringAssert.Contains(html(), "Entrada");
            StringAssert.Contains(html(), "Perímetro");
            CollectionAssert.AreEqual(new[] { "api/myworkgroups" }, repository.Requests.ToArray());
            Assert.AreEqual(0, repository.Writes.Count);
            return Task.CompletedTask;
        }, role: "Coordinator");
    }

    [DataTestMethod]
    [DataRow(200, "No perteneces a ningún grupo de trabajo.")]
    [DataRow(403, "Acceso prohibido")]
    public async Task EmptyOrDeniedPersonalReadShowsFeedbackNotAnEditForm(int status, string message)
    {
        var repository = new AdministrationUiRepository { Read = _ => new List<MyWorkGroupDTO>(), ReadStatus = (HttpStatusCode)status };
        await AdministrationUiHarness.WithAsync<MyWorkGroups>(repository, [], (html, _) =>
        {
            StringAssert.Contains(html(), message);
            Assert.IsFalse(html().Contains("<form"));
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task ExistingEventPageMakesOwnGroupsDiscoverableWithoutRemovingApplicationAction()
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/events?page=1" => new List<Event> { new() { Id = 3, Name = "Evento visible" } },
                "api/events/totalpages" => 1,
                "api/eventapplications/myapplications" => new List<EventUser>(),
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<EventsIndex>(repository, [], (html, _) =>
        {
            StringAssert.Contains(html(), "href=\"/workgroups/mine\"");
            StringAssert.Contains(html(), "Mis grupos de trabajo");
            StringAssert.Contains(html(), "Postularme");
            StringAssert.Contains(html(), "Evento visible");
            return Task.CompletedTask;
        }, role: "Coordinator");
    }

    [DataTestMethod]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    [DataRow("User")]
    public async Task ExistingEventPageHidesOwnGroupsForNonCoordinatorsWithoutRemovingRoleActions(string role)
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/events?page=1" => new List<Event> { new() { Id = 3, Name = "Evento visible" } },
                "api/events/totalpages" => 1,
                "api/eventapplications/myapplications" => new List<EventUser>(),
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<EventsIndex>(repository, [], (html, _) =>
        {
            Assert.IsFalse(html().Contains("href=\"/workgroups/mine\""));
            Assert.IsFalse(html().Contains("Mis grupos de trabajo"));
            StringAssert.Contains(html(), "Evento visible");
            if (role == "User")
            {
                StringAssert.Contains(html(), "Postularme");
            }
            else
            {
                StringAssert.Contains(html(), "href=\"/events/create\"");
                StringAssert.Contains(html(), "href=\"/events/workgroups/3\"");
                StringAssert.Contains(html(), "Grupos de Trabajo");
            }
            Assert.AreEqual(0, repository.Writes.Count);
            return Task.CompletedTask;
        }, role: role);
    }
}

internal sealed class AdministrationUiRepository : IRepository
{
    public Func<string, object?> Read { get; init; } = _ => throw new NotSupportedException();
    public HttpStatusCode ReadStatus { get; init; } = HttpStatusCode.OK;
    public HttpStatusCode WriteStatus { get; init; } = HttpStatusCode.OK;
    public string WriteMessage { get; init; } = "";
    public List<string> Requests { get; } = [];
    public List<(string Url, object? Model)> Writes { get; } = [];

    public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
    {
        Requests.Add(url);
        return Task.FromResult(new HttpResponseWrapper<T>((T?)Read(url), ReadStatus != HttpStatusCode.OK,
            new HttpResponseMessage(ReadStatus)));
    }

    public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model)
    {
        Writes.Add((url, model));
        return Task.FromResult(new HttpResponseWrapper<object>(null, WriteStatus != HttpStatusCode.OK,
            new HttpResponseMessage(WriteStatus) { Content = new StringContent(WriteMessage) }));
    }

    public async Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model)
    {
        var response = await PutAsync(url, model);
        return new(default, response.Error, response.HttpResponseMessage);
    }
    public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
    public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => throw new NotSupportedException();
}

internal static class AdministrationUiHarness
{
    public static async Task WithAsync<T>(AdministrationUiRepository repository, Dictionary<string, object?> parameters,
        Func<Func<string>, AdministrationActivator, Task> assert, string role = "User") where T : IComponent
    {
        var activator = new AdministrationActivator();
        var services = new ServiceCollection().AddLogging().AddSingleton<IRepository>(repository)
            .AddSingleton<IComponentActivator>(activator).AddSingleton<NavigationManager, AdministrationNavigation>()
            .AddSingleton<IJSRuntime, AdministrationJavaScript>();
        services.AddAuthorizationCore();
        services.AddSweetAlert2();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<AdministrationAuthenticatedHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["ComponentType"] = typeof(T), ["Parameters"] = parameters, ["Role"] = role }));
            await assert(() => WebUtility.HtmlDecode(root.ToHtmlString()), activator);
        });
    }
}

internal sealed class AdministrationActivator : IComponentActivator
{
    private readonly List<IComponent> components = [];
    public IComponent CreateInstance(Type type)
    {
        var instance = (IComponent)Activator.CreateInstance(type)!;
        components.Add(instance);
        return instance;
    }
    public T Latest<T>() where T : IComponent => components.OfType<T>().Last();
    public bool Has<T>() where T : IComponent => components.OfType<T>().Any();
}

public sealed class AdministrationAuthenticatedHost : ComponentBase
{
    [Parameter] public Type ComponentType { get; set; } = null!;
    [Parameter] public Dictionary<string, object?> Parameters { get; set; } = [];
    [Parameter] public string Role { get; set; } = "User";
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

internal sealed class AdministrationNavigation : NavigationManager
{
    public AdministrationNavigation() => Initialize("http://localhost/", "http://localhost/events");
    protected override void NavigateToCore(string uri, bool forceLoad) { }
}

internal sealed class AdministrationJavaScript : IJSRuntime
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(default(TValue)!);
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken token, object?[]? args)
        => ValueTask.FromResult(default(TValue)!);
}
