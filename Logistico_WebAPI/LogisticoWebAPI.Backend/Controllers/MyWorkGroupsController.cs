using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Shared.DTOs;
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
        var actorId = await context.Users.AsNoTracking().Where(u => u.NormalizedEmail == email)
            .Select(u => u.Id).SingleOrDefaultAsync();
        if (actorId is null) return Forbid();
        // Membership and coordination are independent; a person can legitimately see multiple groups.
        var groups = await context.WorkGroups.AsNoTracking()
            .Where(g => (g.CoordinatorId == actorId || context.WorkGroupMembers.Any(m => m.WorkGroupId == g.Id && m.UserId == actorId))
                && (!eventId.HasValue || g.EventId == eventId.Value))
            .OrderBy(g => g.Event!.Name).ThenBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new MyWorkGroupDTO
            {
                Id = g.Id, Name = g.Name, EventId = g.EventId, EventName = g.Event!.Name,
                CoordinatorName = g.Coordinator!.FirstName + " " + g.Coordinator.LastName
            }).ToListAsync();
        return Ok(groups);
    }
}
