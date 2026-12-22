using LogisticoWebAPI.Backend.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LogisticoWebAPI.Backend.Controllers;

[ApiController]
[Route("api/events/locations")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Admin,SuperAdmin")]
public sealed class EventLocationsController(IEventLocationSearch search) : ControllerBase
{
    [HttpGet("search")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Search([FromQuery] string? query, CancellationToken cancellationToken)
    {
        if (query is null || query.Trim().Length is < 3 or > 100)
            return BadRequest("Escribe un lugar o dirección de entre 3 y 100 caracteres.");
        try { return Ok(await search.SearchAsync(query, cancellationToken)); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                "La búsqueda agotó el tiempo de espera. Conserva el lugar escrito o elige un punto en el mapa.");
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                "No se pudo buscar el lugar. Conserva el lugar escrito o consulta con el organizador.");
        }
    }
}
