using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components.Forms;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupCapacityUiTests
{
    [DataTestMethod]
    [DataRow(null, 1, "Sin cupo definido", true)]
    [DataRow(3, 1, "Faltan: 2", true)]
    [DataRow(1, 1, "Cupo completo", false)]
    [DataRow(1, 2, "Exceso histórico: 1", false)]
    public async Task ManageShowsTruthfulCapacityAndKeepsRemovalAtFull(int? capacity, int occupied, string label, bool canAdd)
    {
        var group = new WorkGroupMembersDTO
        {
            Id = 7, EventId = 3, Name = "Equipo", Capacity = capacity,
            Members = Enumerable.Range(1, occupied).Select(i => new WorkGroupPersonDTO { UserId = $"m{i}", FullName = $"Persona {i}" }).ToList(),
            EligibleMembers = [new() { UserId = "next", FullName = "Candidato" }]
        };
        var repository = new AdministrationUiRepository { Read = _ => group };
        await AdministrationUiHarness.WithAsync<WorkGroupManage>(repository, new() { ["GroupId"] = 7 }, (html, _) =>
        {
            StringAssert.Contains(html(), label);
            StringAssert.Contains(html(), $"Ocupados: {occupied}");
            Assert.AreEqual(canAdd, html().Contains("<select"));
            StringAssert.Contains(html(), "Eliminar integrante");
            Assert.AreEqual(0, repository.Writes.Count);
            return Task.CompletedTask;
        }, "Coordinator");
    }

    [DataTestMethod]
    [DataRow(null, "Sin cupo definido")]
    [DataRow(3, "Faltan: 2")]
    [DataRow(1, "Cupo completo")]
    public async Task AdministrativeListUsesLoadedMembershipCount(int? capacity, string label)
    {
        var repository = new AdministrationUiRepository { Read = url => url switch
        {
            "api/accounts/currentuser" => new CurrentUserDTO { UserType = "Admin" },
            "api/workgroups?page=1&Id=3" => new List<LogisticoWebAPI.Shared.Entities.WorkGroup>
            { new() { Id = 7, EventId = 3, Name = "Equipo", Capacity = capacity,
                Members = [new() { UserId = "member" }] } },
            "api/workgroups/totalPages?eventId=3" => 1,
            "/api/events/3" => new LogisticoWebAPI.Shared.Entities.Event { Name = "Evento" },
            "api/events/3/workgroups/unassigned" => new WorkGroupAssignmentsDTO(),
            _ => throw new NotSupportedException(url)
        } };
        await AdministrationUiHarness.WithAsync<WorkGroupsIndex>(repository, new() { ["EventId"] = 3 }, (html, _) =>
        {
            StringAssert.Contains(html(), "Ocupados: 1");
            StringAssert.Contains(html(), label);
            StringAssert.Contains(html(), "/workgroups/edit/7");
            StringAssert.Contains(html(), "/workgroups/manage/7");
            return Task.CompletedTask;
        }, "Admin");
    }

    [TestMethod]
    public async Task CreationOffersLabeledNumericCapacityBoundToValidatedDto()
    {
        var repository = new AdministrationUiRepository { Read = url => url == "api/accounts/currentuser"
            ? new CurrentUserDTO { UserType = "Admin" } : new List<LogisticoWebAPI.Shared.Entities.User>() };
        await AdministrationUiHarness.WithAsync<WorkGroupCreate>(repository, new() { ["EventId"] = 3 }, async (html, components) =>
        {
            StringAssert.Contains(html(), "for=\"new-group-capacity\"");
            StringAssert.Contains(html(), "El coordinador no ocupa cupo.");
            await components.Latest<InputText>().ValueChanged.InvokeAsync("Equipo nuevo");
            var context = components.Latest<EditForm>().EditContext!;
            Assert.IsFalse(context.Validate());
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(10);
            Assert.AreEqual(10, ((WorkGroupDTO)context.Model).Capacity);
            Assert.IsTrue(context.Validate());
            Assert.AreEqual(0, repository.Writes.Count);
        }, "Admin");
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task CreationRejectsNonpositiveCapacityWithFieldFeedback(int capacity)
    {
        var repository = new AdministrationUiRepository { Read = url => url == "api/accounts/currentuser"
            ? new CurrentUserDTO { UserType = "Admin" } : new List<LogisticoWebAPI.Shared.Entities.User>() };
        await AdministrationUiHarness.WithAsync<WorkGroupCreate>(repository, new() { ["EventId"] = 3 }, async (html, components) =>
        {
            await components.Latest<InputText>().ValueChanged.InvokeAsync("Equipo nuevo");
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(capacity);
            var context = components.Latest<EditForm>().EditContext!;
            ((WorkGroupDTO)context.Model).CoordinatorId = "next";
            Assert.IsFalse(context.Validate(), "Invalid form must not reach OnValidSubmit.");
            CollectionAssert.AreEqual(new[] { "El cupo debe ser un número entero mayor que cero." },
                context.GetValidationMessages(context.Field(nameof(WorkGroupDTO.Capacity))).ToArray());
            StringAssert.Contains(html(), "El cupo debe ser un número entero mayor que cero.");
            Assert.AreEqual(0, repository.Writes.Count);
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(2);
            Assert.IsTrue(context.Validate());
            Assert.AreEqual(0, context.GetValidationMessages().Count());
        }, "Admin");
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task EditRejectsNonpositiveCapacityLocallyAndPreservesNullOmission(int capacity)
    {
        var model = new WorkGroupAdministrationDTO { Id = 7, EventId = 3, Name = "Equipo", CoordinatorId = "owner", Capacity = 4 };
        var repository = new AdministrationUiRepository { Read = url => url == "api/accounts/currentuser"
            ? new CurrentUserDTO { UserType = "Admin" } : model };
        await AdministrationUiHarness.WithAsync<WorkGroupEdit>(repository, new() { ["GroupId"] = 7 }, async (html, components) =>
        {
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(capacity);
            var form = components.Latest<EditForm>();
            var context = form.EditContext!;
            context.NotifyFieldChanged(context.Field(nameof(WorkGroupAdministrationDTO.Capacity)));
            StringAssert.Contains(html(), "El cupo debe ser un número entero mayor que cero.");
            Assert.IsFalse(context.Validate(), "Invalid form must not reach OnValidSubmit.");
            CollectionAssert.AreEqual(new[] { "El cupo debe ser un número entero mayor que cero." },
                context.GetValidationMessages(context.Field(nameof(WorkGroupAdministrationDTO.Capacity))).ToArray());
            await form.OnValidSubmit.InvokeAsync(context);
            Assert.AreEqual(0, repository.Writes.Count, "Even a stale callback must not write invalid capacity.");
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(null);
            context.NotifyFieldChanged(context.Field(nameof(WorkGroupAdministrationDTO.Capacity)));
            Assert.IsTrue(context.Validate());
            Assert.AreEqual(0, context.GetValidationMessages().Count());
            await form.OnValidSubmit.InvokeAsync(context);
            Assert.AreEqual(1, repository.Writes.Count);
            Assert.IsNull(((WorkGroupAdministrationDTO)repository.Writes[0].Model!).Capacity);
        }, "Admin");
    }

    [TestMethod]
    public async Task StaleAddCallbackChecksNewCapacityButRemovalStillWorks()
    {
        var group = new WorkGroupMembersDTO { Id = 7, EventId = 3, Capacity = 2,
            Members = [new() { UserId = "member", FullName = "Miembro" }],
            EligibleMembers = [new() { UserId = "next", FullName = "Candidato" }] };
        var repository = new AdministrationUiRepository { Read = _ => group };
        await AdministrationUiHarness.WithAsync<WorkGroupManage>(repository, new() { ["GroupId"] = 7 }, async (html, components) =>
        {
            await components.Latest<InputSelect<string[]>>().ValueChanged.InvokeAsync(["next"]);
            var form = components.Latest<EditForm>();
            group.Capacity = 1;
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(0, repository.Writes.Count);
            Assert.AreEqual(0, ((AddWorkGroupMembersDTO)form.Model!).UserIds.Length);
            StringAssert.Contains(html(), "Cupo completo");
            Assert.IsFalse(html().Contains("<select"));
            StringAssert.Contains(html(), "Eliminar integrante");
        }, "Coordinator");
    }

    [TestMethod]
    public async Task AdminEditExposesCapacityOccupancyAndSubmitsActualNumericCallback()
    {
        var model = new WorkGroupAdministrationDTO { Id = 7, EventId = 3, Name = "Equipo", CoordinatorId = "owner", Capacity = 4, MembersCount = 2,
            Coordinators = [new() { UserId = "owner", FullName = "Coordinador" }] };
        var repository = new AdministrationUiRepository { Read = url => url == "api/accounts/currentuser"
            ? new CurrentUserDTO { UserType = "Admin" } : model };
        await AdministrationUiHarness.WithAsync<WorkGroupEdit>(repository, new() { ["GroupId"] = 7 }, async (html, components) =>
        {
            StringAssert.Contains(html(), "Ocupados: 2");
            StringAssert.Contains(html(), "Cupo máximo");
            await components.Latest<InputNumber<int?>>().ValueChanged.InvokeAsync(2);
            var form = components.Latest<EditForm>();
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Writes.Count);
            Assert.AreEqual(2, ((WorkGroupAdministrationDTO)repository.Writes[0].Model!).Capacity);
            StringAssert.Contains(html(), "Grupo de trabajo actualizado.");
        }, "Admin");
    }
}
