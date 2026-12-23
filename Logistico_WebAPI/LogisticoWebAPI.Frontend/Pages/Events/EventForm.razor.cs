using CurrieTechnologies.Razor.SweetAlert2;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;

namespace LogisticoWebAPI.Frontend.Pages.Events
{
    public partial class EventForm
    {
        private EditContext editContext = null!;
        private string? imageUrl;

        [EditorRequired, Parameter] public EventDTO EventDTO { get; set; } = null!;
        [EditorRequired, Parameter] public EventCallback OnValidSubmit { get; set; }
        [EditorRequired, Parameter] public EventCallback ReturnAction { get; set; }
        [Parameter] public bool IsLoading { get; set; }
        [Inject] public SweetAlertService SweetAlertService { get; set; } = null!;
        public bool FormPostedSuccessfully { get; set; } = false;

        protected override void OnInitialized()
        {
            editContext = new(EventDTO);
        }

        protected override void OnParametersSet()
        {
            if (!ReferenceEquals(editContext.Model, EventDTO))
                editContext = new EditContext(EventDTO);

            if (!string.IsNullOrEmpty(EventDTO.Photo) &&
                (EventDTO.Photo.StartsWith("http://") || EventDTO.Photo.StartsWith("https://")))
            {
                imageUrl = EventDTO.Photo;
            }
        }

        private void PlaceChanged(string place)
        {
            if (EventDTO.Place == place) return;
            EventDTO.Place = place;
            editContext.NotifyFieldChanged(new FieldIdentifier(EventDTO, nameof(EventDTO.Place)));
        }

        private void LocationChanged(LogisticoWebAPI.Frontend.Helpers.EventLocationPoint point)
        {
            if (EventDTO.Latitude == point.Latitude && EventDTO.Longitude == point.Longitude) return;
            EventDTO.Latitude = point.Latitude;
            EventDTO.Longitude = point.Longitude;
            editContext.NotifyFieldChanged(new FieldIdentifier(EventDTO, nameof(EventDTO.Latitude)));
            editContext.NotifyFieldChanged(new FieldIdentifier(EventDTO, nameof(EventDTO.Longitude)));
        }

        private void ImageSelected(string imageBase64)
        {
            EventDTO.Photo = imageBase64;
            imageUrl = null;
            StateHasChanged();
        }

        private async Task OnBeforeInternalNavigation(LocationChangingContext context)
        {
            var formWassEdited = editContext.IsModified();
            if (!formWassEdited || FormPostedSuccessfully)
            {
                return;
            }

            var result = await SweetAlertService.FireAsync(new SweetAlertOptions
            {
                Title = "Confirmacion",
                Text = "¿Deseas abandonar la página y perder los cambios?",
                Icon = SweetAlertIcon.Question,
                ShowCancelButton = true
            });

            var confirm = !string.IsNullOrEmpty(result.Value);
            if (confirm)
            {
                return;
            }

            context.PreventNavigation();
        }
    }
}