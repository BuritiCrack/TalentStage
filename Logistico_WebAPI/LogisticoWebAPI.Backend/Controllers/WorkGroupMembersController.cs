using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Backend.Controllers;

[ApiController]
[Route("api/workgroups/{groupId:int}/members")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class WorkGroupMembersController(DataContext context) : ControllerBase
{
    private const string Ineligible = "Solo se pueden agregar personas aceptadas en este evento.";
    private const string Duplicate = "La persona ya pertenece a este grupo.";

    [HttpGet]
    public async Task<IActionResult> GetAsync(int groupId)
    {
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();

        // Project only public membership fields, never the Identity user entity.
        var result = await context.WorkGroups.Where(g => g.Id == groupId)
            .Select(g => new WorkGroupMembersDTO
            {
                Id = g.Id, EventId = g.EventId, Name = g.Name, CoordinatorId = g.CoordinatorId,
                CoordinatorName = g.Coordinator!.FirstName + " " + g.Coordinator.LastName
            }).SingleAsync();
        result.Members = await context.WorkGroupMembers.Where(m => m.WorkGroupId == groupId)
            .OrderBy(m => m.User!.FirstName).ThenBy(m => m.User!.LastName).ThenBy(m => m.UserId)
            .Select(m => new WorkGroupPersonDTO { UserId = m.UserId, FullName = m.User!.FirstName + " " + m.User.LastName })
            .ToListAsync();
        result.EligibleMembers = await context.EventUsers
            .Where(a => a.EventId == group.EventId && a.Status == ApplicationStatus.Accepted
                && !context.WorkGroupMembers.Any(m => m.WorkGroupId == groupId && m.UserId == a.UserId))
            .OrderBy(a => a.User!.FirstName).ThenBy(a => a.User!.LastName).ThenBy(a => a.UserId)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .ToListAsync();
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> PostAsync(int groupId, AddWorkGroupMemberDTO member)
    {
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();
        if (string.IsNullOrWhiteSpace(member.UserId)) return BadRequest(Ineligible);
        var person = await context.EventUsers
            .Where(a => a.EventId == group.EventId && a.UserId == member.UserId && a.Status == ApplicationStatus.Accepted)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .SingleOrDefaultAsync();
        if (person is null) return BadRequest(Ineligible);
        if (await context.WorkGroupMembers.AnyAsync(m => m.WorkGroupId == groupId && m.UserId == member.UserId))
            return Conflict(Duplicate);

        var membership = new WorkGroupMember { WorkGroupId = groupId, UserId = person.UserId };
        context.WorkGroupMembers.Add(membership);
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // The existing unique (group, user) index also protects simultaneous duplicate requests.
            context.Entry(membership).State = EntityState.Detached;
            return Conflict(Duplicate);
        }
        return Ok(person);
    }

    private async Task<bool> CanManageAsync(WorkGroup group)
    {
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name)) return false;
        // Login tokens carry email in Name, not a user-supplied actor ID in the request body.
        var email = User.Identity.Name.ToUpperInvariant();
        var actor = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.NormalizedEmail == email);
        return actor is not null && (actor.UserType is UserType.Admin or UserType.SuperAdmin
            || actor.UserType == UserType.Coordinator && actor.Id == group.CoordinatorId);
    }
}
