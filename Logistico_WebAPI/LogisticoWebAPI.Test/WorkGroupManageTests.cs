using System.Net;
using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Shared.Entities;
using Microsoft.JSInterop;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupManageTests
{
    [TestMethod]
    public async Task RendersGroupMembersAndOnlyServerEligibleCandidates()
    {
        var repository = new ReadRepository(new WorkGroupMembersDTO
        {
            Id = 7, EventId = 3, Name = "Logística", CoordinatorName = "Ana Coordinadora",
            Members = [new() { UserId = "member", FullName = "Miembro actual" }],
            EligibleMembers = [new() { UserId = "accepted", FullName = "Persona aceptada" }]
        });
        var html = await RenderAsync(repository);
        StringAssert.Contains(html, "Miembro actual");
        StringAssert.Contains(html, "Persona aceptada");
        StringAssert.Contains(html, "value=\"accepted\"");
        StringAssert.Contains(html, "Agregar integrante");
        StringAssert.Contains(html, "/events/workgroups/3");
        Assert.AreEqual("api/workgroups/7/members", repository.RequestedUrl);
    }

    [TestMethod]
    public async Task EmptyEligibleListDoesNotOfferAnAddForm()
    {
        var html = await RenderAsync(new ReadRepository(new WorkGroupMembersDTO { Id = 7, EventId = 3, Name = "Logística" }));
        StringAssert.Contains(html, "No hay integrantes");
        StringAssert.Contains(html, "No hay personas aceptadas disponibles");
        Assert.IsFalse(html.Contains("<select"));
    }

    [TestMethod]
    public async Task ForbiddenResponseHidesSelectionAndDisplaysError()
    {
        var html = await RenderAsync(new ReadRepository(null, HttpStatusCode.Forbidden));
        StringAssert.Contains(html, "Acceso prohibido");
        Assert.IsFalse(html.Contains("<select"));
        Assert.IsFalse(html.Contains("Agregar integrante"));
    }

    [DataTestMethod]
    [DataRow("Coordinator", "owner", true, false)]
    [DataRow("Coordinator", "other", false, true)]
    [DataRow("Admin", "admin", true, true)]
    [DataRow("SuperAdmin", "admin", true, true)]
    [DataRow("User", "owner", false, false)]
    public async Task ManagementLinksRespectCurrentUserRoleAndAssignedCoordinator(
        string role, string userId, bool ownLink, bool otherLink)
    {
        var repository = new IndexRepository(new CurrentUserDTO { UserId = userId, UserType = role });
        var html = await RenderIndexAsync(repository);
        Assert.AreEqual(ownLink, html.Contains("href=\"/workgroups/manage/7\""));
        Assert.AreEqual(otherLink, html.Contains("href=\"/workgroups/manage/8\""));
        Assert.AreEqual(1, repository.Requests.Count(url => url == "api/accounts/currentuser"));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FailedCurrentUserLookupHidesManagementWithoutHidingListing(bool networkFailure)
    {
        var repository = new IndexRepository(null, networkFailure);
        var html = await RenderIndexAsync(repository);
        Assert.IsFalse(html.Contains("/workgroups/manage/"));
        StringAssert.Contains(html, "Equipo propio");
        StringAssert.Contains(html, "Equipo ajeno");
    }

    [TestMethod]
    public async Task IndexPreservesFilteredListingAndExistingNavigationAndActions()
    {
        var repository = new IndexRepository(new CurrentUserDTO { UserId = "owner", UserType = "Coordinator" });
        var html = await RenderIndexAsync(repository, "Equipo");
        CollectionAssert.Contains(repository.Requests, "api/workgroups?page=1&Id=3&filter=Equipo");
        CollectionAssert.Contains(repository.Requests, "api/workgroups/totalPages?eventId=3&filter=Equipo");
        CollectionAssert.Contains(repository.Requests, "/api/events/3");
        StringAssert.Contains(html, "Evento de prueba");
        StringAssert.Contains(html, "value=\"Equipo\"");
        StringAssert.Contains(html, "href=\"/workgroups/create/3\"");
        StringAssert.Contains(html, "href=\"/workgroups/edit/7\"");
        StringAssert.Contains(html, "href=\"/workgroups/edit/8\"");
        StringAssert.Contains(html, "href=\"/events\"");
        Assert.AreEqual(2, html.Split("Eliminar").Length - 1);
    }

    private static async Task<string> RenderIndexAsync(IndexRepository repository, string filter = "")
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<IRepository>(repository)
            .AddSingleton<NavigationManager, TestNavigationManager>().AddSingleton<IJSRuntime, NoJavaScript>();
        services.AddSweetAlert2();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<WorkGroupsIndex>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["EventId"] = 3, ["Filter"] = filter }));
            return result.ToHtmlString();
        });
    }

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/events/workgroups/3");
        protected override void NavigateToCore(string uri, bool forceLoad) => throw new NotSupportedException();
    }

    private sealed class NoJavaScript : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException();
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken token, object?[]? args) => throw new NotSupportedException();
    }

    private sealed class IndexRepository(CurrentUserDTO? user, bool networkFailure = false) : IRepository
    {
        public List<string> Requests { get; } = [];
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Requests.Add(url);
            object? response;
            var status = HttpStatusCode.OK;
            if (url == "api/accounts/currentuser")
            {
                if (networkFailure) throw new HttpRequestException("Test connection loss");
                response = user;
                if (user is null) status = HttpStatusCode.Unauthorized;
            }
            else if (url.StartsWith("api/workgroups/totalPages")) response = 1;
            else if (url.StartsWith("api/workgroups?")) response = new List<WorkGroup>
            {
                new() { Id = 7, EventId = 3, Name = "Equipo propio", CoordinatorId = "owner" },
                new() { Id = 8, EventId = 3, Name = "Equipo ajeno", CoordinatorId = "other" }
            };
            else if (url == "/api/events/3") response = new Event { Name = "Evento de prueba" };
            else throw new NotSupportedException(url);
            return Task.FromResult(new HttpResponseWrapper<T>((T?)response, status != HttpStatusCode.OK, new HttpResponseMessage(status)));
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => throw new NotSupportedException();
    }

    [TestMethod]
    public async Task AddRefreshesMembersResetsSelectionAndIgnoresConcurrentSubmit()
    {
        var pending = new TaskCompletionSource<HttpResponseWrapper<object>>();
        var repository = new MemberRepository { Post = () => pending.Task };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            await components.Latest<InputSelect<string>>().ValueChanged.InvokeAsync("accepted");
            var form = components.Latest<EditForm>();
            var saving = form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            StringAssert.Contains(html(), "Agregando...");
            StringAssert.Contains(html(), "disabled");
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Posts);
            repository.Added = true;
            pending.SetResult(new(null, false, new HttpResponseMessage(HttpStatusCode.OK)));
            await saving;
            Assert.AreEqual(2, repository.Gets);
            Assert.AreEqual("api/workgroups/7/members", repository.PostUrl);
            Assert.AreEqual("accepted", repository.PostedUserId);
            StringAssert.Contains(html(), "Integrante agregado al grupo.");
            StringAssert.Contains(html(), "Miembro agregado");
            Assert.IsFalse(html().Contains("value=\"accepted\""));
            Assert.AreEqual(string.Empty, ((AddWorkGroupMemberDTO)components.Latest<EditForm>().Model!).UserId);
        });
    }

    [DataTestMethod]
    [DataRow(400, true, "Persona no elegible.")]
    [DataRow(403, false, "Acceso prohibido")]
    [DataRow(409, true, "La persona ya pertenece al grupo.")]
    public async Task RejectedAddDisplaysFeedbackWithoutRefreshOrSuccess(int status, bool retainsForm, string message)
    {
        var repository = new MemberRepository
        {
            Post = () => Task.FromResult(new HttpResponseWrapper<object>(null, true,
                new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(message) }))
        };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            await SubmitAsync(components);
            Assert.AreEqual(1, repository.Posts);
            Assert.AreEqual(1, repository.Gets);
            Assert.IsFalse(repository.Added);
            StringAssert.Contains(html(), message);
            Assert.AreEqual(retainsForm, html().Contains("<select"));
            Assert.IsFalse(html().Contains("Integrante agregado al grupo."));
            Assert.IsFalse(html().Contains("disabled"));
        });
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UncertainAddNeverRetriesAndRequiresReload(bool timeout)
    {
        var repository = new MemberRepository
        {
            Post = () => throw (timeout ? new TaskCanceledException("Test timeout") : new HttpRequestException("Test lost response"))
        };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            await SubmitAsync(components);
            Assert.AreEqual(1, repository.Posts);
            Assert.AreEqual(1, repository.Gets);
            StringAssert.Contains(html(), "No se pudo confirmar el alta.");
            Assert.IsFalse(html().Contains("<select"));
            Assert.IsFalse(html().Contains("Integrante agregado al grupo."));
        });
    }

    private static async Task SubmitAsync(CapturingActivator components)
    {
        await components.Latest<InputSelect<string>>().ValueChanged.InvokeAsync("accepted");
        var form = components.Latest<EditForm>();
        await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
    }

    // Invoke the real form's public callbacks on the renderer dispatcher, not a browser/click simulation.
    private static async Task WithManageAsync(IRepository repository,
        Func<HtmlRenderer, Func<string>, CapturingActivator, Task> assert)
    {
        var components = new CapturingActivator();
        await using var provider = new ServiceCollection().AddLogging().AddSingleton(repository)
            .AddSingleton<IComponentActivator>(components).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<WorkGroupManage>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["GroupId"] = 7 }));
            await assert(renderer, root.ToHtmlString, components);
        });
    }

    private sealed class CapturingActivator : IComponentActivator
    {
        private readonly List<IComponent> instances = [];
        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)Activator.CreateInstance(componentType)!;
            instances.Add(component);
            return component;
        }
        public T Latest<T>() where T : IComponent => instances.OfType<T>().Last();
    }

    private sealed class MemberRepository : IRepository
    {
        public int Gets { get; private set; }
        public int Posts { get; private set; }
        public bool Added { get; set; }
        public string? PostUrl { get; private set; }
        public string? PostedUserId { get; private set; }
        public Func<Task<HttpResponseWrapper<object>>> Post { get; init; } = null!;
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Gets++;
            var group = new WorkGroupMembersDTO
            {
                Id = 7, EventId = 3, Name = "Equipo",
                Members = Added ? [new() { UserId = "accepted", FullName = "Miembro agregado" }] : [],
                EligibleMembers = Added ? [new() { UserId = "next", FullName = "Siguiente persona" }]
                    : [new() { UserId = "accepted", FullName = "Persona aceptada" }]
            };
            return Task.FromResult(new HttpResponseWrapper<T>((T)(object)group, false, new HttpResponseMessage(HttpStatusCode.OK)));
        }
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model)
        {
            Posts++;
            PostUrl = url;
            PostedUserId = ((AddWorkGroupMemberDTO)(object)model!).UserId;
            return Post();
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => throw new NotSupportedException();
    }

    private static async Task<string> RenderAsync(IRepository repository)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(repository).BuildServiceProvider();
        await using var provider = services;
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<WorkGroupManage>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["GroupId"] = 7 }));
            return result.ToHtmlString();
        });
    }

    private sealed class ReadRepository(WorkGroupMembersDTO? group, HttpStatusCode status = HttpStatusCode.OK) : IRepository
    {
        public string? RequestedUrl { get; private set; }
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            RequestedUrl = url;
            return Task.FromResult(new HttpResponseWrapper<T>((T?)(object?)group, status != HttpStatusCode.OK, new HttpResponseMessage(status)));
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => throw new NotSupportedException();
    }
}
