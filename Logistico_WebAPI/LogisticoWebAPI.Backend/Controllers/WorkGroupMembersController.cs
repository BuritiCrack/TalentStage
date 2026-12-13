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
        result.EligibleMembers = await AcceptedApplications(group)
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
        // Preserve the existing duplicate response, including historical cross-role rows.
        if (await context.WorkGroupMembers.AnyAsync(m => m.WorkGroupId == groupId && m.UserId == member.UserId))
            return Conflict(Duplicate);
        var person = await AcceptedApplications(group)
            .Where(a => a.UserId == member.UserId)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .SingleOrDefaultAsync();
        if (person is null) return BadRequest(Ineligible);

        if (!await SaveMembersAsync(groupId, [person.UserId])) return Conflict(Duplicate);
        return Ok(person);
    }

    [HttpPost("batch")]
    public async Task<IActionResult> PostBatchAsync(int groupId, AddWorkGroupMembersDTO members)
    {
        const string conflict = "Una o más personas ya no son elegibles para este grupo.";
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();
        if (members.UserIds is null || members.UserIds.Length == 0)
            return BadRequest("Debe seleccionar al menos una persona.");
        if (members.UserIds.Any(string.IsNullOrWhiteSpace)) return Conflict(conflict);
        var ids = members.UserIds.Distinct(StringComparer.Ordinal).ToArray();
        var people = await AcceptedApplications(group)
            .Where(a => ids.Contains(a.UserId))
            .OrderBy(a => a.User!.FirstName).ThenBy(a => a.User!.LastName).ThenBy(a => a.UserId)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .ToListAsync();
        if (people.Count != ids.Length) return Conflict(conflict);
        // Nothing is tracked for insertion until the complete selection has passed validation.
        if (!await SaveMembersAsync(groupId, ids)) return Conflict(conflict);
        return Ok(people);
    }

    [HttpDelete("{userId}")]
    public async Task<IActionResult> DeleteAsync(int groupId, string userId)
    {
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();
        var membership = await context.WorkGroupMembers.SingleOrDefaultAsync(m => m.WorkGroupId == groupId && m.UserId == userId);
        if (membership is null) return NotFound("Integrante no encontrado en este grupo.");
        context.WorkGroupMembers.Remove(membership);
        await context.SaveChangesAsync();
        return NoContent();
    }

    private IQueryable<EventUser> AcceptedApplications(WorkGroup group)
        => context.EventUsers.Where(a => a.EventId == group.EventId && a.Status == ApplicationStatus.Accepted
            && !context.WorkGroups.Any(g => g.EventId == group.EventId && g.CoordinatorId == a.UserId)
            && !context.WorkGroupMembers.Any(m => m.WorkGroup!.EventId == group.EventId && m.UserId == a.UserId));

    private async Task<bool> SaveMembersAsync(int groupId, IEnumerable<string> userIds)
    {
        var memberships = userIds.Select(id => new WorkGroupMember { WorkGroupId = groupId, UserId = id }).ToArray();
        context.WorkGroupMembers.AddRange(memberships);
        try
        {
            // One SaveChanges is transactional on SQL Server: a batch cannot partially persist.
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Preserve the existing unique-index protection for both single and batch requests.
            foreach (var membership in memberships) context.Entry(membership).State = EntityState.Detached;
            return false;
        }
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
