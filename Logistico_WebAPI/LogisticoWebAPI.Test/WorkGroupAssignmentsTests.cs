using System.Net;
using System.Text.Json;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupAssignmentsTests
{
    private const string Url = "/api/events/1/workgroups/unassigned";

    [TestMethod]
    public async Task OnlyPersistedAdministratorsCanReadIncludingBeforeEventLookup()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync(Url)).StatusCode);
        foreach (var actor in new[] { "owner", "member", "missing" })
        {
            fixture.SignIn(actor);
            foreach (var url in new[] { Url, "/api/events/999/workgroups/unassigned" })
                Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.GetAsync(url)).StatusCode);
        }
        foreach (var actor in new[] { "admin", "superadmin" })
        {
            fixture.SignIn(actor);
            var before = await fixture.SnapshotAsync();
            var response = await fixture.Client.GetAsync(Url);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            AssertSummary(json.RootElement, 5, 3, new[] { "cross Persona", "next Persona" });
            var missing = await fixture.Client.GetAsync("/api/events/999/workgroups/unassigned");
            Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.AreEqual("Evento no encontrado.", await missing.Content.ReadAsStringAsync());
            Assert.AreEqual(before, await fixture.SnapshotAsync());
        }
    }

    [TestMethod]
    public async Task HistoricalDuplicatesBothRolesOtherEventsAndEndedEventsRemainReadOnly()
    {
        await using var fixture = await AdministrationFixture.CreateAsync(endDate: new DateTime(2000, 1, 1), seed: context =>
        {
            context.EventUsers.Add(new EventUser { EventId = 1, UserId = "member", Status = ApplicationStatus.Accepted });
            context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = 1, UserId = "owner" });
        });
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.GetAsync(Url);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        AssertSummary(json.RootElement, 5, 3, new[] { "cross Persona", "next Persona" });
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task UnassignedAcceptedUsersRetainTheirPersistedRole()
    {
        await using var fixture = await AdministrationFixture.CreateAsync(seed: context => context.EventUsers.Add(
            new EventUser { EventId = 1, UserId = "outsider", Status = ApplicationStatus.Accepted }));
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.GetAsync(Url);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        AssertSummary(json.RootElement, 6, 3, new[] { "cross Persona", "next Persona", "outsider Persona" });
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    [TestMethod]
    public async Task EmptyEventReturnsZeroCountsAndEmptyList()
    {
        await using var fixture = await AdministrationFixture.CreateAsync(seed: context => context.Events.Add(new Event
        { Id = 3, Name = "Vacío", Description = "test", Place = "test", MealType = "test" }));
        fixture.SignIn("admin");
        var before = await fixture.SnapshotAsync();
        var response = await fixture.Client.GetAsync("/api/events/3/workgroups/unassigned");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        AssertSummary(json.RootElement, 0, 0, []);
        Assert.AreEqual(before, await fixture.SnapshotAsync());
    }

    private static void AssertSummary(JsonElement root, int total, int assigned, string[] names)
    {
        CollectionAssert.AreEquivalent(new[] { "totalAccepted", "assigned", "unassigned", "people" },
            root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.AreEqual(total, root.GetProperty("totalAccepted").GetInt32());
        Assert.AreEqual(assigned, root.GetProperty("assigned").GetInt32());
        Assert.AreEqual(total - assigned, root.GetProperty("unassigned").GetInt32());
        var people = root.GetProperty("people").EnumerateArray().ToArray();
        Assert.AreEqual(total - assigned, people.Length);
        CollectionAssert.AreEqual(names, people.Select(p => p.GetProperty("fullName").GetString()).ToArray());
        foreach (var person in people)
        {
            CollectionAssert.AreEquivalent(new[] { "fullName", "userType" }, person.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.AreEqual((int)(person.GetProperty("fullName").GetString() == "outsider Persona" ? UserType.User : UserType.Coordinator),
                person.GetProperty("userType").GetInt32());
        }
    }
}
