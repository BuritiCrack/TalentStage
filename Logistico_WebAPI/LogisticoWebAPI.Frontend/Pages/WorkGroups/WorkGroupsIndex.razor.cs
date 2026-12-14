using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Frontend.Repositories;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using System.Net;

namespace LogisticoWebAPI.Frontend.Pages.WorkGroups
{
    [Authorize(Roles = "Admin,SuperAdmin")]
    public partial class WorkGroupsIndex
    {
        private int CurrentPage = 1;
        private int TotalPages;
        public List<WorkGroup>? workGroups;
        private bool IsLoading { get; set; } = true;
        public List<WorkGroupMember> Members { get; set; } = [];
        private string EventName { get; set; } = string.Empty;
        private CurrentUserDTO? CurrentUser;
        private bool IsAuthorizationPending = true;
        private WorkGroupAssignmentsDTO? Assignments;
        private bool AssignmentsLoading = true;
        private string? AssignmentsError;
        private bool ShowUnassigned;

        private void ToggleUnassigned() => ShowUnassigned = !ShowUnassigned;

        private async Task LoadAssignmentsAsync()
        {
            AssignmentsLoading = true;
            Assignments = null;
            AssignmentsError = null;
            ShowUnassigned = false;
            StateHasChanged();
            try
            {
                var response = await Repository.GetAsync<WorkGroupAssignmentsDTO>($"api/events/{EventId}/workgroups/unassigned");
                if (response.Error || response.Response is null)
                    AssignmentsError = response.HttpResponseMessage.StatusCode == HttpStatusCode.NotFound
                        ? "Evento no encontrado." : "No se pudo cargar el resumen de personas sin grupo.";
                else Assignments = response.Response;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                AssignmentsError = "No se pudo cargar el resumen de personas sin grupo.";
            }
            finally
            {
                AssignmentsLoading = false;
            }
        }

        private static string RoleLabel(LogisticoWebAPI.Shared.Enums.UserType role) => role switch
        {
            LogisticoWebAPI.Shared.Enums.UserType.SuperAdmin => "Administrador Principal",
            LogisticoWebAPI.Shared.Enums.UserType.Admin => "Administrador",
            LogisticoWebAPI.Shared.Enums.UserType.Coordinator => "Coordinador",
            LogisticoWebAPI.Shared.Enums.UserType.User => "Usuario",
            _ => "Rol desconocido"
        };
        [Inject] public IRepository Repository { get; set; } = null!;
        [Inject] private NavigationManager NavigationManager { get; set; } = null!;
        [Inject] private SweetAlertService SweetAlertService { get; set; } = null!;
        [Parameter, SupplyParameterFromQuery] public string Page { get; set; } = string.Empty;
        [Parameter, SupplyParameterFromQuery] public string Filter { get; set; } = string.Empty;
        [Parameter] public int EventId { get; set; }

        protected override async Task OnInitializedAsync()
        {
            await LoadCurrentUserAsync();
            if (!IsAdministrator) return;
            await LoadAsync();
            await LoadEventInfoAsycn();
            await LoadAssignmentsAsync();
        }

        private bool IsAdministrator => CurrentUser?.UserType is "Admin" or "SuperAdmin";
        private bool CanManage(WorkGroup group) => IsAdministrator;

        private async Task LoadCurrentUserAsync()
        {
            IsAuthorizationPending = true;
            CurrentUser = null;
            try
            {
                var response = await Repository.GetAsync<CurrentUserDTO>("api/accounts/currentuser");
                if (!response.Error) CurrentUser = response.Response;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                // Fail closed: administrative controls require a successful current-user lookup.
            }
            finally
            {
                IsAuthorizationPending = false;
            }
        }

        private async Task OnFilterChangedAsync(string filter)
        {
            Filter = filter;
            await ApplyfilterAsync();
            StateHasChanged(); // Forzar re-renderizado
        }

