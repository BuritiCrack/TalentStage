using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;

namespace LogisticoWebAPI.Frontend.Pages.WorkGroups;

public partial class MyTeam
{
    [Parameter] public int EventId { get; set; }
    [Inject] private IRepository Repository { get; set; } = null!;

    private bool IsLoading = true;
    private string? Error;
    private List<MyWorkGroupDTO> Groups = [];
    private int loadVersion;

    protected override async Task OnParametersSetAsync()
    {
        var version = ++loadVersion;
        var eventId = EventId;
        IsLoading = true;
        Error = null;
        Groups = [];
        try
        {
            var response = await Repository.GetAsync<List<MyWorkGroupDTO>>($"api/myworkgroups?eventId={eventId}");
            if (version != loadVersion) return;
            if (response.Error) Error = "No se pudo cargar tu equipo. Intenta recargar la página.";
            else Groups = (response.Response ?? []).Where(group => group.EventId == eventId).ToList();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            if (version == loadVersion) Error = "No se pudo cargar tu equipo. Intenta recargar la página.";
        }
        finally
        {
            if (version == loadVersion) IsLoading = false;
        }
    }
}
