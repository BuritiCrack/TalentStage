using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LogisticoWebAPI.Shared.Entities
{
    public class Event : IValidatableObject
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [MaxLength(50, ErrorMessage = "El campo {0} no puede tener mas de {1} caracteres.")]
        [Display(Name = "Nombre del Evento")]
        public string Name { get; set; } = null!;

        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [MaxLength(300, ErrorMessage = "El campo {0} no puede tener mas de {1} caracteres.")]
        [Display(Name = "Descripción del Evento")]
        public string Description { get; set; } = null!;

        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [MaxLength(100, ErrorMessage = "El campo {0} no puede tener mas de {1} caracteres.")]
        [Display(Name = "Lugar del Evento")]
        public string Place { get; set; } = null!;

        [Display(Name = "Latitud")]
        public double? Latitude { get; set; }

        [Display(Name = "Longitud")]
        public double? Longitude { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Latitude is null && Longitude is null)
            {
                yield break;
            }

            if (Latitude is not double latitude || Longitude is not double longitude ||
                !double.IsFinite(latitude) || !double.IsFinite(longitude) ||
                latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180)
            {
                yield return new ValidationResult(
                    "Las coordenadas deben incluir latitud y longitud finitas entre -90 y 90, y -180 y 180, respectivamente.",
                    new[] { nameof(Latitude), nameof(Longitude) });
            }
        }

        [DisplayFormat(DataFormatString = "{0:dddd/MMM/yyyy h:mm tt}")]
        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [Display(Name = "Fecha y Hora de Inicio")]
        public DateTime StartDate { get; set; }

        [DisplayFormat(DataFormatString = "{0:dddd/MMM/yyyy h:mm tt}")]
        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [Display(Name = "Fecha y Hora de Fin")]
        public DateTime EndDate { get; set; }

        [DisplayFormat(DataFormatString = "{0:dddd/MMM/yyyy}")]
        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [Display(Name = "Fecha y de pago")]
        public DateTime PaymentDate { get; set; }

        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [MaxLength(50, ErrorMessage = "El campo {0} no puede tener mas de {1} caracteres.")]
        [Display(Name = "Tipo de Comida")]
        public string? MealType { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Required(ErrorMessage = "El campo {0} es obligatorio.")]
        [Display(Name = "Pago por Persona")]
        [Range(0, double.MaxValue, ErrorMessage = "El campo {0} debe ser un número positivo.")]
        [DisplayFormat(DataFormatString = "{0:C2}")]
        public decimal Payment { get; set; }

        [Display(Name = "Foto del Evento")]
        public string? Photo { get; set; }

        [Display(Name = "Fecha de Creación")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<EventUser>? EventUsers { get; set; }
        public ICollection<WorkGroup>? WorkGroups { get; set; }

        [Display(Name = "Número de Participantes")]
        public int NumberOfParticipants => EventUsers?.Count ?? 0;

    }
}