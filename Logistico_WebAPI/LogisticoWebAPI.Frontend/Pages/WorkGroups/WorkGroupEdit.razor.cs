using System.Net;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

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

    // Reference the nested component through C# rather than Razor tag-name discovery.
    private static readonly RenderFragment CapacityValidation = builder =>
    {
        builder.OpenComponent<CapacityValidator>(0);
        builder.CloseComponent();
    };

    // UI-only validation: API capacity rules must run after persisted administrator authorization.
    public sealed class CapacityValidator : ComponentBase, IDisposable
    {
        [CascadingParameter] public EditContext CurrentEditContext { get; set; } = null!;
        private EditContext? context;
        private ValidationMessageStore messages = null!;

        protected override void OnParametersSet()
        {
            if (context == CurrentEditContext) return;
            Dispose();
            context = CurrentEditContext;
            messages = new(context);
            context.OnValidationRequested += ValidateCapacity;
            context.OnFieldChanged += ValidateCapacityField;
        }

        private void ValidateCapacity(object? sender, ValidationRequestedEventArgs args) => Validate();

        private void ValidateCapacityField(object? sender, FieldChangedEventArgs args)
        {
            if (args.FieldIdentifier.FieldName == nameof(WorkGroupAdministrationDTO.Capacity)) Validate();
        }

        private void Validate()
        {
            messages.Clear();
            if (((WorkGroupAdministrationDTO)context!.Model).Capacity is <= 0)
                messages.Add(context.Field(nameof(WorkGroupAdministrationDTO.Capacity)), PositiveCapacityMessage);
            context.NotifyValidationStateChanged();
        }

        public void Dispose()
        {
            if (context is null) return;
            context.OnValidationRequested -= ValidateCapacity;
            context.OnFieldChanged -= ValidateCapacityField;
        }
    }

    private const string PositiveCapacityMessage = "El cupo debe ser un número entero mayor que cero.";

    private async Task SaveAsync()
    {
        if (IsSaving || !CanEdit || Model is null || Uncertain) return;
        if (Model.Capacity is <= 0)
        {
            Error = PositiveCapacityMessage;
            return;
        }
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
            else
            {
                // Reload authoritative occupancy and preserved capacity after a null/omitted edit.
                var updated = await Repository.GetAsync<WorkGroupAdministrationDTO>($"api/workgroups/{GroupId}/administration");
                if (updated.Error) Error = await updated.GetErrorMessageAsync();
                else
                {
                    Model = updated.Response;
                    Success = "Grupo de trabajo actualizado.";
                }
            }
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
