using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace LogisticoWebAPI.Frontend.Pages.WorkGroups;

[Authorize(Roles = "Admin,SuperAdmin,Coordinator")]
public partial class WorkGroupManage
{
    [Parameter] public int GroupId { get; set; }
    [Inject] public IRepository Repository { get; set; } = null!;
    [CascadingParameter] public Task<AuthenticationState>? AuthenticationStateTask { get; set; }
    private bool IsAdministrator;
    private WorkGroupMembersDTO? Group;
    private AddWorkGroupMembersDTO NewMember = new();
    private bool IsLoading = true;
    private bool IsSaving;
    private string? Error;
    private string? Success;

    protected override async Task OnParametersSetAsync()
    {
        var actor = AuthenticationStateTask is null ? null : (await AuthenticationStateTask).User;
        IsAdministrator = actor?.IsInRole("Coordinator") != true &&
            (actor?.IsInRole("Admin") == true || actor?.IsInRole("SuperAdmin") == true);
        Success = null;
        NewMember = new();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        Group = null;
        Error = null;
        try
        {
            var response = await Repository.GetAsync<WorkGroupMembersDTO>($"api/workgroups/{GroupId}/members");
            if (response.Error) Error = await response.GetErrorMessageAsync();
            else Group = response.Response;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Error = "No se pudo cargar el grupo. Actualice la página para volver a consultar.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RemoveAsync(string userId)
    {
        if (IsSaving) return;
        IsSaving = true;
        Error = null;
        Success = null;
        try
        {
            var response = await Repository.DeleteAsync<object>($"api/workgroups/{GroupId}/members/{Uri.EscapeDataString(userId)}");
            if (response.Error)
            {
                Error = await response.GetErrorMessageAsync();
                if (response.HttpResponseMessage.StatusCode == System.Net.HttpStatusCode.Forbidden) Group = null;
                return;
            }
            NewMember = new();
            await LoadAsync();
            if (Group is not null) Success = "Integrante eliminado del grupo.";
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Error = "No se pudo confirmar la baja. Actualice la página antes de volver a intentarlo.";
            Group = null;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task AddAsync()
    {
        if (IsSaving) return;
        IsSaving = true;
        Error = null;
        Success = null;
        try
        {
            var count = NewMember.UserIds.Length;
            var response = await Repository.PostAsync($"api/workgroups/{GroupId}/members/batch", NewMember);
            if (response.Error)
            {
                Error = await response.GetErrorMessageAsync();
                if (response.HttpResponseMessage.StatusCode == System.Net.HttpStatusCode.Forbidden) Group = null;
                return;
            }
            NewMember = new();
            await LoadAsync();
            if (Group is not null) Success = count == 1 ? "Integrante agregado al grupo." : "Integrantes agregados al grupo.";
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // A lost response may follow a successful write; never automatically repeat a POST.
            Error = "No se pudo confirmar el alta. Actualice la página antes de volver a intentarlo.";
            Group = null;
        }
        finally
        {
            IsSaving = false;
        }
    }
}
