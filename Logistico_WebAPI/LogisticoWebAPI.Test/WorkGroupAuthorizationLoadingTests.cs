using System.Net;
using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupAuthorizationLoadingTests
{
    [DataTestMethod]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    [DataRow("AdminSummaryPending")]
    [DataRow("Coordinator")]
    [DataRow("User")]
    [DataRow("Forbidden")]
    [DataRow("MissingUser")]
    [DataRow("NetworkError")]
    [DataRow("Canceled")]
    public async Task WorkGroupAssignmentsPendingLookupShowsLoadingBeforePersistedAuthorizationDeterminesContent(string outcome)
    {
        var repository = new DelayedCurrentUserRepository(outcome);
        var services = new ServiceCollection().AddLogging().AddSingleton<IRepository>(repository)
            .AddSingleton<NavigationManager, AdministrationNavigation>()
            .AddSingleton<IJSRuntime, AdministrationJavaScript>();
        services.AddAuthorizationCore();
        services.AddSweetAlert2();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            // BeginRenderingComponent exposes the real first render without awaiting quiescence.
            var root = renderer.BeginRenderingComponent<AdministrationAuthenticatedHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    ["ComponentType"] = typeof(WorkGroupsIndex), ["Role"] = "Admin",
                    ["Parameters"] = new Dictionary<string, object?> { ["EventId"] = 3 }
                }));
            try
            {
                Assert.IsFalse(root.QuiescenceTask.IsCompleted);
                var pendingHtml = WebUtility.HtmlDecode(root.ToHtmlString());
                Assert.IsFalse(pendingHtml.Contains("Acceso prohibido"), "An unresolved lookup must not flash a denial.");
                StringAssert.Contains(pendingHtml, "Cargando...");
                StringAssert.Contains(pendingHtml, "role=\"status\"");
                AssertNoAdministrativeContent(pendingHtml);
                CollectionAssert.AreEqual(new[] { "api/accounts/currentuser" }, repository.Requests.ToArray());

                repository.Complete();
                if (outcome == "AdminSummaryPending")
                {
                    await repository.SummaryRequested.Task;
                    StringAssert.Contains(WebUtility.HtmlDecode(root.ToHtmlString()), "Cargando resumen de personas sin grupo...");
                    StringAssert.Contains(WebUtility.HtmlDecode(root.ToHtmlString()), "Equipo visible");
                    repository.SummaryPending.SetResult(new WorkGroupAssignmentsDTO());
                }
                await root.QuiescenceTask;
                var completedHtml = WebUtility.HtmlDecode(root.ToHtmlString());
                Assert.IsFalse(completedHtml.Contains("Cargando..."));
                if (outcome is "Admin" or "SuperAdmin" or "AdminSummaryPending")
                {
                    Assert.IsFalse(completedHtml.Contains("Acceso prohibido"));
                    StringAssert.Contains(completedHtml, "Equipo visible");
                    StringAssert.Contains(completedHtml, "Evento visible");
                    StringAssert.Contains(completedHtml, "href=\"/workgroups/create/3\"");
                    StringAssert.Contains(completedHtml, "href=\"/workgroups/edit/7\"");
                    StringAssert.Contains(completedHtml, "href=\"/workgroups/manage/7\"");
                    StringAssert.Contains(completedHtml, "Eliminar");
                    CollectionAssert.AreEqual(new[] { "api/accounts/currentuser", "api/workgroups?page=1&Id=3",
                        "api/workgroups/totalPages?eventId=3", "/api/events/3", "api/events/3/workgroups/unassigned" }, repository.Requests.ToArray());
                }
                else
                {
                    StringAssert.Contains(completedHtml, "Acceso prohibido");
                    StringAssert.Contains(completedHtml, "href=\"/workgroups/mine\"");
                    AssertNoAdministrativeContent(completedHtml);
                    CollectionAssert.AreEqual(new[] { "api/accounts/currentuser" }, repository.Requests.ToArray());
                }
                Assert.AreEqual(0, repository.Data.Writes.Count);
            }
            finally
            {
                repository.Pending.TrySetResult(null);
                repository.SummaryPending.TrySetResult(new WorkGroupAssignmentsDTO());
                await root.QuiescenceTask;
            }
        });
    }

    private static void AssertNoAdministrativeContent(string html)
    {
        foreach (var content in new[] { "Equipo visible", "Evento visible", "Grupos de Trabajo", "Buscar...",
            "/workgroups/create/", "/workgroups/edit/", "/workgroups/manage/", "Eliminar" })
            Assert.IsFalse(html.Contains(content), $"Unexpected administrative content: {content}");
    }

    private sealed class DelayedCurrentUserRepository(string outcome) : IRepository
    {
        public TaskCompletionSource<CurrentUserDTO?> Pending { get; } = new();
        public TaskCompletionSource<WorkGroupAssignmentsDTO> SummaryPending { get; } = new();
        public TaskCompletionSource SummaryRequested { get; } = new();
        public List<string> Requests { get; } = [];
        public AdministrationUiRepository Data { get; } = new()
        {
            Read = url => url switch
            {
                "api/workgroups?page=1&Id=3" => new List<WorkGroup>
                    { new() { Id = 7, EventId = 3, Name = "Equipo visible", CoordinatorId = "owner" } },
                "api/workgroups/totalPages?eventId=3" => 1,
                "/api/events/3" => new Event { Id = 3, Name = "Evento visible" },
                "api/events/3/workgroups/unassigned" => new WorkGroupAssignmentsDTO(),
                _ => throw new NotSupportedException(url)
            }
        };

        public void Complete()
        {
            if (outcome == "NetworkError") Pending.SetException(new HttpRequestException("Test connection loss"));
            else if (outcome == "Canceled") Pending.SetException(new TaskCanceledException("Test cancellation"));
            else Pending.SetResult(outcome is "Forbidden" or "MissingUser" ? null
                : new CurrentUserDTO { UserId = "actor", UserType = outcome == "AdminSummaryPending" ? "Admin" : outcome });
        }

        public async Task<HttpResponseWrapper<T>> GetAsync<T>(string url)
        {
            Requests.Add(url);
            if (url == "api/events/3/workgroups/unassigned" && outcome == "AdminSummaryPending")
            {
                SummaryRequested.SetResult();
                return new((T)(object)await SummaryPending.Task, false, new HttpResponseMessage(HttpStatusCode.OK));
            }
            if (url != "api/accounts/currentuser") return await Data.GetAsync<T>(url);
            var user = await Pending.Task;
            var status = outcome == "Forbidden" ? HttpStatusCode.Forbidden : HttpStatusCode.OK;
            return new((T?)(object?)user, status != HttpStatusCode.OK, new HttpResponseMessage(status));
        }

        public Task<HttpResponseWrapper<object>> GetAsync(string url) => Data.GetAsync(url);
        public Task<HttpResponseWrapper<object>> PostAsync<T>(string url, T model) => Data.PostAsync(url, model);
        public Task<HttpResponseWrapper<R>> PostAsync<T, R>(string url, T model) => Data.PostAsync<T, R>(url, model);
        public Task<HttpResponseWrapper<object>> PutAsync<T>(string url, T model) => Data.PutAsync(url, model);
        public Task<HttpResponseWrapper<R>> PutAsync<T, R>(string url, T model) => Data.PutAsync<T, R>(url, model);
        public Task<HttpResponseWrapper<object>> DeleteAsync<T>(string url) => Data.DeleteAsync<T>(url);
    }
}
