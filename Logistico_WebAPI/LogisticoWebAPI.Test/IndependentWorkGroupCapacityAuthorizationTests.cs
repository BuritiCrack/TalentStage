using System.Net;
using System.Net.Http.Json;

namespace LogisticoWebAPI.Test;

[TestClass]
public class IndependentWorkGroupCapacityAuthorizationTests
{
    [DataTestMethod]
    [DataRow("owner", 0)]
    [DataRow("owner", -1)]
    [DataRow("member", 0)]
    [DataRow("member", -1)]
    [DataRow("outsider", 0)]
    [DataRow("outsider", -1)]
    public async Task InvalidCapacityPreservesPersistedAdminDenial(string actor, int capacity)
    {
        await AssertInvalidCapacityAsync(actor, capacity, HttpStatusCode.Forbidden, "");
    }

    [DataTestMethod]
    [DataRow("admin", 0)]
    [DataRow("admin", -1)]
    [DataRow("superadmin", 0)]
    [DataRow("superadmin", -1)]
    public async Task AuthorizedInvalidCapacityPreservesBusinessValidation(string actor, int capacity)
    {
        await AssertInvalidCapacityAsync(actor, capacity, HttpStatusCode.BadRequest,
            "El cupo debe ser un número entero mayor que cero.");
    }

    private static async Task AssertInvalidCapacityAsync(string actor, int capacity, HttpStatusCode expectedStatus, string expectedBody)
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        async Task<string> State()
        {
            fixture.SignIn("admin");
            var state = await fixture.SnapshotAsync();
            foreach (var id in new[] { 1, 2, 3, 4 })
            {
                using var read = await fixture.Client.GetAsync($"/api/workgroups/{id}/members");
                Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
                state += await read.Content.ReadAsStringAsync();
            }
            return state;
        }
        var failures = new List<string>();
        foreach (var (method, route) in new[]
        {
            ("POST", "/api/workgroups/full"),
            ("PUT", "/api/workgroups/full"),
            ("PUT", "/api/workgroups/1/administration")
        })
        {
            var before = await State();
            fixture.SignIn(actor);
            var payload = new { id = 1, name = "Injected", eventId = 1, coordinatorId = "owner", capacity };
            using var response = method == "POST"
                ? await fixture.Client.PostAsJsonAsync(route, payload)
                : await fixture.Client.PutAsJsonAsync(route, payload);
            var body = await response.Content.ReadAsStringAsync();
            Assert.AreEqual(before, await State(), "Rejected request changed public groups, memberships or users.");
            Console.WriteLine($"{actor} capacity={capacity} {method} {route}: {(int)response.StatusCode}; unchanged public state; body={body}");
            if (response.StatusCode != expectedStatus || body != expectedBody)
                failures.Add($"{method} {route}: expected {(int)expectedStatus} body={expectedBody}; actual {(int)response.StatusCode} body={body}");
        }
        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }
}
