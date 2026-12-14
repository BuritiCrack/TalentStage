using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;

namespace LogisticoWebAPI.Frontend.Pages.WorkGroups;

public partial class MyWorkGroups
{
    [Inject] public IRepository Repository { get; set; } = null!;
    private bool IsLoading = true;
    private string? Error;
    private List<MyWorkGroupDTO> Groups = [];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var response = await Repository.GetAsync<List<MyWorkGroupDTO>>("api/myworkgroups");
            if (response.Error) Error = await response.GetErrorMessageAsync();
            else Groups = response.Response ?? [];
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            Error = "No se pudieron cargar tus grupos de trabajo. Intenta recargar la página.";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
