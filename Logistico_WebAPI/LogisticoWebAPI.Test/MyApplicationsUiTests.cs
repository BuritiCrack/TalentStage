using LogisticoWebAPI.Frontend.Pages.Events;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;

namespace LogisticoWebAPI.Test;

[TestClass]
public class MyApplicationsUiTests
{
    private static List<EventUser> Applications() =>
    [
        new() { EventId = 3, Status = ApplicationStatus.Pending, Event = new() { Id = 3, Name = "Asignado histórico", EndDate = new DateTime(2000, 1, 1) } },
        new() { EventId = 4, Status = ApplicationStatus.Accepted, Event = new() { Id = 4, Name = "Aceptado sin equipo" } },
        new() { EventId = 5, Status = ApplicationStatus.Rejected, Event = new() { Id = 5, Name = "Rechazado" } },
        new() { EventId = 6, Status = ApplicationStatus.CancelledByUser, Event = new() { Id = 6, Name = "Cancelado" } }
    ];

    [TestMethod]
    public async Task ButtonsDependOnConfirmedEventAssignmentNotApplicationStatusWithOneBulkRequest()
    {
        var repository = new PersonalTeamRepository { Read = url => Task.FromResult<object?>(url switch
        {
            "api/eventapplications/myapplications" => Applications(),
            "api/myworkgroups" => new List<MyWorkGroupDTO> { new() { Id = 7, EventId = 3 }, new() { Id = 8, EventId = 3 }, new() { Id = 9, EventId = 99 } },
            _ => throw new NotSupportedException(url)
        }) };
        await PersonalTeamHarness.WithAsync<MyApplications>(repository, [], async renderer =>
        {
            await renderer.Load;
            var html = renderer.Markup();
            StringAssert.Contains(html, "href=\"/myteam/3\"");
            Assert.AreEqual(1, html.Split("Ver mi equipo").Length - 1);
            foreach (var id in new[] { 4, 5, 6, 99 }) Assert.IsFalse(html.Contains($"/myteam/{id}"));
            foreach (var text in new[] { "Pendiente", "Aceptado", "Rechazado", "Cancelado", "href=\"/events\"", "Ver más eventos" }) StringAssert.Contains(html, text);
            Assert.AreEqual(2, html.Split("Cancelar Aplicación").Length - 1);
            CollectionAssert.AreEqual(new[] { "api/eventapplications/myapplications", "api/myworkgroups" }, repository.Requests.ToArray());
            Assert.AreEqual(0, repository.Deletes.Count);
        });
    }

    [DataTestMethod]
    [DataRow("network")]
    [DataRow("cancel")]
    [DataRow("403")]
    public async Task PendingAndFailedTeamReadKeepApplicationActionsUsableWithoutButtonFlash(string failure)
    {
        var pending = new TaskCompletionSource<object?>();
        var repository = new PersonalTeamRepository
        {
            DenyTeamRead = failure == "403",
            Read = url => url == "api/myworkgroups" ? pending.Task : Task.FromResult<object?>(Applications())
        };
        await PersonalTeamHarness.WithAsync<MyApplications>(repository, [], async renderer =>
        {
            StringAssert.Contains(renderer.Markup(), "Cancelar Aplicación");
            StringAssert.Contains(renderer.Markup(), "Ver más eventos");
            Assert.IsFalse(renderer.Markup().Contains("Ver mi equipo"));
            if (failure == "403") pending.SetResult(new List<MyWorkGroupDTO>());
            else pending.SetException(failure == "network" ? new HttpRequestException() : new OperationCanceledException());
            await renderer.Load;
            StringAssert.Contains(renderer.Markup(), "No se pudo consultar tu asignación de equipo. Tus postulaciones siguen disponibles.");
            Assert.IsFalse(renderer.Markup().Contains("Ver mi equipo"));
            StringAssert.Contains(renderer.Markup(), "Cancelar Aplicación");
            Assert.AreEqual(1, repository.Requests.Count(url => url == "api/myworkgroups"));
        });
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task CancelUsesRenderedCallbackAndExistingEventIdConfirmationAndReload(bool confirm)
    {
        var repository = new PersonalTeamRepository { Read = url => Task.FromResult<object?>(url == "api/myworkgroups"
            ? new List<MyWorkGroupDTO>() : Applications()) };
        await PersonalTeamHarness.WithAsync<MyApplications>(repository, [], async renderer =>
        {
            await renderer.Load;
            await renderer.ClickCancelAsync();
            CollectionAssert.AreEqual(confirm ? new[] { "api/eventapplications/cancel/3" } : Array.Empty<string>(), repository.Deletes.ToArray());
            Assert.AreEqual(confirm ? 2 : 1, repository.Requests.Count(url => url == "api/eventapplications/myapplications"));
            StringAssert.Contains(renderer.Markup(), "Pendiente");
            StringAssert.Contains(renderer.Markup(), "href=\"/events\"");
        }, confirm: confirm);
    }

}
