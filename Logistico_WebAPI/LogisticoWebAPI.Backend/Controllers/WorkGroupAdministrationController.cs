using LogisticoWebAPI.Backend.UnitsOfWork.Interfaces;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LogisticoWebAPI.Backend.Controllers;

[ApiController]
[Route("api/workgroups/{groupId:int}/administration")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class WorkGroupAdministrationController(IWorkGroupsUnitOfWork groups) : ControllerBase
{
    private async Task<bool> IsAdministratorAsync() => User.Identity?.IsAuthenticated == true
        && await groups.IsAdministratorAsync(User.Identity.Name);

    [HttpGet]
    public async Task<IActionResult> GetAsync(int groupId)
    {
        if (!await IsAdministratorAsync()) return Forbid();
        var response = await groups.GetAdministrationAsync(groupId);
        return response.WasSuccess ? Ok(response.Result) : NotFound(response.Message);
    }

    [HttpPut]
    public async Task<IActionResult> PutAsync(int groupId, WorkGroupAdministrationDTO request)
    {
        if (!await IsAdministratorAsync()) return Forbid();
        var response = await groups.AdministerAsync(groupId, request);
        if (response.WasSuccess) return Ok();
        return response.Message switch
        {
            "Grupo de trabajo no encontrado" => NotFound(response.Message),
            "El coordinador ya dirige otro grupo en este evento." => Conflict(response.Message),
            _ => BadRequest(response.Message)
        };
    }
}
