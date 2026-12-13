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
        await app.StopAsync();
    }
}
