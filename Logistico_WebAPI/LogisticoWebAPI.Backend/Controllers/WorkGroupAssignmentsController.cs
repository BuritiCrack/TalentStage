using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Backend.UnitsOfWork.Interfaces;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Backend.Controllers;

[ApiController]
[Route("api/events/{eventId:int}/workgroups/unassigned")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class WorkGroupAssignmentsController(DataContext context, IWorkGroupsUnitOfWork groups) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAsync(int eventId)
    {
        if (User.Identity?.IsAuthenticated != true || !await groups.IsAdministratorAsync(User.Identity.Name))
            return Forbid();
        if (!await context.Events.AnyAsync(e => e.Id == eventId)) return NotFound("Evento no encontrado.");

        // Start from unique users, not applications or memberships: legacy duplicates count once.
        var accepted = await context.Users.AsNoTracking()
            .Where(u => context.EventUsers.Any(a => a.EventId == eventId && a.UserId == u.Id && a.Status == ApplicationStatus.Accepted))
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName).ThenBy(u => u.Id)
            .Select(u => new
            {
                FullName = u.FirstName + " " + u.LastName,
                u.UserType,
                Assigned = context.WorkGroups.Any(g => g.EventId == eventId && g.CoordinatorId == u.Id)
                    || context.WorkGroupMembers.Any(m => m.UserId == u.Id && m.WorkGroup!.EventId == eventId)
            }).ToListAsync();
        var people = accepted.Where(p => !p.Assigned)
            .Select(p => new UnassignedWorkGroupPersonDTO { FullName = p.FullName, UserType = p.UserType }).ToList();
        return Ok(new WorkGroupAssignmentsDTO
        {
            TotalAccepted = accepted.Count, Assigned = accepted.Count - people.Count,
            Unassigned = people.Count, People = people
        });
    }
}
