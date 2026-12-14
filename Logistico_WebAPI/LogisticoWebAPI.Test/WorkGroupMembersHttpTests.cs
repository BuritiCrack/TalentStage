using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Repositories.Implementations;
using LogisticoWebAPI.Backend.Repositories.Interfaces;
using LogisticoWebAPI.Backend.UnitsOfWork.Implementations;
using LogisticoWebAPI.Backend.UnitsOfWork.Interfaces;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LogisticoWebAPI.Test;

public partial class WorkGroupMembersTests
{
    [DataTestMethod]
    [DataRow("GET")]
    [DataRow("POST")]
    [DataRow("batch")]
    [DataRow("GET-member")]
    [DataRow("POST-member")]
    [DataRow("batch-member")]
    public async Task AssignedPersonIsExcludedAndRejectedWithoutPartialWrites(string operation)
    {
        await using var fixture = await Fixture.CreateAsync();
        // The accepted owner coordinates ONLY group 1; another assignment would mask the defect.
        (await fixture.Context.WorkGroups.FindAsync(2))!.CoordinatorId = "other";
        fixture.Context.EventUsers.Add(new LogisticoWebAPI.Shared.Entities.EventUser
        {
            EventId = 1, UserId = "owner", Status = LogisticoWebAPI.Shared.Enums.ApplicationStatus.Accepted
        });
        var candidate = operation.EndsWith("-member") ? "accepted" : "owner";
        if (candidate == "accepted")
        {
            fixture.Context.WorkGroupMembers.Add(new LogisticoWebAPI.Shared.Entities.WorkGroupMember
                { WorkGroupId = 2, UserId = "accepted" });
            fixture.Context.EventUsers.Add(new LogisticoWebAPI.Shared.Entities.EventUser
                { EventId = 1, UserId = "unregistered", Status = LogisticoWebAPI.Shared.Enums.ApplicationStatus.Accepted });
            operation = operation.Replace("-member", "");
        }
        await fixture.Context.SaveChangesAsync();

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(fixture.Context);
        builder.Services.AddControllers().AddApplicationPart(typeof(WorkGroupMembersController).Assembly);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = "workgroup-test",
                ValidateAudience = true, ValidAudience = "workgroup-test",
                ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = key
            };
        });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var token = new JwtSecurityToken("workgroup-test", "workgroup-test",
            [new Claim(ClaimTypes.Name, "admin@example.test")], expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        const string route = "/api/workgroups/1/members";

        async Task<WorkGroupMembersDTO> ReadGroupAsync(int id)
        {
            using var response = await client.GetAsync($"/api/workgroups/{id}/members");
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<WorkGroupMembersDTO>())!;
        }
        async Task<string> SnapshotAsync()
            => JsonSerializer.Serialize(new[] { await ReadGroupAsync(1), await ReadGroupAsync(2) });

        var group = await ReadGroupAsync(1);
        Assert.AreEqual("owner", group.CoordinatorId);
        Assert.AreEqual("other", (await ReadGroupAsync(2)).CoordinatorId);
        Assert.AreEqual(0, group.Members.Count);
        if (candidate != "accepted") Assert.IsTrue(group.EligibleMembers.Any(p => p.UserId == "accepted"));
        var before = await SnapshotAsync();
        if (operation == "GET")
        {
            CollectionAssert.AreEqual(candidate == "accepted" ? new[] { "unregistered" } : new[] { "accepted" },
                group.EligibleMembers.Select(p => p.UserId).ToArray());
        }
        else
        {
            using var rejected = operation == "POST"
                ? await client.PostAsJsonAsync(route, new { userId = candidate })
                : await client.PostAsJsonAsync(route + "/batch", new { userIds = new[] { candidate == "accepted" ? "unregistered" : "accepted", candidate } });
            Assert.AreEqual(operation == "POST" ? HttpStatusCode.BadRequest : HttpStatusCode.Conflict, rejected.StatusCode);
            Assert.AreEqual(operation == "POST"
                ? "Solo se pueden agregar personas aceptadas en este evento."
                : "Una o más personas ya no son elegibles para este grupo.", await rejected.Content.ReadAsStringAsync());
        }
        Assert.AreEqual(before, await SnapshotAsync());
        await app.StopAsync();
    }

    [TestMethod]
    public async Task HttpEndpointsEnforceJwtOwnershipEligibilityAndRejectGraphs()
    {
        await using var fixture = await Fixture.CreateAsync();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(fixture.Context);
        builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        builder.Services.AddScoped(typeof(IGenericUnitOfWork<>), typeof(GenericUnitOfWork<>));
        builder.Services.AddScoped<IWorkGroupsRepository, WorkGroupsRepository>();
        builder.Services.AddScoped<IWorkGroupsUnitOfWork, WorkGroupsUnitOfWork>();
        builder.Services.AddControllers().AddApplicationPart(typeof(WorkGroupsController).Assembly);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = "workgroup-test",
                ValidateAudience = true, ValidAudience = "workgroup-test",
                ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = key
            };
        });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string route = "/api/workgroups/1/members";
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());

        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync(route)).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(route, new { userId = "accepted" })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-token");
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(route, new { userId = "accepted" })).StatusCode);

        void SignIn(string actor)
        {
            // Even a signed Admin role claim cannot replace database ownership/role checks.
            var token = new JwtSecurityToken("workgroup-test", "workgroup-test", [
                new Claim(ClaimTypes.Name, actor + "@example.test"), new Claim(ClaimTypes.Role, "Admin")],
                expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        }
        foreach (var actor in new[] { "ordinary", "other" })
        {
            SignIn(actor);
            Assert.AreEqual(HttpStatusCode.Forbidden, (await client.GetAsync(route)).StatusCode);
            Assert.AreEqual(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(route, new { userId = "accepted" })).StatusCode);
        }
        SignIn("owner");
        foreach (var candidate in new[] { "pending", "rejected", "other-event", "unregistered" })
        {
            var rejected = await client.PostAsJsonAsync(route, new { userId = candidate });
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.AreEqual("Solo se pueden agregar personas aceptadas en este evento.", await rejected.Content.ReadAsStringAsync());
        }
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
        var invalid = await client.PostAsJsonAsync(route, new { userId = "" });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        var invalidBody = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.IsTrue(invalidBody.GetProperty("errors").TryGetProperty("UserId", out _));
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put })
        {
            using var request = new HttpRequestMessage(method, "/api/workgroups")
            {
                Content = JsonContent.Create(new { id = method == HttpMethod.Put ? 1 : 0,
                    name = "Injected", coordinatorId = "other", eventId = 1,
                    members = new[] { new { userId = "pending" } } })
            };
            var rejected = await client.SendAsync(request);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.AreEqual("Utilice la ruta full para crear o editar grupos y la ruta members para agregar integrantes.",
                await rejected.Content.ReadAsStringAsync());
        }
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
        var success = await client.PostAsJsonAsync(route, new { userId = "accepted", eventId = 2, coordinatorId = "other" });
        Assert.AreEqual(HttpStatusCode.OK, success.StatusCode);
        var added = await success.Content.ReadFromJsonAsync<WorkGroupPersonDTO>();
        Assert.AreEqual("accepted", added!.UserId);
        Assert.AreEqual(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(route, new { userId = "accepted" })).StatusCode);
        var read = await client.GetAsync(route);
        Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
        var state = await read.Content.ReadFromJsonAsync<WorkGroupMembersDTO>();
        Assert.AreEqual(1, state!.Members.Count);
        Assert.AreEqual("owner", state.CoordinatorId);
        Assert.AreEqual(1, state.EventId);
        Assert.AreEqual(0, state.EligibleMembers.Count);
        var json = await read.Content.ReadAsStringAsync();
        foreach (var privateField in new[] { "passwordHash", "securityStamp", "accountNumber", "email", "document" })
            Assert.IsFalse(json.Contains(privateField, StringComparison.OrdinalIgnoreCase), privateField);
        // Additive routes must pass through JWT authentication and database actor guards too.
        before = await PublicStateAsync(fixture);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.AreEqual(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(route + "/batch", new { userIds = new[] { "accepted" } })).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.DeleteAsync(route + "/accepted")).StatusCode);
        SignIn("other");
        Assert.AreEqual(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync(route + "/batch", new { userIds = new[] { "accepted" } })).StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await client.DeleteAsync(route + "/accepted")).StatusCode);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        SignIn("owner");
        var emptyBatch = await client.PostAsJsonAsync(route + "/batch", new { userIds = Array.Empty<string>() });
        Assert.AreEqual(HttpStatusCode.BadRequest, emptyBatch.StatusCode);
        Assert.IsTrue((await emptyBatch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("UserIds", out _));
        var conflictBatch = await client.PostAsJsonAsync(route + "/batch", new { userIds = new[] { "accepted", "pending" } });
        Assert.AreEqual(HttpStatusCode.Conflict, conflictBatch.StatusCode);
        Assert.AreEqual("Una o más personas ya no son elegibles para este grupo.", await conflictBatch.Content.ReadAsStringAsync());
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        var removed = await client.DeleteAsync(route + "/accepted");
        Assert.AreEqual(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.AreEqual(string.Empty, await removed.Content.ReadAsStringAsync());
        Assert.AreEqual(0, (await fixture.ReadAsync()).Members.Count);
        var batch = await client.PostAsJsonAsync(route + "/batch", new { userIds = new[] { "accepted" } });
        Assert.AreEqual(HttpStatusCode.OK, batch.StatusCode);
        Assert.AreEqual("accepted", (await batch.Content.ReadFromJsonAsync<List<WorkGroupPersonDTO>>())!.Single().UserId);
        Assert.AreEqual("accepted Person", (await fixture.ReadAsync()).Members.Single().FullName);
        await app.StopAsync();
    }
}
