using System.Net;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Frontend.Shared;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;

namespace LogisticoWebAPI.Test;

[TestClass]
[DoNotParallelize]
public class WorkGroupAssignmentsUiTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EmptyOrFailedSummaryPreservesActionsAndFilteringNeverReloadsSummary(bool failure)
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserType = "Admin" },
                "api/events/3/workgroups/unassigned" => failure
                    ? throw new HttpRequestException("Unavailable") : new WorkGroupAssignmentsDTO(),
                "/api/events/3" => new Event { Name = "Evento" },
                _ when url.StartsWith("api/workgroups/totalPages") => 1,
                _ when url.StartsWith("api/workgroups?") => new List<WorkGroup> { new() { Id = 7, Name = "Equipo" } },
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupsIndex>(repository, new() { ["EventId"] = 3 }, async (html, components) =>
        {
            StringAssert.Contains(html(), failure ? "No se pudo cargar el resumen de personas sin grupo."
                : "No hay personas aceptadas en este evento.");
            StringAssert.Contains(html(), "/workgroups/create/3");
            StringAssert.Contains(html(), "/workgroups/edit/7");
            StringAssert.Contains(html(), "Eliminar");
            await components.Latest<GenericFilter>().Callback("Equipo");
            Assert.AreEqual(1, repository.Requests.Count(url => url == "api/events/3/workgroups/unassigned"));
            Assert.AreEqual(0, repository.Writes.Count);
        }, "Admin");
    }

    [TestMethod]
    public async Task RenderedToggleShowsOnlyNamesAndRolesWithoutAnotherRequestAndCanCollapse()
    {
        await WorkGroupDeletionUiTests.WithIndexAsync(true, HttpStatusCode.NoContent, false, async (renderer, repository, _, _) =>
        {
            var html = renderer.Markup();
            StringAssert.Contains(html, "Aceptados: 5");
            StringAssert.Contains(html, "Asignados: 3");
            StringAssert.Contains(html, "Sin asignar: 2");
            StringAssert.Contains(html, "Ver personas sin grupo");
            Assert.IsFalse(html.Contains("Ana Persona"));
            var reads = repository.Reads.ToArray();
            await renderer.TogglePeopleAsync();
            html = renderer.Markup();
            StringAssert.Contains(html, "Ana Persona");
            StringAssert.Contains(html, "Coordinador");
            StringAssert.Contains(html, "Luis Persona");
            StringAssert.Contains(html, "Usuario");
            Assert.IsFalse(html.Contains("@example.test"));
            CollectionAssert.AreEqual(reads, repository.Reads.ToArray());
            await renderer.TogglePeopleAsync();
            Assert.IsFalse(renderer.Markup().Contains("Ana Persona"));
            await renderer.ClickDeleteAsync();
            Assert.AreEqual(2, repository.Reads.Count(url => url == "api/events/3/workgroups/unassigned"));
            Assert.IsFalse(renderer.Markup().Contains("Ana Persona"));
        });
    }
}