        private async Task ApplyfilterAsync()
        {
            int page = 1;
            await LoadAsync(page);
            await OnPageCngedAsync(page);
        }

        private async Task OnPageCngedAsync(int page)
        {
            CurrentPage = page;
            await LoadAsync(page);
        }

        private async Task LoadAsync(int page = 1)
        {
            if (!IsAdministrator) return;
            if (!string.IsNullOrWhiteSpace(Page))
            {
                page = Convert.ToInt32(Page);
            }

            var ok = await LoadListAsync(page);
            if (ok)
            {
                await LoadPagesAsync();
            }
        }

        private async Task<bool> LoadListAsync(int page)
        {
            var url = $"api/workgroups?page={page}&Id={EventId}";
            if (!string.IsNullOrWhiteSpace(Filter))
            {
                url += $"&filter={Filter}";
            }
            IsLoading = true;
            var responsehttp = await Repository.GetAsync<List<WorkGroup>>(url);
            if (responsehttp.Error)
            {
                var message = await responsehttp.GetErrorMessageAsync();
                await SweetAlertService.FireAsync("Error", message, SweetAlertIcon.Error);
                return false;
            }
            workGroups = responsehttp.Response;
            IsLoading = false;
            return true;
        }

        private async Task LoadPagesAsync()
        {
            var url = $"api/workgroups/totalPages?eventId={EventId}";
            if (!string.IsNullOrWhiteSpace(Filter))
            {
                url += $"&filter={Filter}";
            }
            IsLoading = true;
            var responsehttp = await Repository.GetAsync<int>(url);
            if (responsehttp.Error)
            {
                var message = await responsehttp.GetErrorMessageAsync();
                await SweetAlertService.FireAsync("Error", message, SweetAlertIcon.Error);
                return;
            }
            TotalPages = responsehttp.Response;
            IsLoading = false;
        }

        /*
        private async Task LoadMembersASync()
        {
        }
        */

        private async Task DeleteAsync(WorkGroup workGroup)
        {
            if (!IsAdministrator) return;
            var result = await SweetAlertService.FireAsync(new SweetAlertOptions
            {
                Title = "¿Estás seguro?",
                Text = $"¿Deseas eliminar el grupo de trabajo '{workGroup.Name}'?",
                Icon = SweetAlertIcon.Warning,
                ShowCancelButton = true,
                ConfirmButtonText = "Sí, eliminar",
                CancelButtonText = "Cancelar"
            });

            var confirm = string.IsNullOrEmpty(result.Value);
            if (confirm)
            {
                return;
            }

            var responseHttp = await Repository.DeleteAsync<WorkGroup>($"/api/workgroups/{workGroup.Id}");
            if (responseHttp.Error)
            {
                if (responseHttp.HttpResponseMessage.StatusCode == HttpStatusCode.NotFound)
                {
                    NavigationManager.NavigateTo("/workGroups");
                }
                else
                {
                    var message = await responseHttp.GetErrorMessageAsync();
                    await SweetAlertService.FireAsync("Error", message, SweetAlertIcon.Error);
                }
                return;
            }

            await LoadAsync(CurrentPage);
            await LoadAssignmentsAsync();
            var toast = SweetAlertService.Mixin(new SweetAlertOptions
            {
                Icon = SweetAlertIcon.Success,
                Toast = true,
                Position = SweetAlertPosition.TopEnd,
                ShowConfirmButton = false,
                Timer = 3000
            });
            await toast.FireAsync(message: "Grupo de trabajo eliminado.");
        }

        private async Task LoadEventInfoAsycn()
        {
            var responsehttp = await Repository.GetAsync<Event>($"/api/events/{EventId}");
            if (responsehttp.Error)
            {
                var message = await responsehttp.GetErrorMessageAsync();
                await SweetAlertService.FireAsync("Error", message, SweetAlertIcon.Error);
                NavigationManager.NavigateTo("/events");
                return;
            }

            EventName = responsehttp.Response!.Name;
        }
    }
}