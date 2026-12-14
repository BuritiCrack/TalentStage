using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LogisticoWebAPI.Shared.DTOs;

namespace LogisticoWebAPI.Test;

[TestClass]
public class CoordinatorWorkGroupIsolationTests
{
    [DataTestMethod]
    [DataRow("owner", false)]
    [DataRow("busy", false)]
    [DataRow("member", false)]
    [DataRow("missing", false)]
    [DataRow("", false)]
    [DataRow("owner", true)]
    [DataRow("busy", true)]
    [DataRow("member", true)]
    [DataRow("missing", true)]
    [DataRow("", true)]
    public async Task DirectGroupCreationAndInheritedDeletionRejectNonAdministratorsWithoutChanges(string actor, bool deletion)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        fixture.SignIn(actor);
        var response = deletion ? await fixture.Client.DeleteAsync("/api/workgroups/1")
            : await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
                new WorkGroupDTO { Name = "Injected", EventId = 1, CoordinatorId = "next" });
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual("", await response.Content.ReadAsStringAsync());
        fixture.SignIn("admin");
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("admin")]
    [DataRow("superadmin")]
    public async Task AdministratorsRetainFullCreationAndDirectDeletion(string actor)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn(actor);
        var before = await fixture.SnapshotAsync();
        var create = await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Name = "Nueva área", EventId = 1, CoordinatorId = "next", Capacity = 10 });
        Assert.AreEqual(HttpStatusCode.OK, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();
        Assert.AreEqual("Nueva área", created.GetProperty("name").GetString());
        var delete = await fixture.Client.DeleteAsync($"/api/workgroups/{id}");
        Assert.AreEqual(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.AreEqual("", await delete.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task AnonymousDirectWritesRequireAuthentication()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await fixture.Client.DeleteAsync("/api/workgroups/1")).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await fixture.Client.PostAsJsonAsync("/api/workgroups/full",
            new WorkGroupDTO { Name = "Injected", EventId = 1, CoordinatorId = "next" })).StatusCode);
    }
}
