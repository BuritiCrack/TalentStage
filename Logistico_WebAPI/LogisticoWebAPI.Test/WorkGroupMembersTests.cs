using System.Security.Claims;
using System.Text.Json;
using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Backend.Repositories.Implementations;
using LogisticoWebAPI.Backend.UnitsOfWork.Implementations;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Test;

[TestClass]
public partial class WorkGroupMembersTests
{
    [DataTestMethod]
    [DataRow("admin")]
    [DataRow("superadmin")]
    [DataRow("owner")]
    public async Task AssignedCoordinatorAndAdministratorsCanAddAcceptedMember(string actor)
    {
        await using var fixture = await Fixture.CreateAsync();
        var before = await fixture.ReadAsync();
        var result = await fixture.Controller(actor).PostAsync(1, new() { UserId = "accepted" });
        var added = (WorkGroupPersonDTO)((OkObjectResult)result).Value!;
        Assert.AreEqual("accepted", added.UserId);
        Assert.AreEqual("accepted Person", added.FullName);
        var after = await fixture.ReadAsync();
        Assert.AreEqual(before.Members.Count + 1, after.Members.Count);
        Assert.AreEqual("accepted", after.Members.Single().UserId);
        Assert.IsFalse(after.EligibleMembers.Any(u => u.UserId == "accepted"));
        Assert.AreEqual(before.CoordinatorId, after.CoordinatorId);
        Assert.AreEqual(before.EventId, after.EventId);
    }

    [DataTestMethod]
    [DataRow("other")]
    [DataRow("ordinary")]
    [DataRow("missing")]
    [DataRow("")]
    public async Task OtherActorsCannotListCandidatesOrAddMembers(string actor)
    {
        await using var fixture = await Fixture.CreateAsync();
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        Assert.IsInstanceOfType<ForbidResult>(await fixture.Controller(actor).GetAsync(1));
        Assert.IsInstanceOfType<ForbidResult>(await fixture.Controller(actor).PostAsync(1, new() { UserId = "accepted" }));
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
    }

    [DataTestMethod]
    [DataRow("pending")]
    [DataRow("rejected")]
    [DataRow("cancelled")]
    [DataRow("other-event")]
    [DataRow("unregistered")]
    [DataRow("nonexistent")]
    [DataRow("")]
    [DataRow(" ")]
    public async Task RejectedCandidatesLeaveMembershipAndCoordinatorUnchanged(string candidate)
    {
        await using var fixture = await Fixture.CreateAsync();
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        var result = await fixture.Controller("owner").PostAsync(1, new() { UserId = candidate });
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        Assert.AreEqual("Solo se pueden agregar personas aceptadas en este evento.", ((BadRequestObjectResult)result).Value);
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
    }

