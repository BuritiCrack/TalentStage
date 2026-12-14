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

    [DataTestMethod]
    [DataRow("Coordinator", "/workgroups/mine", false)]
    [DataRow("Admin", "/events/workgroups/3", true)]
    [DataRow("SuperAdmin", "/events/workgroups/3", true)]
    public async Task ManageBackLinkRespectsRole(string role, string destination, bool eventLink)
    {
        var repository = new AdministrationUiRepository
        {
            Read = _ => new WorkGroupMembersDTO { Id = 7, EventId = 3, Name = "Equipo" }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupManage>(repository, new() { ["GroupId"] = 7 }, (html, _) =>
        {
            StringAssert.Contains(html(), $"href=\"{destination}\"");
            Assert.AreEqual(eventLink, html().Contains("/events/workgroups/"));
            return Task.CompletedTask;
        }, role);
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
    [DataRow("Coordinator", "owner", false, false)]
    [DataRow("Coordinator", "other", false, false)]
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
    public async Task FailedCurrentUserLookupHidesAdministrativeListing(bool networkFailure)
    {
        var repository = new IndexRepository(null, networkFailure);
        var html = await RenderIndexAsync(repository);
        Assert.IsFalse(html.Contains("/workgroups/manage/"));
        Assert.IsFalse(html.Contains("Equipo propio"));
        Assert.IsFalse(html.Contains("Equipo ajeno"));
        Assert.IsFalse(html.Contains("Eliminar"));
        Assert.IsFalse(html.Contains("/workgroups/create/"));
    }

    [TestMethod]
    public async Task IndexPreservesFilteredListingAndExistingNavigationAndActions()
    {
        var repository = new IndexRepository(new CurrentUserDTO { UserId = "admin", UserType = "Admin" });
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
            else if (url == "api/events/3/workgroups/unassigned") response = new WorkGroupAssignmentsDTO();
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
            await components.Latest<InputSelect<string[]>>().ValueChanged.InvokeAsync(["accepted"]);
            var form = components.All<EditForm>().Last(f => f.Model is AddWorkGroupMembersDTO);
            var saving = form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            StringAssert.Contains(html(), "Agregando...");
            StringAssert.Contains(html(), "disabled");
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Posts);
            repository.Added = true;
            pending.SetResult(new(null, false, new HttpResponseMessage(HttpStatusCode.OK)));
            await saving;
            Assert.AreEqual(2, repository.Gets);
            Assert.AreEqual("api/workgroups/7/members/batch", repository.PostUrl);
            CollectionAssert.AreEqual(new[] { "accepted" }, repository.PostedUserIds!);
            StringAssert.Contains(html(), "Integrante agregado al grupo.");
            StringAssert.Contains(html(), "Miembro agregado");
            Assert.IsFalse(html().Contains("value=\"accepted\""));
            Assert.AreEqual(0, ((AddWorkGroupMembersDTO)components.All<EditForm>()
                .Last(f => f.Model is AddWorkGroupMembersDTO).Model!).UserIds.Length);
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

    [TestMethod]
    public async Task MultiSelectionSubmitsOneBatchAndRefreshesAfterConfirmation()
    {
        var pending = new TaskCompletionSource<HttpResponseWrapper<object>>();
        var repository = new MemberRepository { Post = () => pending.Task };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            StringAssert.Contains(html(), "multiple");
            await components.Latest<InputSelect<string[]>>().ValueChanged.InvokeAsync(["accepted", "second"]);
            var form = components.All<EditForm>().Single(f => f.Model is AddWorkGroupMembersDTO);
            var saving = form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Posts);
            Assert.AreEqual("api/workgroups/7/members/batch", repository.PostUrl);
            CollectionAssert.AreEqual(new[] { "accepted", "second" }, repository.PostedUserIds!);
            StringAssert.Contains(html(), "disabled");
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Posts);
            repository.Added = true;
            pending.SetResult(new(null, false, new HttpResponseMessage(HttpStatusCode.OK)));
            await saving;
            Assert.AreEqual(2, repository.Gets);
            StringAssert.Contains(html(), "Miembro agregado");
            StringAssert.Contains(html(), "Segunda persona agregada");
            Assert.AreEqual(0, ((AddWorkGroupMembersDTO)components.All<EditForm>()
                .Last(f => f.Model is AddWorkGroupMembersDTO).Model!).UserIds.Length);
        });
    }

    [TestMethod]
    public async Task RejectedBatchRetainsSelectionAndShowsConflictWithoutRefreshing()
    {
        var repository = new MemberRepository
        {
            Post = () => Task.FromResult(new HttpResponseWrapper<object>(null, true,
                new HttpResponseMessage(HttpStatusCode.Conflict)
                { Content = new StringContent("Una o más personas ya no son elegibles para este grupo.") }))
        };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            StringAssert.Contains(html(), "multiple");
            await components.Latest<InputSelect<string[]>>().ValueChanged.InvokeAsync(["accepted", "second"]);
            var form = components.All<EditForm>().Single(f => f.Model is AddWorkGroupMembersDTO);
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Posts);
            Assert.AreEqual(1, repository.Gets);
            CollectionAssert.AreEqual(new[] { "accepted", "second" }, ((AddWorkGroupMembersDTO)form.Model!).UserIds);
            StringAssert.Contains(html(), "Una o más personas ya no son elegibles para este grupo.");
            Assert.IsFalse(repository.Added);
            Assert.IsFalse(html().Contains("role=\"status\""));
            Assert.IsFalse(html().Contains("disabled"));
        });
    }

    [DataTestMethod]
    [DataRow(204)]
    [DataRow(403)]
    [DataRow(409)]
    public async Task RemovalFormUsesMembershipRouteAndRefreshesOnlyOnSuccess(int status)
    {
        var repository = new MemberRepository { Added = true, DeleteStatus = (HttpStatusCode)status };
        await WithManageAsync(repository, async (renderer, html, components) =>
        {
            StringAssert.Contains(html(), "Eliminar integrante");
            var form = components.All<EditForm>().SingleOrDefault(f => f.Model is WorkGroupPersonDTO p && p.UserId == "accepted");
            Assert.IsNotNull(form, "Each member must expose its actual removal form callback.");
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual("api/workgroups/7/members/accepted", repository.DeleteUrl);
            Assert.AreEqual(1, repository.Deletes);
            Assert.AreEqual(status == 204 ? 2 : 1, repository.Gets);
            Assert.AreEqual(status != 204, repository.Added);
            if (status == 204)
            {
                Assert.IsFalse(html().Contains("Miembro agregado"));
                StringAssert.Contains(html(), "Segunda persona agregada");
                StringAssert.Contains(html(), "value=\"accepted\"");
            }
            else
            {
                StringAssert.Contains(html(), status == 403 ? "Acceso prohibido" : "No se pudo eliminar.");
                Assert.IsFalse(html().Contains("role=\"status\""));
                if (status == 403) Assert.IsFalse(html().Contains("<select"));
                else StringAssert.Contains(html(), "Miembro agregado");
            }
        });
    }

    [DataTestMethod]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    [DataRow("Coordinator")]
    public async Task EndedGroupRetainsHistoryAndBackLinkWithoutMutationForms(string role)
    {
        var group = System.Text.Json.JsonSerializer.Deserialize<WorkGroupMembersDTO>("""
            {"Id":7,"EventId":3,"Name":"Equipo","IsReadOnly":true,
             "Members":[{"UserId":"member","FullName":"Miembro histórico"}],
             "EligibleMembers":[{"UserId":"next","FullName":"Candidato"}]}
            """);
        var repository = new AdministrationUiRepository { Read = _ => group };
        await AdministrationUiHarness.WithAsync<WorkGroupManage>(repository, new() { ["GroupId"] = 7 }, (html, _) =>
        {
            StringAssert.Contains(html(), "Miembro histórico");
            StringAssert.Contains(html(), "El evento ya terminó. No se pueden modificar los integrantes del grupo.");
            StringAssert.Contains(html(), role == "Coordinator" ? "/workgroups/mine" : "/events/workgroups/3");
            Assert.IsFalse(html().Contains("<form"));
            Assert.IsFalse(html().Contains("<select"));
            Assert.IsFalse(html().Contains("Eliminar integrante"));
            return Task.CompletedTask;
        }, role);
    }

    [TestMethod]
    public async Task StaleRenderedCallbacksDoNotWriteAfterLocalEnd()
    {
        var repository = new MemberRepository { Added = true,
            Post = () => Task.FromResult(new HttpResponseWrapper<object>(null, false, new HttpResponseMessage(HttpStatusCode.OK))) };
        await WithManageAsync(repository, async (_, html, components) =>
        {
            var add = components.All<EditForm>().Single(f => f.Model is AddWorkGroupMembersDTO);
            var remove = components.All<EditForm>().Single(f => f.Model is WorkGroupPersonDTO p && p.UserId == "accepted");
            // Advance the DTO's cutoff after rendering, without sleeps or invoking private methods.
            repository.LastGroup!.EventEndDate = new DateTime(2000, 1, 1);
            await add.OnValidSubmit.InvokeAsync(new EditContext(add.Model!));
            await remove.OnValidSubmit.InvokeAsync(new EditContext(remove.Model!));
            Assert.AreEqual(0, repository.Posts);
            Assert.AreEqual(0, repository.Deletes);
            StringAssert.Contains(html(), "El evento ya terminó.");
            StringAssert.Contains(html(), "Miembro agregado");
            Assert.IsFalse(html().Contains("<form"));
        });
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ServerEndRejectionRefreshesReadOnlyHistoryWithoutSuccess(bool remove)
    {
        var repository = new MemberRepository { Added = true, DeleteStatus = HttpStatusCode.Conflict,
            DeleteMessage = "El evento ya terminó. No se pueden modificar los integrantes del grupo." };
        repository.Post = () =>
        {
            repository.Ended = true;
            return Task.FromResult(new HttpResponseWrapper<object>(null, true,
                new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(
                    "El evento ya terminó. No se pueden modificar los integrantes del grupo.") }));
        };
        await WithManageAsync(repository, async (_, html, components) =>
        {
            if (remove)
            {
                repository.Ended = true;
                var form = components.All<EditForm>().Single(f => f.Model is WorkGroupPersonDTO p && p.UserId == "accepted");
                await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            }
            else await SubmitAsync(components);
            Assert.AreEqual(remove ? 0 : 1, repository.Posts);
            Assert.AreEqual(remove ? 1 : 0, repository.Deletes);
            Assert.AreEqual(2, repository.Gets);
            StringAssert.Contains(html(), "El evento ya terminó.");
            StringAssert.Contains(html(), "Miembro agregado");
            Assert.IsFalse(html().Contains("<form"));
            Assert.IsFalse(html().Contains("role=\"status\""));
        });
    }

    private static async Task SubmitAsync(CapturingActivator components)
    {
        await components.Latest<InputSelect<string[]>>().ValueChanged.InvokeAsync(["accepted"]);
        var form = components.All<EditForm>().Last(f => f.Model is AddWorkGroupMembersDTO);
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
            await assert(renderer, () => WebUtility.HtmlDecode(root.ToHtmlString()), components);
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
        public IEnumerable<T> All<T>() where T : IComponent => instances.OfType<T>();
    }

    private sealed class MemberRepository : IRepository
    {
        public int Gets { get; private set; }
        public int Posts { get; private set; }
        public bool Added { get; set; }
        public string? PostUrl { get; private set; }
        public string? PostedUserId { get; private set; }
        public string[]? PostedUserIds { get; private set; }
        public int Deletes { get; private set; }
        public string? DeleteUrl { get; private set; }
        public HttpStatusCode DeleteStatus { get; init; } = HttpStatusCode.NoContent;
        public string DeleteMessage { get; init; } = "No se pudo eliminar.";
        public Func<Task<HttpResponseWrapper<object>>> Post { get; set; } = null!;
        public WorkGroupMembersDTO? LastGroup { get; private set; }
        public bool Ended { get; set; }
        public Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Gets++;
            var group = new WorkGroupMembersDTO
            {
                Id = 7, EventId = 3, Name = "Equipo",
                Members = Added ? [new() { UserId = "accepted", FullName = "Miembro agregado" },
                    new() { UserId = "second", FullName = "Segunda persona agregada" }]
                    : Deletes > 0 ? [new() { UserId = "second", FullName = "Segunda persona agregada" }] : [],
                EligibleMembers = Added ? [new() { UserId = "next", FullName = "Siguiente persona" }]
                    : [new() { UserId = "accepted", FullName = "Persona aceptada" },
                        new() { UserId = "second", FullName = "Segunda persona" }]
            };
            LastGroup = group;
            group.IsReadOnly = Ended;
            return Task.FromResult(new HttpResponseWrapper<T>((T)(object)group, false, new HttpResponseMessage(HttpStatusCode.OK)));
        }
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model)
        {
            Posts++;
            PostUrl = url;
            if (model is AddWorkGroupMemberDTO single) PostedUserId = single.UserId;
            if (model is AddWorkGroupMembersDTO batch) PostedUserIds = batch.UserIds.ToArray();
            return Post();
        }
        public Task<HttpResponseWrapper<object>> GetAsync(string url) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => throw new NotSupportedException();
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url)
        {
            Deletes++;
            DeleteUrl = url;
            if (DeleteStatus == HttpStatusCode.NoContent) Added = false;
            return Task.FromResult(new HttpResponseWrapper<object>(null, DeleteStatus != HttpStatusCode.NoContent,
                new HttpResponseMessage(DeleteStatus) { Content = new StringContent(DeleteMessage) }));
        }
    }

    private static async Task<string> RenderAsync(IRepository repository)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(repository).BuildServiceProvider();
        await using var provider = services;
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<AdministrationAuthenticatedHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["ComponentType"] = typeof(WorkGroupManage), ["Role"] = "Admin",
                    ["Parameters"] = new Dictionary<string, object?> { ["GroupId"] = 7 }
                }));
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
