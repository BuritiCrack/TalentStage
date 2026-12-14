using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupCapacityTests
{
    private const string Administration = "/api/workgroups/1/administration";
    private const string Members = "/api/workgroups/1/members";
    private const string Full = "El grupo no tiene cupo suficiente para agregar las personas seleccionadas.";
    private const string Positive = "El cupo debe ser un número entero mayor que cero.";

    [DataTestMethod]
    [DataRow(null)]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task CreationRequiresPositiveCapacityWithoutChangingAnyResource(int? capacity)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
            new { name = "Nuevo", eventId = 1, coordinatorId = "next", capacity });
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), Positive);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task OmittedOrFractionalCreationCapacityIsRejectedAndDtoValidatesCreationOnly()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        foreach (var json in new[] { "{\"name\":\"Nuevo\",\"eventId\":1,\"coordinatorId\":\"next\"}",
            "{\"name\":\"Nuevo\",\"eventId\":1,\"coordinatorId\":\"next\",\"capacity\":1.5}" })
        {
            var response = await fixture.Client.PostAsync("/api/workgroups/full",
                new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.AreEqual(before, await fixture.SnapshotAsync());
        }
        var model = new WorkGroupDTO { Name = "Nuevo", EventId = 1, CoordinatorId = "next" };
        Assert.AreEqual(Positive, model.ValidateCreationCapacity()!.ErrorMessage);
        model.Capacity = 1;
        Assert.IsNull(model.ValidateCreationCapacity());
        Assert.IsTrue(Validator.TryValidateObject(model, new(model), [], true));
        model.Id = 1;
        model.Capacity = null;
        Assert.IsTrue(Validator.TryValidateObject(model, new(model), [], true));
    }

    [DataTestMethod]
    [DataRow("admin")]
    [DataRow("superadmin")]
    public async Task CreationPersistsExplicitCapacityWithoutCountingCoordinator(string actor)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn(actor);
        var response = await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Name = "Nuevo", EventId = 1, CoordinatorId = "next", Capacity = 10 });
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<WorkGroup>())!;
        Assert.AreEqual(10, created.Capacity);
        var administration = (await fixture.Client.GetFromJsonAsync<WorkGroupAdministrationDTO>(
            $"/api/workgroups/{created.Id}/administration"))!;
        Assert.AreEqual(10, administration.Capacity);
        Assert.AreEqual(0, administration.MembersCount);
        Assert.AreEqual("next", administration.CoordinatorId);
    }

    [TestMethod]
    public async Task PaginatedAdministrativeReadLoadsRealMembershipCount()
    {
        await using var fixture = await CreateAsync(4, extraMember: true);
        fixture.SignIn("admin");
        var response = await fixture.Client.GetAsync("/api/workgroups?page=1&Id=1");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var groups = (await response.Content.ReadFromJsonAsync<List<WorkGroup>>())!;
        var group = groups.Single(g => g.Id == 1);
        Assert.AreEqual(4, group.Capacity);
        Assert.AreEqual(2, group.MembersCount);
        Assert.AreEqual(2, group.Members!.Count);
    }

    [DataTestMethod]
    [DataRow("owner")]
    [DataRow("member")]
    [DataRow("outsider")]
    public async Task ForgedAdminClaimCannotSetCapacityThroughEitherUpdateOrCreation(string actor)
    {
        await using var fixture = await CreateAsync(2);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        fixture.SignIn(actor);
        foreach (var route in new[] { Administration, "/api/workgroups/full" })
        {
            var response = await fixture.Client.PutAsJsonAsync(route,
                new { id = 1, name = "Injected", eventId = 1, coordinatorId = "owner", capacity = 100 });
            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual("", await response.Content.ReadAsStringAsync());
        }
        Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
            new { name = "Injected", eventId = 1, coordinatorId = "next", capacity = 100 })).StatusCode);
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BothUpdatesRejectBelowOccupancyAndNonpositiveButAcceptExactAndFutureIncrease(bool legacy)
    {
        await using var fixture = await CreateAsync(4, extraMember: true);
        fixture.SignIn("admin");
        var route = legacy ? "/api/workgroups/full" : Administration;
        var read = (await fixture.Client.GetFromJsonAsync<WorkGroupAdministrationDTO>(Administration))!;
        Assert.AreEqual(4, read.Capacity);
        Assert.AreEqual(2, read.MembersCount);
        foreach (var capacity in new[] { 1, 0, -1 })
        {
            var before = await fixture.SnapshotAsync();
            var rejected = await fixture.Client.PutAsJsonAsync(route,
                new { id = 1, name = "Must not rename", eventId = 1, coordinatorId = "owner", capacity });
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
            StringAssert.Contains(await rejected.Content.ReadAsStringAsync(), capacity == 1
                ? "El cupo no puede ser inferior al número de integrantes actuales." : Positive);
            Assert.AreEqual(before, await fixture.SnapshotAsync());
        }
        foreach (var capacity in new[] { 2, 5 })
        {
            var response = await fixture.Client.PutAsJsonAsync(route,
                new { id = 1, name = "Nuevo nombre", eventId = 1, coordinatorId = "owner", capacity });
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            read = (await fixture.Client.GetFromJsonAsync<WorkGroupAdministrationDTO>(Administration))!;
            Assert.AreEqual(capacity, read.Capacity);
            Assert.AreEqual(2, read.MembersCount);
            Assert.AreEqual("Nuevo nombre", read.Name);
            Assert.AreEqual("owner", read.CoordinatorId);
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task NullOrOmittedCapacityPreservesConfiguredLimitAndLegacyNullRemainsEditable(bool legacy)
    {
        await using var fixture = await CreateAsync(null);
        fixture.SignIn("admin");
        var route = legacy ? "/api/workgroups/full" : Administration;
        int? expectedCapacity = null;
        foreach (var capacity in new int?[] { null, 2, null })
        {
            Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.PutAsJsonAsync(route,
                new { id = 1, name = "Renombrado", eventId = 1, coordinatorId = "owner", capacity })).StatusCode);
            var read = (await fixture.Client.GetFromJsonAsync<WorkGroupAdministrationDTO>(Administration))!;
            expectedCapacity = capacity ?? expectedCapacity;
            Assert.AreEqual(expectedCapacity, read.Capacity);
        }
        Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.PutAsJsonAsync(route,
            new { id = 1, name = "Omitido", eventId = 1, coordinatorId = "owner" })).StatusCode);
        Assert.AreEqual(2, (await fixture.Client.GetFromJsonAsync<WorkGroupAdministrationDTO>(Administration))!.Capacity);
        var group = (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!;
        Assert.AreEqual("Omitido", group.Name);
        Assert.AreEqual("member", group.Members.Single().UserId);
    }

    [DataTestMethod]
    [DataRow("admin", false)]
    [DataRow("superadmin", false)]
    [DataRow("owner", false)]
    [DataRow("admin", true)]
    [DataRow("superadmin", true)]
    [DataRow("owner", true)]
    public async Task FullGroupRejectsEveryAuthorizedRoleAndBatchWithoutAnyChanges(string actor, bool batch)
    {
        await using var fixture = await CreateAsync(1);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        fixture.SignIn(actor);
        var response = batch ? await fixture.Client.PostAsJsonAsync(Members + "/batch", new { userIds = new[] { "outsider", "unregistered" } })
            : await fixture.Client.PostAsJsonAsync(Members, new { userId = "outsider" });
        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(Full, await response.Content.ReadAsStringAsync());
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        var read = (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!;
        Assert.AreEqual(1, read.Capacity);
        Assert.AreEqual(1, read.Members.Count);
        Assert.AreEqual("owner", read.CoordinatorId);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OneFreeSlotAcceptsOneUniqueAdditionAndThenStillAllowsRemoval(bool batch)
    {
        await using var fixture = await CreateAsync(2);
        fixture.SignIn("owner");
        var response = batch ? await fixture.Client.PostAsJsonAsync(Members + "/batch", new { userIds = new[] { "outsider", "outsider" } })
            : await fixture.Client.PostAsJsonAsync(Members, new { userId = "outsider" });
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        if (batch) Assert.AreEqual("outsider", (await response.Content.ReadFromJsonAsync<List<WorkGroupPersonDTO>>())!.Single().UserId);
        else Assert.AreEqual("outsider", (await response.Content.ReadFromJsonAsync<WorkGroupPersonDTO>())!.UserId);
        var read = (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!;
        CollectionAssert.AreEquivalent(new[] { "member", "outsider" }, read.Members.Select(m => m.UserId).ToArray());
        Assert.AreEqual(2, read.Capacity);
        Assert.AreEqual("owner", read.CoordinatorId);
        var duplicate = await fixture.Client.PostAsJsonAsync(Members, new { userId = "outsider" });
        Assert.AreEqual(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.AreEqual("La persona ya pertenece a este grupo.", await duplicate.Content.ReadAsStringAsync());
        Assert.AreEqual(HttpStatusCode.NoContent, (await fixture.Client.DeleteAsync(Members + "/outsider")).StatusCode);
        Assert.AreEqual(1, (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!.Members.Count);
    }

    [TestMethod]
    public async Task OneFreeSlotRejectsTwoUniquePeopleAtomicallyAndPreservesEligibilityErrors()
    {
        await using var fixture = await CreateAsync(2);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.PostAsJsonAsync(Members + "/batch", new { userIds = new[] { "outsider", "unregistered", "outsider" } });
        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(Full, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        response = await fixture.Client.PostAsJsonAsync(Members + "/batch", new { userIds = new[] { "outsider", "member" } });
        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("Una o más personas ya no son elegibles para este grupo.", await response.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task UnconfiguredLegacyGroupsRemainUnlimitedAndHistoricalExcessIsNotDeleted()
    {
        await using var fixture = await CreateAsync(null);
        fixture.SignIn("admin");
        Assert.IsNull((await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!.Capacity);
        Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.PostAsJsonAsync(Members + "/batch",
            new { userIds = new[] { "outsider", "unregistered" } })).StatusCode);
        Assert.AreEqual(3, (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!.Members.Count);
        await using var historical = await CreateAsync(1, extraMember: true);
        historical.SignIn("admin");
        var before = await historical.SnapshotAsync();
        var read = (await historical.Client.GetFromJsonAsync<WorkGroupMembersDTO>(Members))!;
        Assert.AreEqual(1, read.Capacity);
        Assert.AreEqual(2, read.Members.Count);
        var rejected = await historical.Client.PostAsJsonAsync(Members, new { userId = "unregistered" });
        Assert.AreEqual(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.AreEqual(Full, await rejected.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await historical.SnapshotAsync());
    }

    [TestMethod]
    public async Task EndRestrictionPrecedesFullCapacityAndDuplicateForAllMemberWrites()
    {
        await using var fixture = await CreateAsync(1, ended: true);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        foreach (var actor in new[] { "admin", "superadmin", "owner" })
        {
            fixture.SignIn(actor);
            foreach (var response in new[] {
                await fixture.Client.PostAsJsonAsync(Members, new { userId = "member" }),
                await fixture.Client.PostAsJsonAsync(Members + "/batch", new { userIds = new[] { "outsider" } }),
                await fixture.Client.DeleteAsync(Members + "/member") })
            {
                Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
                Assert.AreEqual("El evento ya terminó. No se pueden modificar los integrantes del grupo.", await response.Content.ReadAsStringAsync());
            }
        }
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    private static Task<AdministrationFixture> CreateAsync(int? capacity, bool extraMember = false, bool ended = false)
        => AdministrationFixture.CreateAsync(endDate: ended ? new DateTime(2000, 1, 1) : null, seed: context =>
        {
            context.WorkGroups.Local.Single(g => g.Id == 1).Capacity = capacity;
            foreach (var id in new[] { "outsider", "unregistered" })
                context.EventUsers.Add(new EventUser { EventId = 1, UserId = id, Status = ApplicationStatus.Accepted });
            if (extraMember) context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = 1, UserId = "outsider" });
        });
}
