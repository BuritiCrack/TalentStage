using System.ComponentModel.DataAnnotations;

namespace LogisticoWebAPI.Shared.DTOs;

public class AddWorkGroupMemberDTO
{
    [Required(ErrorMessage = "Debe seleccionar una persona.")]
    [MaxLength(450)]
    public string UserId { get; set; } = string.Empty;
}

public class AddWorkGroupMembersDTO
{
    [Required(ErrorMessage = "Debe seleccionar al menos una persona.")]
    [MinLength(1, ErrorMessage = "Debe seleccionar al menos una persona.")]
    public string[] UserIds { get; set; } = [];
}

public class WorkGroupPersonDTO
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
}

public class WorkGroupMembersDTO
{
    public int Id { get; set; }
    public int? Capacity { get; set; }
    public int EventId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CoordinatorId { get; set; } = string.Empty;
    public string CoordinatorName { get; set; } = string.Empty;
    public bool IsReadOnly { get; set; }
    // Colombian wall time (UTC-5), not a UTC instant. Null supports existing clients/fixtures.
    public DateTime? EventEndDate { get; set; }
    public List<WorkGroupPersonDTO> Members { get; set; } = [];
    public List<WorkGroupPersonDTO> EligibleMembers { get; set; } = [];
}
