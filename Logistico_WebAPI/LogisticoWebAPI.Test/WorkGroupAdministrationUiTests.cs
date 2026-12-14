using System.Net;
using LogisticoWebAPI.Frontend.Pages.WorkGroups;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using Microsoft.AspNetCore.Components.Forms;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupAdministrationUiTests
{
    [DataTestMethod]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    public async Task ExistingAdminEditSurfaceSendsRenameAndCoordinatorSelectionThroughRealFormCallbacks(string role)
    {
        var repository = Repository(role);
        await AdministrationUiHarness.WithAsync<WorkGroupEdit>(repository, new() { ["GroupId"] = 7 }, async (html, components) =>
        {
            StringAssert.Contains(html(), "Equipo original");
            StringAssert.Contains(html(), "value=\"next\"");
            StringAssert.Contains(html(), "Nuevo coordinador");
            await components.Latest<InputText>().ValueChanged.InvokeAsync("Nombre nuevo");
            await components.Latest<InputSelect<string>>().ValueChanged.InvokeAsync("next");
            var form = components.Latest<EditForm>();
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Writes.Count);
            Assert.AreEqual("api/workgroups/7/administration", repository.Writes[0].Url);
            var model = (WorkGroupAdministrationDTO)repository.Writes[0].Model!;
            Assert.AreEqual("Nombre nuevo", model.Name);
            Assert.AreEqual("next", model.CoordinatorId);
            Assert.IsFalse(html().Contains("disabled"));
        }, role);
    }

    [DataTestMethod]
    [DataRow(400, "Nombre no válido.")]
    [DataRow(403, "Acceso prohibido")]
    [DataRow(409, "El coordinador ya dirige otro grupo.")]
    public async Task RejectedAdministrationDisplaysServerFeedbackWithoutSuccessOrSecondWrite(int status, string message)
    {
        var repository = Repository("Admin", (HttpStatusCode)status, message);
        await AdministrationUiHarness.WithAsync<WorkGroupEdit>(repository, new() { ["GroupId"] = 7 }, async (html, components) =>
        {
            var form = components.Latest<EditForm>();
            await form.OnValidSubmit.InvokeAsync(new EditContext(form.Model!));
            Assert.AreEqual(1, repository.Writes.Count);
            StringAssert.Contains(html(), message);
            Assert.IsFalse(html().Contains("Grupo de trabajo actualizado."));
        }, "Admin");
    }

    [TestMethod]
    public async Task PersistedNonAdminDoesNotReceiveAdministrationFormEvenWithAdminClientRole()
    {
        var repository = Repository("Coordinator");
        await AdministrationUiHarness.WithAsync<WorkGroupEdit>(repository, new() { ["GroupId"] = 7 }, (html, components) =>
        {
            Assert.IsFalse(components.Has<EditForm>());
            StringAssert.Contains(html(), "Acceso prohibido");
            Assert.AreEqual(0, repository.Writes.Count);
            return Task.CompletedTask;
        }, "Admin");
    }

    [TestMethod]
    public async Task ExistingGroupIndexOffersAdminEditAndPreservesFilterCreateDeleteAndMemberNavigation()
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "admin", UserType = "Admin" },
                "api/workgroups?page=1&Id=3&filter=Equipo" => new List<WorkGroup>
                { new() { Id = 7, EventId = 3, Name = "Equipo original", CoordinatorId = "owner" } },
                "api/workgroups/totalPages?eventId=3&filter=Equipo" => 1,
                "/api/events/3" => new Event { Id = 3, Name = "Evento original" },
                "api/events/3/workgroups/unassigned" => new WorkGroupAssignmentsDTO(),
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupsIndex>(repository, new() { ["EventId"] = 3, ["Filter"] = "Equipo" }, (html, _) =>
        {
            StringAssert.Contains(html(), "href=\"/workgroups/edit/7\"");
            StringAssert.Contains(html(), "href=\"/workgroups/create/3\"");
            StringAssert.Contains(html(), "href=\"/workgroups/manage/7\"");
            StringAssert.Contains(html(), "value=\"Equipo\"");
            StringAssert.Contains(html(), "Eliminar");
            StringAssert.Contains(html(), "Evento original");
            Assert.AreEqual(0, repository.Writes.Count);
            return Task.CompletedTask;
        }, "Admin");
    }

    [DataTestMethod]
    [DataRow("Coordinator")]
    [DataRow("User")]
    public async Task DirectAdministrativeIndexRenderingDoesNotExposeOtherGroupsOrControls(string role)
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "owner", UserType = role },
                "api/workgroups?page=1&Id=3" => new List<WorkGroup> { new() { Id = 7, Name = "Equipo ajeno" } },
                "api/workgroups/totalPages?eventId=3" => 1,
                "/api/events/3" => new Event { Id = 3, Name = "Evento" },
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupsIndex>(repository, new() { ["EventId"] = 3 }, (html, _) =>
        {
            Assert.IsFalse(html().Contains("Equipo ajeno"));
            Assert.IsFalse(html().Contains("Eliminar"));
            Assert.IsFalse(html().Contains("/workgroups/create/"));
            Assert.IsFalse(html().Contains("/workgroups/edit/"));
            CollectionAssert.AreEqual(new[] { "api/accounts/currentuser" }, repository.Requests.ToArray());
            return Task.CompletedTask;
        }, "Admin");
    }

    [DataTestMethod]
    [DataRow("Coordinator")]
    [DataRow("User")]
    public async Task DirectCreateRenderingCannotSubmitAsNonAdministrator(string role)
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "owner", UserType = role },
                "api/workgroups/Coordinators/3" => new List<User>(),
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupCreate>(repository, new() { ["EventId"] = 3 }, async (_, components) =>
        {
            var form = components.Latest<EditForm>();
            var editContext = form.EditContext ?? new EditContext(form.Model!);
            ((WorkGroupDTO)editContext.Model).CoordinatorId = "next";
            await form.OnValidSubmit.InvokeAsync(editContext);
            Assert.AreEqual(0, repository.Writes.Count);
            CollectionAssert.AreEqual(new[] { "api/accounts/currentuser" }, repository.Requests.ToArray());
        }, "Admin");
    }

    [DataTestMethod]
    [DataRow("Admin")]
    [DataRow("SuperAdmin")]
    public async Task AdministratorsRetainCoordinatorSelectionOnCreate(string role)
    {
        var repository = new AdministrationUiRepository
        {
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "admin", UserType = role },
                "api/workgroups/Coordinators/3" => new List<User>
                { new() { Id = "next", FirstName = "Ana", LastName = "Coordinadora" } },
                _ => throw new NotSupportedException(url)
            }
        };
        await AdministrationUiHarness.WithAsync<WorkGroupCreate>(repository, new() { ["EventId"] = 3 }, (html, components) =>
        {
            StringAssert.Contains(html(), "value=\"next\"");
            StringAssert.Contains(html(), "Ana Coordinadora");
            StringAssert.Contains(html(), "Crear Grupo de Trabajo");
            Assert.IsFalse(html().Contains("disabled"));
            Assert.IsTrue(components.Has<EditForm>());
            CollectionAssert.AreEqual(new[] { "api/accounts/currentuser", "api/workgroups/Coordinators/3" }, repository.Requests.ToArray());
            return Task.CompletedTask;
        }, role);
    }

    [TestMethod]
    public void AdministrativeRoutesExcludeCoordinatorRole()
    {
        foreach (var type in new[] { typeof(WorkGroupsIndex), typeof(WorkGroupCreate) })
        {
            var attribute = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)Attribute.GetCustomAttribute(
                type, typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
            Assert.AreEqual("Admin,SuperAdmin", attribute.Roles);
        }
    }

    private static AdministrationUiRepository Repository(string persistedRole, HttpStatusCode writeStatus = HttpStatusCode.OK, string message = "")
        => new()
        {
            WriteStatus = writeStatus,
            WriteMessage = message,
            Read = url => url switch
            {
                "api/accounts/currentuser" => new CurrentUserDTO { UserId = "actor", UserType = persistedRole },
                "api/workgroups/7/administration" => new WorkGroupAdministrationDTO
                {
                    Id = 7, EventId = 3, Name = "Equipo original", CoordinatorId = "owner",
                    Coordinators = [new() { UserId = "owner", FullName = "Coordinador actual" },
                        new() { UserId = "next", FullName = "Nuevo coordinador" }]
                },
                _ => throw new NotSupportedException(url)
            }
        };
}
