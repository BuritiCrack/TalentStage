namespace LogisticoWebAPI.Shared.DTOs;

public class MyWorkGroupDTO
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int EventId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public string CoordinatorName { get; set; } = string.Empty;
    public bool CanManageMembers { get; set; }
}
