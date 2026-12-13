using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Backend.Controllers;

[ApiController]
[Route("api/myworkgroups")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class MyWorkGroupsController(DataContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAsync([FromQuery] int? eventId = null)
    {
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name)) return Forbid();
        var email = User.Identity.Name.ToUpperInvariant();
        var actor = await context.Users.AsNoTracking().Where(u => u.NormalizedEmail == email)
            .Select(u => new { u.Id, u.UserType }).SingleOrDefaultAsync();
        if (actor is null) return Forbid();
        var actorId = actor.Id;
        // Coordinators see only their assignments, not historical membership-only groups.
        var groups = await context.WorkGroups.AsNoTracking()
            .Where(g => (g.CoordinatorId == actorId || (actor.UserType != UserType.Coordinator &&
                context.WorkGroupMembers.Any(m => m.WorkGroupId == g.Id && m.UserId == actorId)))
                && (!eventId.HasValue || g.EventId == eventId.Value))
            .OrderBy(g => g.Event!.Name).ThenBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new MyWorkGroupDTO
            {
                Id = g.Id, Name = g.Name, EventId = g.EventId, EventName = g.Event!.Name,
                CoordinatorName = g.Coordinator!.FirstName + " " + g.Coordinator.LastName,
                CanManageMembers = actor.UserType == UserType.Coordinator && g.CoordinatorId == actorId
            }).ToListAsync();
        return Ok(groups);
    }
}
