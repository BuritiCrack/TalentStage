using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LogisticoWebAPI.Shared.DTOs;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupEventEndTests
{
    private const string Ended = "El evento ya terminó. No se pueden modificar los integrantes del grupo.";
    // Colombia 2030-06-02 00:30 is UTC 05:30, including a different UTC calendar date before midnight.
    private static readonly DateTime EndDate = new(2030, 6, 2, 0, 30, 0);
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [DataTestMethod]
    [DataRow("admin", "single")]
    [DataRow("admin", "batch")]
    [DataRow("admin", "remove")]
    [DataRow("superadmin", "single")]
    [DataRow("superadmin", "batch")]
    [DataRow("superadmin", "remove")]
    [DataRow("owner", "single")]
    [DataRow("owner", "batch")]
    [DataRow("owner", "remove")]
    public async Task EveryAuthorizedActorAndRouteRejectsAtAndAfterColombianEnd(string actor, string route)
    {
        var clock = new Clock(new DateTimeOffset(2030, 6, 2, 5, 30, 0, TimeSpan.Zero));
        // Kind is incidental: this stored value is still Colombian wall time, not UTC.
        await using var fixture = await AdministrationFixture.CreateAsync(clock, DateTime.SpecifyKind(EndDate, DateTimeKind.Utc));
        fixture.SignIn(actor);
        foreach (var delta in new[] { 0, 1 })
        {
            clock.Now = new DateTimeOffset(2030, 6, 2, 5, 30, 0, TimeSpan.Zero).AddTicks(delta);
            var before = await fixture.SnapshotAsync();
            using var rejected = await MutateAsync(fixture, route);
            Assert.AreEqual(HttpStatusCode.Conflict, rejected.StatusCode);
            Assert.AreEqual(Ended, await rejected.Content.ReadAsStringAsync());
            Assert.AreEqual(before, await fixture.SnapshotAsync(), "Groups, members and users must be unchanged.");
            using var read = await fixture.Client.GetAsync("/api/workgroups/1/members");
            Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
            var json = await read.Content.ReadFromJsonAsync<JsonElement>();
            Assert.IsTrue(json.GetProperty("isReadOnly").GetBoolean());
            Assert.AreEqual(1, json.GetProperty("members").GetArrayLength());
            Assert.AreEqual(0, json.GetProperty("eligibleMembers").GetArrayLength());
            Assert.AreEqual(EndDate, json.GetProperty("eventEndDate").GetDateTime());
        }
    }

    [DataTestMethod]
    [DataRow("single")]
    [DataRow("batch")]
    [DataRow("remove")]
    public async Task ActiveReadCannotAuthorizeMutationAtCutoff(string route)
    {
        var clock = new Clock(new DateTimeOffset(2030, 6, 2, 5, 30, 0, TimeSpan.Zero).AddTicks(-1));
        await using var fixture = await AdministrationFixture.CreateAsync(clock, EndDate);
        fixture.SignIn("owner");
        var group = await fixture.Client.GetFromJsonAsync<JsonElement>("/api/workgroups/1/members");
        Assert.IsFalse(group.GetProperty("isReadOnly").GetBoolean());
        Assert.IsTrue(group.GetProperty("eligibleMembers").GetArrayLength() > 0);
        clock.Now = clock.Now.AddTicks(1);
        var before = await fixture.SnapshotAsync();
        using var rejected = await MutateAsync(fixture, route);
        Assert.AreEqual(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.AreEqual(Ended, await rejected.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("single")]
    [DataRow("batch")]
    [DataRow("remove")]
    public async Task JustBeforeEndPreservesWritesAndWrongCoordinatorRemainsForbidden(string route)
    {
        var clock = new Clock(new DateTimeOffset(2030, 6, 2, 5, 30, 0, TimeSpan.Zero).AddTicks(-1));
        await using var fixture = await AdministrationFixture.CreateAsync(clock, EndDate);
        fixture.SignIn("next");
        var before = await fixture.SnapshotAsync();
        using var forbidden = await MutateAsync(fixture, route);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.AreEqual("", await forbidden.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        fixture.SignIn("owner");
        using var success = await MutateAsync(fixture, route);
        Assert.AreEqual(route == "remove" ? HttpStatusCode.NoContent : HttpStatusCode.OK, success.StatusCode);
        var group = (await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>("/api/workgroups/1/members"))!;
        Assert.AreEqual(route == "remove" ? 0 : 2, group.Members.Count);
        clock.Now = clock.Now.AddTicks(1);
        fixture.SignIn("next");
        before = await fixture.SnapshotAsync();
        using var stillForbidden = await MutateAsync(fixture, route);
        Assert.AreEqual(HttpStatusCode.Forbidden, stillForbidden.StatusCode);
        Assert.AreEqual("", await stillForbidden.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [DataTestMethod]
    [DataRow("single")]
    [DataRow("batch")]
    [DataRow("remove")]
    public async Task MissingEventFailsClosedWithoutChangingPublicState(string route)
    {
        await using var fixture = await AdministrationFixture.CreateAsync(missingEvent: true);
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        using var rejected = await MutateAsync(fixture, route);
        Assert.AreEqual(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.AreEqual("No se encontró el evento. No se pueden modificar los integrantes del grupo.", await rejected.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await fixture.SnapshotAsync());
        var read = await fixture.Client.GetFromJsonAsync<WorkGroupMembersDTO>("/api/workgroups/1/members");
        Assert.IsTrue(read!.IsReadOnly);
        Assert.IsNull(read.EventEndDate);
        Assert.AreEqual(1, read.Members.Count);
    }

    private static Task<HttpResponseMessage> MutateAsync(AdministrationFixture fixture, string route)
        => route switch
        {
            "single" => fixture.Client.PostAsJsonAsync("/api/workgroups/1/members", new { userId = "next" }),
            "batch" => fixture.Client.PostAsJsonAsync("/api/workgroups/1/members/batch", new { userIds = new[] { "next" } }),
            _ => fixture.Client.DeleteAsync("/api/workgroups/1/members/member")
        };
}
