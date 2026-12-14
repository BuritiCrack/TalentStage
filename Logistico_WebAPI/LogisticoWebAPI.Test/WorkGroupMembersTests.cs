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
    public async Task DuplicateIsRejectedAndSameEventAssignmentIsExclusive()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" }));
        var before = JsonSerializer.Serialize(await fixture.ReadAsync());
        var duplicate = await fixture.Controller("admin").PostAsync(1, new() { UserId = "accepted" });
        Assert.IsInstanceOfType<ConflictObjectResult>(duplicate);
        Assert.AreEqual("La persona ya pertenece a este grupo.", ((ConflictObjectResult)duplicate).Value);
        Assert.AreEqual(before, JsonSerializer.Serialize(await fixture.ReadAsync()));
        var state = await PublicStateAsync(fixture);
        Assert.IsFalse((await fixture.ReadAsync(2)).EligibleMembers.Any(p => p.UserId == "accepted"));
        var rejected = await fixture.Controller("owner").PostAsync(2, new() { UserId = "accepted" });
        Assert.IsInstanceOfType<BadRequestObjectResult>(rejected);
        Assert.AreEqual("Solo se pueden agregar personas aceptadas en este evento.", ((BadRequestObjectResult)rejected).Value);
        Assert.AreEqual(state, await PublicStateAsync(fixture));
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
    public async Task FullDtoWritesAllowOtherEventsAndPreserveMembership()
    {
        await using var fixture = await Fixture.CreateAsync();
        var generic = new GenericUnitOfWork<WorkGroup>(new GenericRepository<WorkGroup>(fixture.Context));
        var groups = new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context));
        var controller = new WorkGroupsController(generic, groups) { ControllerContext = Actor("admin") };
        var created = (OkObjectResult)await controller.PostAsync(new WorkGroupDTO
        { Name = "Third", EventId = 2, CoordinatorId = "owner", Capacity = 10 });
        var third = (WorkGroup)created.Value!;
        Assert.AreEqual(2, third.EventId);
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

    [TestMethod]
    public async Task EligibilityExcludesOnlyOtherCoordinatorsInTheSameEvent()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedCoordinatorCandidatesAsync(fixture);
        var group = await fixture.ReadAsync();
        CollectionAssert.AreEqual(new[] { "accepted", "other-event" },
            group.EligibleMembers.Select(p => p.UserId).ToArray());
        Assert.AreEqual("owner", group.CoordinatorId);
        Assert.AreEqual(0, group.Members.Count);
    }

    [TestMethod]
    public async Task LegacySingleWriteRechecksSameEventCoordinatorAfterListing()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.IsTrue((await fixture.ReadAsync()).EligibleMembers.Any(p => p.UserId == "accepted"));
        fixture.Context.WorkGroups.Add(new WorkGroup
            { Id = 3, Name = "Concurrent assignment", EventId = 1, CoordinatorId = "accepted" });
        await fixture.Context.SaveChangesAsync();
        var before = await PublicStateAsync(fixture);
        var result = await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" });
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        Assert.AreEqual("Solo se pueden agregar personas aceptadas en este evento.", ((BadRequestObjectResult)result).Value);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [TestMethod]
    public async Task LegacySingleWriteAllowsCoordinatorOfAnotherEvent()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedCoordinatorCandidatesAsync(fixture);
        var result = await fixture.Controller("owner").PostAsync(1, new() { UserId = "other-event" });
        Assert.IsInstanceOfType<OkObjectResult>(result);
        Assert.AreEqual("other-event", ((WorkGroupPersonDTO)((OkObjectResult)result).Value!).UserId);
        CollectionAssert.AreEqual(new[] { "other-event" }, (await fixture.ReadAsync()).Members.Select(p => p.UserId).ToArray());
        Assert.AreEqual("other-event", (await fixture.ReadAsync(4)).CoordinatorId);
    }

    [DataTestMethod]
    [DataRow("admin")]
    [DataRow("superadmin")]
    [DataRow("owner")]
    public async Task BatchRejectsMixedSelectionWithOtherSameEventMembership(string actor)
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedCoordinatorCandidatesAsync(fixture);
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("owner").PostAsync(2, new() { UserId = "accepted" }));
        var before = await PublicStateAsync(fixture);
        var result = await fixture.Controller(actor).PostBatchAsync(1, new() { UserIds = ["other-event", "accepted"] });
        Assert.IsInstanceOfType<ConflictObjectResult>(result);
        Assert.AreEqual("Una o más personas ya no son elegibles para este grupo.", ((ConflictObjectResult)result).Value);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        CollectionAssert.AreEqual(new[] { "accepted" }, (await fixture.ReadAsync(2)).Members.Select(p => p.UserId).ToArray());
        Assert.AreEqual("owner", (await fixture.ReadAsync()).CoordinatorId);
        Assert.AreEqual("other-event", (await fixture.ReadAsync(4)).CoordinatorId);
    }

    [DataTestMethod]
    [DataRow("other")]
    [DataRow("pending")]
    [DataRow("rejected")]
    [DataRow("cancelled")]
    [DataRow("unregistered")]
    [DataRow("nonexistent")]
    [DataRow(" ")]
    public async Task BatchConflictAddsNobodyEvenWhenFirstCandidateIsEligible(string staleCandidate)
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedCoordinatorCandidatesAsync(fixture);
        var before = await PublicStateAsync(fixture);
        var result = await fixture.Controller("owner").PostBatchAsync(1, new() { UserIds = ["accepted", staleCandidate] });
        Assert.IsInstanceOfType<ConflictObjectResult>(result);
        Assert.AreEqual("Una o más personas ya no son elegibles para este grupo.", ((ConflictObjectResult)result).Value);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [TestMethod]
    public async Task BatchCannotUseAcceptanceFromAnotherEvent()
    {
        await using var fixture = await Fixture.CreateAsync();
        var before = await PublicStateAsync(fixture);
        var result = await fixture.Controller("owner").PostBatchAsync(1,
            new() { UserIds = ["accepted", "other-event"] });
        Assert.IsInstanceOfType<ConflictObjectResult>(result);
        Assert.AreEqual("Una o más personas ya no son elegibles para este grupo.", ((ConflictObjectResult)result).Value);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [TestMethod]
    public async Task BatchRechecksPreviouslyEligibleSelectionAndRejectsExistingMembershipAtomically()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedCoordinatorCandidatesAsync(fixture);
        Assert.IsTrue((await fixture.ReadAsync()).EligibleMembers.Any(p => p.UserId == "accepted"));
        fixture.Context.WorkGroups.Add(new WorkGroup
            { Id = 5, Name = "New assignment", EventId = 1, CoordinatorId = "accepted" });
        await fixture.Context.SaveChangesAsync();
        var before = await PublicStateAsync(fixture);
        Assert.IsInstanceOfType<ConflictObjectResult>(await fixture.Controller("admin").PostBatchAsync(1,
            new() { UserIds = ["other-event", "accepted"] }));
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("admin").PostAsync(1, new() { UserId = "other-event" }));
        before = await PublicStateAsync(fixture);
        Assert.IsInstanceOfType<ConflictObjectResult>(await fixture.Controller("admin").PostBatchAsync(1,
            new() { UserIds = ["accepted", "other-event"] }));
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [DataTestMethod]
    [DataRow("other")]
    [DataRow("ordinary")]
    [DataRow("missing")]
    [DataRow("")]
    public async Task BatchAndRemovalUsePersistedActorAndAssignedCoordinatorGuards(string actor)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" });
        var before = await PublicStateAsync(fixture);
        Assert.IsInstanceOfType<ForbidResult>(await fixture.Controller(actor).PostBatchAsync(2, new() { UserIds = ["accepted"] }));
        Assert.IsInstanceOfType<ForbidResult>(await fixture.Controller(actor).DeleteAsync(1, "accepted"));
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [DataTestMethod]
    [DataRow("admin")]
    [DataRow("superadmin")]
    [DataRow("owner")]
    public async Task RemovalOnlyDeletesLinkAndPersonCanBeAddedToAnotherGroup(string actor)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" });
        var result = await fixture.Controller(actor).DeleteAsync(1, "accepted");
        Assert.IsInstanceOfType<NoContentResult>(result);
        var group = await fixture.ReadAsync();
        Assert.AreEqual(0, group.Members.Count);
        Assert.IsTrue(group.EligibleMembers.Any(p => p.UserId == "accepted"));
        Assert.AreEqual("owner", group.CoordinatorId);
        Assert.AreEqual("First", group.Name);
        Assert.AreEqual(1, group.EventId);
        Assert.IsInstanceOfType<OkObjectResult>(await fixture.Controller("owner").PostAsync(2, new() { UserId = "accepted" }));
        Assert.AreEqual("accepted Person", (await fixture.ReadAsync(2)).Members.Single().FullName);
        Assert.AreEqual(0, (await fixture.ReadAsync()).Members.Count);
    }

    [TestMethod]
    public async Task RemovalPreservesOtherMembershipAndMissingTargetsNeverWrite()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Controller("owner").PostAsync(1, new() { UserId = "accepted" });
        // Historical memberships remain readable/removable; new writes must not create them.
        fixture.Context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = 2, UserId = "accepted" });
        await fixture.Context.SaveChangesAsync();
        var before = await PublicStateAsync(fixture);
        Assert.IsInstanceOfType<NotFoundObjectResult>(await fixture.Controller("admin").DeleteAsync(999, "accepted"));
        Assert.IsInstanceOfType<NotFoundObjectResult>(await fixture.Controller("admin").DeleteAsync(1, "unregistered"));
        Assert.IsInstanceOfType<NotFoundObjectResult>(await fixture.Controller("admin").PostBatchAsync(999, new() { UserIds = ["accepted"] }));
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        Assert.IsInstanceOfType<NoContentResult>(await fixture.Controller("owner").DeleteAsync(1, "accepted"));
        Assert.AreEqual("accepted", (await fixture.ReadAsync(2)).Members.Single().UserId);
    }

    private static async Task SeedCoordinatorCandidatesAsync(Fixture fixture)
    {
        foreach (var id in new[] { "other", "other-event", "owner" })
            fixture.Context.EventUsers.Add(new EventUser { EventId = 1, UserId = id, Status = ApplicationStatus.Accepted });
        fixture.Context.WorkGroups.AddRange(
            new WorkGroup { Id = 3, Name = "Same event", EventId = 1, CoordinatorId = "other" },
            new WorkGroup { Id = 4, Name = "Other event", EventId = 2, CoordinatorId = "other-event" });
        await fixture.Context.SaveChangesAsync();
    }

    // Assertions use the public controller projection, not EF membership storage.
    private static async Task<string> PublicStateAsync(Fixture fixture)
    {
        var generic = new GenericUnitOfWork<WorkGroup>(new GenericRepository<WorkGroup>(fixture.Context));
        var groups = new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context));
        var controller = new WorkGroupsController(generic, groups) { ControllerContext = Actor("admin") };
        var listed = (IEnumerable<WorkGroup>)((OkObjectResult)await controller.GetAsync()).Value!;
        var state = new List<WorkGroupMembersDTO>();
        foreach (var group in listed.OrderBy(g => g.Id)) state.Add(await fixture.ReadAsync(group.Id));
        var users = new GenericController<User>(new GenericUnitOfWork<User>(new GenericRepository<User>(fixture.Context)));
        var people = (IEnumerable<User>)((OkObjectResult)await users.GetAsync()).Value!;
        return JsonSerializer.Serialize(new
        {
            Groups = state,
            Users = people.OrderBy(u => u.Id).Select(u => new { u.Id, u.UserType, u.FirstName, u.LastName, u.Email })
        });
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
            context.Events.AddRange(new Event { Id = 1, EndDate = new DateTime(2099, 1, 1), Name = "Event one", Description = "test", Place = "test", MealType = "test" },
                new Event { Id = 2, EndDate = new DateTime(2099, 1, 1), Name = "Event two", Description = "test", Place = "test", MealType = "test" });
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
