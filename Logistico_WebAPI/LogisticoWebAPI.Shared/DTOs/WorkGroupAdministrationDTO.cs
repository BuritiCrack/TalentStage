using System.ComponentModel.DataAnnotations;

namespace LogisticoWebAPI.Shared.DTOs;

public class WorkGroupAdministrationDTO
{
    public int Id { get; set; }
    [Display(Name = "Cupo máximo")]
    public int? Capacity { get; set; }
    public int MembersCount { get; set; }
    public int EventId { get; set; }

    [Required(ErrorMessage = "El campo {0} es obligatorio")]
    [MaxLength(50, ErrorMessage = "El campo {0} no puede tener más de {1} caracteres")]
    [Display(Name = "Nombre del Grupo")]
    public string Name { get; set; } = string.Empty;

    public string CoordinatorId { get; set; } = string.Empty;
    public List<WorkGroupPersonDTO> Coordinators { get; set; } = [];
}
