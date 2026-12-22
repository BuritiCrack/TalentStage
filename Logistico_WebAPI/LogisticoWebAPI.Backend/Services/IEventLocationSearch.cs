using LogisticoWebAPI.Shared.DTOs;

namespace LogisticoWebAPI.Backend.Services;

public interface IEventLocationSearch
{
    Task<IReadOnlyList<EventLocationResultDTO>> SearchAsync(string query, CancellationToken cancellationToken);
}
