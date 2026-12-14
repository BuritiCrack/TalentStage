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
public class WorkGroupMembersController(DataContext context, TimeProvider? timeProvider = null) : ControllerBase
{
    private const string Ineligible = "Solo se pueden agregar personas aceptadas en este evento.";
    private const string Duplicate = "La persona ya pertenece a este grupo.";
    private const string Full = "El grupo no tiene cupo suficiente para agregar las personas seleccionadas.";
    private const string Ended = "El evento ya terminó. No se pueden modificar los integrantes del grupo.";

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
                Id = g.Id, EventId = g.EventId, Name = g.Name, CoordinatorId = g.CoordinatorId, Capacity = g.Capacity,
                CoordinatorName = g.Coordinator!.FirstName + " " + g.Coordinator.LastName
            }).SingleAsync();
        result.EventEndDate = await EventEndAsync(group);
        result.IsReadOnly = HasEnded(result.EventEndDate);
        result.Members = await context.WorkGroupMembers.Where(m => m.WorkGroupId == groupId)
            .OrderBy(m => m.User!.FirstName).ThenBy(m => m.User!.LastName).ThenBy(m => m.UserId)
            .Select(m => new WorkGroupPersonDTO { UserId = m.UserId, FullName = m.User!.FirstName + " " + m.User.LastName })
            .ToListAsync();
        result.EligibleMembers = result.IsReadOnly ? [] : await AcceptedApplications(group)
            .OrderBy(a => a.User!.FirstName).ThenBy(a => a.User!.LastName).ThenBy(a => a.UserId)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .ToListAsync();
        return Ok(result);
    }

    [HttpPost]
    public Task<IActionResult> PostAsync(int groupId, AddWorkGroupMemberDTO member)
        => WorkGroupCapacityLock.ExecuteAsync(context, groupId, () => PostLockedAsync(groupId, member), result => result is OkObjectResult);

    private async Task<IActionResult> PostLockedAsync(int groupId, AddWorkGroupMemberDTO member)
    {
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();
        if (await EndRestrictionAsync(group) is { } restriction) return restriction;
        if (string.IsNullOrWhiteSpace(member.UserId)) return BadRequest(Ineligible);
        // Preserve the existing duplicate response, including historical cross-role rows.
        if (await context.WorkGroupMembers.AnyAsync(m => m.WorkGroupId == groupId && m.UserId == member.UserId))
            return Conflict(Duplicate);
        var person = await AcceptedApplications(group)
            .Where(a => a.UserId == member.UserId)
            .Select(a => new WorkGroupPersonDTO { UserId = a.UserId, FullName = a.User!.FirstName + " " + a.User.LastName })
            .SingleOrDefaultAsync();
        if (person is null) return BadRequest(Ineligible);

        if (!await HasCapacityAsync(group, 1)) return Conflict(Full);
        if (!await SaveMembersAsync(groupId, [person.UserId])) return Conflict(Duplicate);
        return Ok(person);
    }

    [HttpPost("batch")]
    public Task<IActionResult> PostBatchAsync(int groupId, AddWorkGroupMembersDTO members)
        => WorkGroupCapacityLock.ExecuteAsync(context, groupId, () => PostBatchLockedAsync(groupId, members), result => result is OkObjectResult);

    private async Task<IActionResult> PostBatchLockedAsync(int groupId, AddWorkGroupMembersDTO members)
    {
        const string conflict = "Una o más personas ya no son elegibles para este grupo.";
        var group = await context.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound("Grupo de trabajo no encontrado.");
        if (!await CanManageAsync(group)) return Forbid();
        if (await EndRestrictionAsync(group) is { } restriction) return restriction;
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
        if (!await HasCapacityAsync(group, ids.Length)) return Conflict(Full);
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
        if (await EndRestrictionAsync(group) is { } restriction) return restriction;
        var membership = await context.WorkGroupMembers.SingleOrDefaultAsync(m => m.WorkGroupId == groupId && m.UserId == userId);
        if (membership is null) return NotFound("Integrante no encontrado en este grupo.");
        context.WorkGroupMembers.Remove(membership);
        await context.SaveChangesAsync();
        return NoContent();
    }

    private Task<DateTime?> EventEndAsync(WorkGroup group)
        => context.Events.AsNoTracking().Where(e => e.Id == group.EventId)
            .Select(e => (DateTime?)e.EndDate).SingleOrDefaultAsync();

    private bool HasEnded(DateTime? end)
        // Stored EndDate is Colombian wall time, regardless of incidental DateTimeKind.
        => end is null || (timeProvider ?? TimeProvider.System).GetUtcNow()
            .ToOffset(TimeSpan.FromHours(-5)).DateTime >= DateTime.SpecifyKind(end.Value, DateTimeKind.Unspecified);

    private async Task<IActionResult?> EndRestrictionAsync(WorkGroup group)
    {
        var end = await EventEndAsync(group);
        if (end is null) return Conflict("No se encontró el evento. No se pueden modificar los integrantes del grupo.");
        return HasEnded(end) ? Conflict(Ended) : null;
    }

    private IQueryable<EventUser> AcceptedApplications(WorkGroup group)
        => context.EventUsers.Where(a => a.EventId == group.EventId && a.Status == ApplicationStatus.Accepted
            && !context.WorkGroups.Any(g => g.EventId == group.EventId && g.CoordinatorId == a.UserId)
            && !context.WorkGroupMembers.Any(m => m.WorkGroup!.EventId == group.EventId && m.UserId == a.UserId));

    private async Task<bool> HasCapacityAsync(WorkGroup group, int additions)
        => group.Capacity is null || (long)await context.WorkGroupMembers.CountAsync(m => m.WorkGroupId == group.Id)
            + additions <= group.Capacity.Value;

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
