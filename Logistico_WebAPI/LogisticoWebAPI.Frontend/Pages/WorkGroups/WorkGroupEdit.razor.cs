using System.Net;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;

namespace LogisticoWebAPI.Frontend.Pages.WorkGroups;

public partial class WorkGroupEdit
{
    [Parameter] public int GroupId { get; set; }
    [Inject] public IRepository Repository { get; set; } = null!;
    private WorkGroupAdministrationDTO? Model;
    private bool IsLoading = true;
    private bool IsSaving;
    private bool CanEdit;
    private bool Uncertain;
    private string? Error;
    private string? Success;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var actor = await Repository.GetAsync<CurrentUserDTO>("api/accounts/currentuser");
            if (actor.Error)
            {
                Error = await actor.GetErrorMessageAsync();
                return;
            }
            if (actor.Response?.UserType is not ("Admin" or "SuperAdmin"))
            {
                Error = "Acceso prohibido. No tienes permiso para realizar esta acción.";
                return;
            }
            var response = await Repository.GetAsync<WorkGroupAdministrationDTO>($"api/workgroups/{GroupId}/administration");
            if (response.Error) Error = await response.GetErrorMessageAsync();
            else
            {
                Model = response.Response;
                CanEdit = Model is not null;
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            Error = "No se pudo cargar el grupo de trabajo. Intenta recargar la página.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task SaveAsync()
    {
        if (IsSaving || !CanEdit || Model is null || Uncertain) return;
        IsSaving = true;
        Error = null;
        Success = null;
        try
        {
            var response = await Repository.PutAsync($"api/workgroups/{GroupId}/administration", Model);
            if (response.Error)
            {
                Error = await response.GetErrorMessageAsync();
                if (response.HttpResponseMessage.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound)
                    CanEdit = false;
            }
            else Success = "Grupo de trabajo actualizado.";
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            // A lost response may already have committed. Never retry a write automatically.
            Uncertain = true;
            Error = "No se pudo confirmar la actualización. Recarga la página antes de volver a editar.";
        }
        finally
        {
            IsSaving = false;
        }
    }
}
