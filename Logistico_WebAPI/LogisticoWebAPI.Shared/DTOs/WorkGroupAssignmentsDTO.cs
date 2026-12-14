using LogisticoWebAPI.Shared.Enums;

namespace LogisticoWebAPI.Shared.DTOs;

public class WorkGroupAssignmentsDTO
{
    public int TotalAccepted { get; set; }
    public int Assigned { get; set; }
    public int Unassigned { get; set; }
    public List<UnassignedWorkGroupPersonDTO> People { get; set; } = [];
}

public class UnassignedWorkGroupPersonDTO
{
    public string FullName { get; set; } = string.Empty;
    public UserType UserType { get; set; }
}