    [TestMethod]
    public async Task ListingExcludesOtherEventsAndNonacceptedApplications()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = await fixture.ReadAsync();
        Assert.AreEqual("owner", result.CoordinatorId);
        Assert.AreEqual("owner Person", result.CoordinatorName);
        Assert.AreEqual(1, result.EventId);
        CollectionAssert.AreEqual(new[] { "accepted" }, result.EligibleMembers.Select(u => u.UserId).ToArray());
        Assert.AreEqual(0, result.Members.Count);
    }

    [TestMethod]
    public async Task DuplicateIsRejectedButSamePersonCanJoinAnotherGroup()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" }));
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        var duplicate = await fixture.Controller("admin").PostAsync(1, new() { UserId = "accepted" });
        Assert.IsInstanceOfType<ConflictObjectResult>(duplicate);
        Assert.AreEqual("La persona ya pertenece a este grupo.", ((ConflictObjectResult)duplicate).Value);
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("owner").PostAsync(2, new() { UserId = "accepted" }));
        var second = await fixture.ReadAsync(2);
        Assert.AreEqual(1, second.Members.Count);
        Assert.AreEqual("owner", second.CoordinatorId);
    }

    [TestMethod]
    public async Task MissingGroupDoesNotWriteToExistingGroups()
    {
        await using var fixture = await Fixture.CreateAsync();
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        Assert.IsInstanceOfType<NotFoundObjectResult>(await fixture.Controller("admin").GetAsync(999));
        Assert.IsInstanceOfType<NotFoundObjectResult>(await fixture.Controller("admin").PostAsync(999, new() { UserId = "accepted" }));
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task GenericWritesRejectEmbeddedMembersAndCoordinatorReplacement(bool update)
    {
        await using var fixture = await Fixture.CreateAsync();
        var generic = new GenericUnitOfWork<WorkGroup>(new GenericRepository<WorkGroup>(fixture.Context));
        var groups = new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context));
        var controller = new WorkGroupsController(generic, groups) { ControllerContext = Actor("other") };
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        var group = new WorkGroup
        {
            Id = update ? 1 : 0, Name = "Injected", EventId = 1, CoordinatorId = "other",
            Members = [new WorkGroupMember { UserId = "pending" }]
        };
        var result = update ? await controller.PutAsync(group) : await controller.PostAsync(group);
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        Assert.AreEqual("Utilice la ruta full para crear o editar grupos y la ruta members para agregar integrantes.", ((BadRequestObjectResult)result).Value);
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
        var listed = (OkObjectResult)await controller.GetAsync();
        Assert.AreEqual(2, ((IEnumerable<WorkGroup>)listed.Value!).Count());
    }

    [TestMethod]
    public async Task FullDtoWritesStillAllowMultipleGroupsAndPreserveMembership()
    {
        await using var fixture = await Fixture.CreateAsync();
        var generic = new GenericUnitOfWork<WorkGroup>(new GenericRepository<WorkGroup>(fixture.Context));
        var groups = new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context));
        var controller = new WorkGroupsController(generic, groups) { ControllerContext = Actor("admin") };
        var created = (OkObjectResult)await controller.PostAsync(new WorkGroupDTO
        { Name = "Third", EventId = 1, CoordinatorId = "owner" });
        var third = (WorkGroup)created.Value!;
        Assert.AreEqual(1, third.EventId);
        Assert.AreEqual("owner", third.CoordinatorId);
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("admin").PostAsync(1, new() { UserId = "accepted" }));
        Assert.IsInstanceOfType<OkObjectResult>(await controller.PutAsync(new WorkGroupDTO
        { Id = 1, Name = "Renamed", EventId = 2, CoordinatorId = "other" }));
        var result = await fixture.ReadAsync();
        Assert.AreEqual("Renamed", result.Name);
        Assert.AreEqual(1, result.EventId);
        Assert.AreEqual("owner", result.CoordinatorId);
        Assert.AreEqual("accepted", result.Members.Single().UserId);
        Assert.AreEqual(3, ((IEnumerable<WorkGroup>)((OkObjectResult)await controller.GetAsync()).Value!).Count());
    }

    private static ControllerContext Actor(string actor) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(string.IsNullOrEmpty(actor) ? [] : [
                new Claim(ClaimTypes.Name, actor + "@example.test"),
                // Database identity, not a caller-supplied role, must authorize membership.
                new Claim(ClaimTypes.Role, "Admin")], "test"))
        }
    };

    private sealed class Fixture(DataContext context) : IAsyncDisposable
    {
        public DataContext Context { get; } = context;
        public WorkGroupMembersController Controller(string actor) => new(Context) { ControllerContext = Actor(actor) };
        public async Task<WorkGroupMembersDTO> ReadAsync(int groupId = 1)
            => (WorkGroupMembersDTO)((OkObjectResult)await Controller("admin").GetAsync(groupId)).Value!;
        public ValueTask DisposeAsync() => Context.DisposeAsync();

        public static async Task<Fixture> CreateAsync()
        {
            var context = new DataContext(new DbContextOptionsBuilder<DataContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            foreach (var (id, role) in new[]
            {
                ("admin", UserType.Admin), ("superadmin", UserType.SuperAdmin), ("owner", UserType.Coordinator),
                ("other", UserType.Coordinator), ("ordinary", UserType.User), ("accepted", UserType.User),
                ("pending", UserType.User), ("rejected", UserType.User), ("cancelled", UserType.User),
                ("other-event", UserType.User), ("unregistered", UserType.User)
            })
            {
                context.Users.Add(new User
                {
                    Id = id, Email = id + "@example.test", NormalizedEmail = (id + "@example.test").ToUpperInvariant(),
                    FirstName = id, LastName = "Person", UserType = role, Document = id, Height = "170", Age = "25",
                    Experience = "test", Address = "test", Skills = "test", AccountNumber = "test", Eps = "test", PensionFund = "test"
                });
            }
            context.Events.AddRange(new Event { Id = 1, Name = "Event one", Description = "test", Place = "test", MealType = "test" },
                new Event { Id = 2, Name = "Event two", Description = "test", Place = "test", MealType = "test" });
            context.WorkGroups.AddRange(new WorkGroup { Id = 1, Name = "First", EventId = 1, CoordinatorId = "owner" },
                new WorkGroup { Id = 2, Name = "Second", EventId = 1, CoordinatorId = "owner" });
            foreach (var (userId, status) in new[] { ("accepted", ApplicationStatus.Accepted), ("pending", ApplicationStatus.Pending),
                ("rejected", ApplicationStatus.Rejected), ("cancelled", ApplicationStatus.CancelledByUser) })
                context.EventUsers.Add(new EventUser { EventId = 1, UserId = userId, Status = status });
            context.EventUsers.Add(new EventUser { EventId = 2, UserId = "other-event", Status = ApplicationStatus.Accepted });
            await context.SaveChangesAsync();
            return new Fixture(context);
        }
    }
}
