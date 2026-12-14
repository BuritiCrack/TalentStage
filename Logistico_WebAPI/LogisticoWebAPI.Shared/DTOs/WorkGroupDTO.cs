using System.ComponentModel.DataAnnotations;

namespace LogisticoWebAPI.Shared.DTOs
{
    public class WorkGroupDTO
    {
        public int Id { get; set; }

        [Display(Name = "Cupo máximo")]
        public int? Capacity { get; set; }

        // Called only for creation: shared by the form and repository, after server authorization.
        // Full PUT must continue accepting omission, including legacy clients.
        public ValidationResult? ValidateCreationCapacity()
            => Capacity is null or <= 0
                ? new ValidationResult("El cupo debe ser un número entero mayor que cero.", [nameof(Capacity)])
                : null;

        [Required(ErrorMessage = "El campo {0} es obligatorio")]
        [MaxLength(50, ErrorMessage = "El campo {0} no puede tener más de {1} caracteres")]
        [Display(Name = "Nombre del Grupo")]
        public string Name { get; set; } = null!;

        [MaxLength(200, ErrorMessage = "El campo {0} no puede tener más de {1} caracteres")]
        [Display(Name = "Descripción")]
        public string? Description { get; set; }

        [Required(ErrorMessage = "El campo {0} es obligatorio")]
        [Display(Name = "Evento")]
        public int EventId { get; set; }

        [Display(Name = "Coordinador")]
        public string CoordinatorId { get; set; } = null!;

        public string? CoordinatorName { get; set; }
        public string? EventName { get; set; }
    }
}