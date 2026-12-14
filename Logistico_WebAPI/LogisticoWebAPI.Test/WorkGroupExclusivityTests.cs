using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Repositories.Implementations;
using LogisticoWebAPI.Backend.UnitsOfWork.Implementations;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace LogisticoWebAPI.Test;

public partial class WorkGroupMembersTests
{
    private static WorkGroupsController GroupsController(Fixture fixture)
        => new(new GenericUnitOfWork<WorkGroup>(new GenericRepository<WorkGroup>(fixture.Context)),
            new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context)))
            { ControllerContext = Actor("admin") };

    private static WorkGroupAdministrationController AdministrationController(Fixture fixture)
        => new(new WorkGroupsUnitOfWork(new GenericRepository<WorkGroup>(fixture.Context), new WorkGroupsRepository(fixture.Context)))
            { ControllerContext = Actor("admin") };

    [DataTestMethod]
    [DataRow("owner", 0, "create-selector")]
    [DataRow("owner", 0, "create")]
    [DataRow("other", 1, "create-selector")]
    [DataRow("other", 1, "edit-selector")]
    [DataRow("other", 1, "create")]
    [DataRow("other", 1, "reassign")]
    [DataRow("other", 2, "edit-selector")]
    [DataRow("other", 2, "reassign")]
    public async Task AssignedPeopleAreExcludedFromCoordinatorSelectorsAndCannotCreateOrReassign(string candidate, int membershipGroup, string operation)
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Context.EventUsers.Add(new EventUser { EventId = 1, UserId = candidate, Status = ApplicationStatus.Accepted });
        if (membershipGroup != 0)
            fixture.Context.WorkGroupMembers.Add(new WorkGroupMember { WorkGroupId = membershipGroup, UserId = candidate });
        await fixture.Context.SaveChangesAsync();
        var groups = GroupsController(fixture);
        var admin = AdministrationController(fixture);
        var before = await PublicStateAsync(fixture);
        if (operation == "create-selector")
        {
            var candidates = (IEnumerable<User>)((OkObjectResult)await groups.GetEventCoordinatorsAsync(1)).Value!;
            Assert.IsFalse(candidates.Any(p => p.Id == candidate));
        }
        else if (operation == "edit-selector")
        {
            var model = (WorkGroupAdministrationDTO)((OkObjectResult)await admin.GetAsync(1)).Value!;
            Assert.IsFalse(model.Coordinators.Any(p => p.UserId == candidate));
        }
        else if (operation == "create")
        {
            var create = await groups.PostAsync(new WorkGroupDTO { Name = "Blocked", EventId = 1, CoordinatorId = candidate, Capacity = 10 });
            Assert.IsInstanceOfType<BadRequestObjectResult>(create);
            Assert.AreEqual("La persona ya tiene una asignación en este evento.", ((BadRequestObjectResult)create).Value);
        }
        else
        {
            var reassign = await admin.PutAsync(1, new() { Name = "Must not rename", CoordinatorId = candidate });
            Assert.IsInstanceOfType<BadRequestObjectResult>(reassign);
            Assert.AreEqual("La persona ya tiene una asignación en este evento.", ((BadRequestObjectResult)reassign).Value);
        }
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }

    [TestMethod]
    public async Task OtherEventMembershipAllowsNewCoordinatorAndLegacyCurrentCoordinatorCanRemain()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Context.EventUsers.Add(new EventUser { EventId = 1, UserId = "other", Status = ApplicationStatus.Accepted });
        fixture.Context.WorkGroups.Add(new WorkGroup { Id = 3, Name = "Elsewhere", EventId = 2, CoordinatorId = "owner" });
        fixture.Context.WorkGroupMembers.AddRange(new WorkGroupMember { WorkGroupId = 3, UserId = "other" },
            new WorkGroupMember { WorkGroupId = 1, UserId = "owner" });
        await fixture.Context.SaveChangesAsync();
        var groups = GroupsController(fixture);
        var candidates = (IEnumerable<User>)((OkObjectResult)await groups.GetEventCoordinatorsAsync(1)).Value!;
        Assert.IsTrue(candidates.Any(p => p.Id == "other"));
        Assert.IsInstanceOfType<OkObjectResult>(await groups.PostAsync(new WorkGroupDTO
            { Name = "New area", EventId = 1, CoordinatorId = "other", Capacity = 10 }));
        var before = await PublicStateAsync(fixture);
        var admin = AdministrationController(fixture);
        var model = (WorkGroupAdministrationDTO)((OkObjectResult)await admin.GetAsync(1)).Value!;
        Assert.IsTrue(model.Coordinators.Any(p => p.UserId == "owner"));
        Assert.IsInstanceOfType<OkResult>(await admin.PutAsync(1, new() { Name = "First", CoordinatorId = "owner" }));
        Assert.AreEqual(before, await PublicStateAsync(fixture));
        var duplicate = await fixture.Controller("admin").PostAsync(1, new() { UserId = "owner" });
        Assert.IsInstanceOfType<ConflictObjectResult>(duplicate);
        Assert.AreEqual("La persona ya pertenece a este grupo.", ((ConflictObjectResult)duplicate).Value);
        Assert.AreEqual(before, await PublicStateAsync(fixture));
    }
}
