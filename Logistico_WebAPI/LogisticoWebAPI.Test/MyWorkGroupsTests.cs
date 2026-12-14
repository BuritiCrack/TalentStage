using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Backend.Repositories.Implementations;
using LogisticoWebAPI.Backend.Repositories.Interfaces;
using LogisticoWebAPI.Backend.UnitsOfWork.Implementations;
using LogisticoWebAPI.Backend.UnitsOfWork.Interfaces;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LogisticoWebAPI.Test;

[TestClass]
public class MyWorkGroupsTests
{
    [TestMethod]
    public async Task OwnReadUsesTokenEmailAndReturnsEveryMembershipOrCoordinatedGroupWithoutPrivateData()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        fixture.SignIn("member");
        var response = await fixture.Client.GetAsync("/api/myworkgroups?userId=outsider");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var groups = (await response.Content.ReadFromJsonAsync<List<MyWorkGroupDTO>>())!;
        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, groups.Select(g => g.Id).ToArray());
        Assert.IsTrue(groups.All(g => !g.CanManageMembers));
        var first = groups.Single(g => g.Id == 1);
        Assert.AreEqual("Primero", first.Name);
        Assert.AreEqual(1, first.EventId);
        Assert.AreEqual("Evento uno", first.EventName);
        Assert.AreEqual("owner Persona", first.CoordinatorName);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        foreach (var group in json.RootElement.EnumerateArray())
            CollectionAssert.AreEquivalent(new[] { "id", "name", "eventId", "eventName", "coordinatorName", "canManageMembers" },
                group.EnumerateObject().Select(p => p.Name).ToArray());
        var filtered = await fixture.Client.GetFromJsonAsync<List<MyWorkGroupDTO>>("/api/myworkgroups?eventId=1");
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, filtered!.Select(g => g.Id).ToArray());
        fixture.SignIn("owner");
        var coordinated = await fixture.Client.GetFromJsonAsync<List<MyWorkGroupDTO>>("/api/myworkgroups");
        Assert.IsNotNull(coordinated);
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, coordinated.Select(g => g.Id).ToArray());
        Assert.IsTrue(coordinated.All(g => g.CanManageMembers));
        var otherEvent = await fixture.Client.GetFromJsonAsync<List<MyWorkGroupDTO>>("/api/myworkgroups?eventId=2");
        Assert.AreEqual(0, otherEvent!.Count);
        fixture.SignIn("busy");
        var laterGroup = await fixture.Client.GetFromJsonAsync<List<MyWorkGroupDTO>>("/api/myworkgroups?eventId=1");
        CollectionAssert.AreEqual(new[] { 4 }, laterGroup!.Select(g => g.Id).ToArray());
    }

    [TestMethod]
    public async Task OwnReadRequiresPersistedAuthenticatedActorAndSupportsEmptyMembership()
    {
        await using var fixture = await AdministrationFixture.CreateAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync("/api/myworkgroups")).StatusCode);
        foreach (var actor in new[] { "missing", "" })
        {
            fixture.SignIn(actor);
            Assert.AreEqual(HttpStatusCode.Forbidden, (await fixture.Client.GetAsync("/api/myworkgroups")).StatusCode);
        }
        fixture.SignIn("outsider");
        var response = await fixture.Client.GetAsync("/api/myworkgroups");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("[]", await response.Content.ReadAsStringAsync());
    }
}

// Standalone local HTTP fixture: no application Program, seed service, live DB or new packages.
internal sealed class AdministrationFixture : IAsyncDisposable
{
    private readonly DataContext context;
    private readonly WebApplication app;
    private readonly SymmetricSecurityKey key;
    public HttpClient Client { get; }

    private AdministrationFixture(DataContext context, WebApplication app, SymmetricSecurityKey key)
    {
        this.context = context;
        this.app = app;
        this.key = key;
        Client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    }

