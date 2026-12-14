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
    private bool IsFull => Group?.Capacity is { } capacity && Group.Members.Count >= capacity;
    private const string Full = "El grupo no tiene cupo suficiente para agregar las personas seleccionadas.";
    private const string Ended = "El evento ya terminó. No se pueden modificar los integrantes del grupo.";
    private bool IsReadOnly => Group?.IsReadOnly == true || Group?.EventEndDate is { } end &&
        DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime >= DateTime.SpecifyKind(end, DateTimeKind.Unspecified);

    private bool CanWrite()
    {
        if (IsSaving || Group is null) return false;
        if (!IsReadOnly) return true;
        Error = Ended;
        Success = null;
        return false;
    }

    private async Task HandleWriteErrorAsync(HttpResponseWrapper<object> response)
    {
        var message = await response.GetErrorMessageAsync();
        if (response.HttpResponseMessage.StatusCode == System.Net.HttpStatusCode.Conflict && message == Full)
        {
            await LoadAsync();
            NewMember = new();
        }
        if (response.HttpResponseMessage.StatusCode == System.Net.HttpStatusCode.Conflict && message == Ended)
        {
            await LoadAsync();
            // Keep the restriction even if a subsequent read is stale; never retry the write.
            if (Group is not null) Group.IsReadOnly = true;
            NewMember = new();
        }
        if (response.HttpResponseMessage.StatusCode == System.Net.HttpStatusCode.Forbidden) Group = null;
        Error = message;
    }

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
            else
            {
                Group = response.Response;
                if (IsFull) NewMember = new();
            }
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
        if (!CanWrite()) return;
        IsSaving = true;
        Error = null;
        Success = null;
        try
        {
            var response = await Repository.DeleteAsync<object>($"api/workgroups/{GroupId}/members/{Uri.EscapeDataString(userId)}");
            if (response.Error)
            {
                await HandleWriteErrorAsync(response);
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
        if (!CanWrite()) return;
        if (Group!.Capacity is { } capacity && (long)Group.Members.Count + NewMember.UserIds.Distinct().Count() > capacity)
        {
            // Clear the bound model too, so a stale rendered form cannot retain its selection.
            NewMember.UserIds = [];
            Error = Full;
            Success = null;
            return;
        }
        IsSaving = true;
        Error = null;
        Success = null;
        try
        {
            var count = NewMember.UserIds.Length;
            var response = await Repository.PostAsync($"api/workgroups/{GroupId}/members/batch", NewMember);
            if (response.Error)
            {
                await HandleWriteErrorAsync(response);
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
