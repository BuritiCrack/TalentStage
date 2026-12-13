using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LogisticoWebAPI.Shared.DTOs;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupAdministrationTests
{
    private const string Route = "/api/workgroups/1/administration";

    [DataTestMethod]
    [DataRow("admin", "next")]
    [DataRow("superadmin", "cross")]
    public async Task AdministratorsCanReassignAcceptedCoordinatorWithoutMembershipOrGlobalRoleChanges(string actor, string candidate)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn(actor);
        async Task<string[]> ReadMemberIdsAsync(int id)
        {
            var read = await fixture.Client.GetAsync($"/api/workgroups/{id}/members");
            Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
            var membership = await read.Content.ReadFromJsonAsync<WorkGroupMembersDTO>();
            Assert.IsNotNull(membership);
            return membership.Members.Select(m => m.UserId).ToArray();
        }
        var before = await fixture.Client.GetFromJsonAsync<JsonElement>("/api/workgroups/full");
        // Full returns nullable entity navigations; the membership endpoint provides authoritative lists, including empty groups.
        var membersBefore = new Dictionary<int, string[]>();
        foreach (var existing in before.EnumerateArray())
        {
            var id = existing.GetProperty("id").GetInt32();
            membersBefore.Add(id, await ReadMemberIdsAsync(id));
        }
        var usersBefore = await fixture.UsersSnapshotAsync();
        var response = await fixture.Client.PutAsJsonAsync(Route, new { name = "Renombrado", coordinatorId = candidate, eventId = 2 });
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var after = await fixture.Client.GetFromJsonAsync<JsonElement>("/api/workgroups/full");
        var group = after.EnumerateArray().Single(g => g.GetProperty("id").GetInt32() == 1);
        Assert.AreEqual("Renombrado", group.GetProperty("name").GetString());
        Assert.AreEqual(candidate, group.GetProperty("coordinatorId").GetString());
        Assert.AreEqual(1, group.GetProperty("eventId").GetInt32());
        Assert.AreEqual("Conservar descripción", group.GetProperty("description").GetString());
        CollectionAssert.AreEqual(new[] { "member" }, await ReadMemberIdsAsync(1));
        foreach (var (id, memberIds) in membersBefore)
            CollectionAssert.AreEquivalent(memberIds, await ReadMemberIdsAsync(id));
        foreach (var other in before.EnumerateArray().Where(g => g.GetProperty("id").GetInt32() != 1))
        {
            var unchanged = after.EnumerateArray().Single(g => g.GetProperty("id").GetInt32() == other.GetProperty("id").GetInt32());
            Assert.AreEqual(other.GetProperty("name").GetString(), unchanged.GetProperty("name").GetString());
            Assert.AreEqual(other.GetProperty("coordinatorId").GetString(), unchanged.GetProperty("coordinatorId").GetString());

        }
        fixture.SignIn("owner");
        Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.GetAsync("/api/workgroups/1/members")).StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.GetAsync("/api/workgroups/2/members")).StatusCode);
        fixture.SignIn(candidate);
        Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.GetAsync("/api/workgroups/1/members")).StatusCode);
        // No global promotion, user edit/deletion or membership revocation accompanies reassignment.
        Assert.AreEqual(usersBefore, await fixture.UsersSnapshotAsync());
        var administration = await fixture.Client.GetAsync(Route);
        Assert.AreEqual(HttpStatusCode.Forbidden, administration.StatusCode);
    }

    [DataTestMethod]
    [DataRow("owner")]
    [DataRow("member")]
    [DataRow("outsider")]
    [DataRow("missing")]
    [DataRow("")]
    public async Task PersistedNonAdministratorsCannotReadOrWriteAdministrationOrRenameThroughFullPut(string actor)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        fixture.SignIn(actor);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.GetAsync(Route)).StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden,
            (await fixture.Client.PutAsJsonAsync(Route, new { name = "Injected", coordinatorId = "next" })).StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.PutAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Id = 1, Name = "Injected", EventId = 1, CoordinatorId = "next" })).StatusCode);
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("owner")]
    [DataRow("member")]
    public async Task ExistingFullPutCannotBypassAdministratorOnlyRename(string actor)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        fixture.SignIn(actor);
        var response = await fixture.Client.PutAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Id = 1, Name = "Injected", EventId = 1, CoordinatorId = "owner" });
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task AdministrationRequiresAuthenticationAndMissingGroupDoesNotWrite()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync(Route)).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized,
            (await fixture.Client.PutAsJsonAsync(Route, new { name = "Injected", coordinatorId = "next" })).StatusCode);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        Assert.AreEqual(HttpStatusCode.NotFound, (await fixture.Client.GetAsync("/api/workgroups/999/administration")).StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound,
            (await fixture.Client.PutAsJsonAsync("/api/workgroups/999/administration", new { name = "New", coordinatorId = "next" })).StatusCode);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("pending")]
    [DataRow("rejected")]
    [DataRow("cancelled")]
    [DataRow("wrong-event")]
    [DataRow("unregistered")]
    [DataRow("member")]
    [DataRow("missing")]
    [DataRow("")]
    [DataRow(" ")]
    public async Task ReassignmentRequiresAcceptedSameEventCoordinatorAndRejectedWritesAreAtomic(string candidate)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.PutAsJsonAsync(Route, new { name = "Must not rename", coordinatorId = candidate });
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task CoordinatorAlreadyOwningAnotherGroupInSameEventIsRejectedButCandidatesFromOtherEventsRemainAvailable()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var read = await fixture.Client.GetAsync(Route);
        Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
        var model = (await read.Content.ReadFromJsonAsync<WorkGroupAdministrationDTO>())!;
        CollectionAssert.AreEquivalent(new[] { "owner", "next", "cross" }, model.Coordinators.Select(c => c.UserId).ToArray());
        Assert.AreEqual(HttpStatusCode.Conflict,
            (await fixture.Client.PutAsJsonAsync(Route, new { name = "Must not rename", coordinatorId = "busy" })).StatusCode);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("123456789012345678901234567890123456789012345678901")]
    [DataRow("Segundo")]
    public async Task InvalidRenameCannotPartiallyReassignAndFullPutCannotBypassNameConstraints(string name)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.PutAsJsonAsync(Route, new { name, coordinatorId = "next" });
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        var legacy = await fixture.Client.PutAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Id = 1, Name = name, EventId = 1, CoordinatorId = "owner" });
        Assert.AreEqual(HttpStatusCode.BadRequest, legacy.StatusCode);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        if (name == "Segundo")
        {
            Assert.AreEqual("Ya existe un grupo de trabajo con el mismo nombre para este evento.", await response.Content.ReadAsStringAsync());
            Assert.AreEqual("Ya existe un grupo de trabajo con el mismo nombre para este evento.", await legacy.Content.ReadAsStringAsync());
        }
    }

    [DataTestMethod]
    [DataRow("A")]
    [DataRow("12345678901234567890123456789012345678901234567890")]
    public async Task RenameAcceptsExistingLengthBoundariesAndKeepsCurrentCoordinatorAndMembership(string name)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        Assert.AreEqual(HttpStatusCode.OK,
            (await fixture.Client.PutAsJsonAsync(Route, new { name, coordinatorId = "owner" })).StatusCode);
        var groups = (await fixture.Client.GetFromJsonAsync<JsonElement>("/api/workgroups/full")).EnumerateArray();
        var group = groups.Single(g => g.GetProperty("id").GetInt32() == 1);
        Assert.AreEqual(name, group.GetProperty("name").GetString());
        Assert.AreEqual("owner", group.GetProperty("coordinatorId").GetString());
        Assert.AreEqual(1, group.GetProperty("members").GetArrayLength());
    }

    [TestMethod]
    public async Task ExistingAdministratorFullPutStillRenamesAndIgnoresEventAndCoordinatorReplacement()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        Assert.AreEqual(HttpStatusCode.OK, (await fixture.Client.PutAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Id = 1, Name = "Legacy rename", Description = "Legacy description", EventId = 2, CoordinatorId = "next" })).StatusCode);
        var groups = (await fixture.Client.GetFromJsonAsync<JsonElement>("/api/workgroups/full")).EnumerateArray();
        var group = groups.Single(g => g.GetProperty("id").GetInt32() == 1);
        Assert.AreEqual("Legacy rename", group.GetProperty("name").GetString());
        Assert.AreEqual("Legacy description", group.GetProperty("description").GetString());
        Assert.AreEqual(1, group.GetProperty("eventId").GetInt32());
        Assert.AreEqual("owner", group.GetProperty("coordinatorId").GetString());
        Assert.AreEqual("member", group.GetProperty("members")[0].GetProperty("userId").GetString());
    }
}