    public void SignIn(string actor)
    {
        // Deliberately misleading signed claims: only persisted Name/email identity is authoritative.
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "admin"), new(ClaimTypes.Role, "Admin") };
        if (actor.Length > 0) claims.Add(new(ClaimTypes.Name, actor + "@example.test"));
        var token = new JwtSecurityToken("administration-test", "administration-test", claims,
            expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new(key, SecurityAlgorithms.HmacSha256));
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }

    public async Task<string> SnapshotAsync()
    {
        // Read all three affected resources through existing public controller/HTTP interfaces.
        var groups = await Client.GetAsync("/api/workgroups/full");
        Assert.AreEqual(HttpStatusCode.OK, groups.StatusCode);
        return await groups.Content.ReadAsStringAsync() + await UsersSnapshotAsync();
    }

    public async Task<string> UsersSnapshotAsync()
    {
        // This public account action only needs the repository's context-backed read; Identity writers are not used.
        var accounts = new AccountsController(new UsersUnitOfWork(new UsersRepository(context, null!, null!, null!)),
            null!, null!, null!, null!);
        var users = (OkObjectResult)await accounts.GetAllUsersAsync();
        return JsonSerializer.Serialize(users.Value);
    }

    public static async Task<AdministrationFixture> CreateAsync(TimeProvider? clock = null, DateTime? endDate = null, bool missingEvent = false, Action<DataContext>? seed = null)
    {
        var context = new DataContext(new DbContextOptionsBuilder<DataContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        foreach (var (id, role) in new[]
        {
            ("admin", UserType.Admin), ("superadmin", UserType.SuperAdmin), ("owner", UserType.Coordinator),
            ("next", UserType.Coordinator), ("busy", UserType.Coordinator), ("cross", UserType.Coordinator),
            ("pending", UserType.Coordinator), ("rejected", UserType.Coordinator), ("cancelled", UserType.Coordinator),
            ("wrong-event", UserType.Coordinator), ("unregistered", UserType.Coordinator),
            ("member", UserType.User), ("outsider", UserType.User)
        })
            context.Users.Add(new User
            {
                Id = id, Email = id + "@example.test", NormalizedEmail = (id + "@example.test").ToUpperInvariant(),
                FirstName = id, LastName = "Persona", UserType = role, Document = id, Height = "170", Age = "25",
                Experience = "test", Address = "private address", Skills = "test", AccountNumber = "private bank",
                Eps = "private", PensionFund = "private", PasswordHash = "private hash", SecurityStamp = "private stamp"
            });
        context.Events.AddRange(new Event { Id = 1, EndDate = endDate ?? new DateTime(2099, 1, 1), Name = "Evento uno", Description = "test", Place = "test", MealType = "test" },
            new Event { Id = 2, EndDate = new DateTime(2099, 1, 1), Name = "Evento dos", Description = "test", Place = "test", MealType = "test" });
        context.WorkGroups.AddRange(
            new WorkGroup { Id = 1, Name = "Primero", Description = "Conservar descripción", EventId = missingEvent ? 999 : 1, CoordinatorId = "owner" },
            new WorkGroup { Id = 2, Name = "Segundo", EventId = 1, CoordinatorId = "owner" },
            new WorkGroup { Id = 3, Name = "Otro evento", EventId = 2, CoordinatorId = "cross" },
            new WorkGroup { Id = 4, Name = "Ocupado", EventId = 1, CoordinatorId = "busy" });
        foreach (var id in new[] { 1, 2, 3 })
            context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = id, UserId = "member" });
        // Historical membership must not expose another coordinator's group to a persisted Coordinator.
        context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = 3, UserId = "owner" });
        foreach (var (id, status) in new[] { ("owner", ApplicationStatus.Accepted), ("next", ApplicationStatus.Accepted),
            ("busy", ApplicationStatus.Accepted), ("cross", ApplicationStatus.Accepted), ("member", ApplicationStatus.Accepted),
            ("pending", ApplicationStatus.Pending), ("rejected", ApplicationStatus.Rejected), ("cancelled", ApplicationStatus.CancelledByUser) })
            context.EventUsers.Add(new EventUser { EventId = 1, UserId = id, Status = status });
        context.EventUsers.Add(new EventUser { EventId = 2, UserId = "wrong-event", Status = ApplicationStatus.Accepted });
        seed?.Invoke(context);
        await context.SaveChangesAsync();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(context);
        builder.Services.AddSingleton<TimeProvider>(clock ?? TimeProvider.System);
        builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        builder.Services.AddScoped(typeof(IGenericUnitOfWork<>), typeof(GenericUnitOfWork<>));
        builder.Services.AddScoped<IWorkGroupsRepository, WorkGroupsRepository>();
        builder.Services.AddScoped<IWorkGroupsUnitOfWork, WorkGroupsUnitOfWork>();
        builder.Services.AddControllers().AddApplicationPart(typeof(WorkGroupsController).Assembly)
            .AddJsonOptions(options => options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = "administration-test", ValidateAudience = true,
                ValidAudience = "administration-test", ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = key
            });
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new(context, app, key);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
        await context.DisposeAsync();
    }
}
