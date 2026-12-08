namespace RequestManager.Domain.Entities;

public class ServiceRequest
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string OrganizationName { get; set; } = string.Empty;
    public RequestStatus Status { get; set; } = RequestStatus.New;
    public RequestPriority Priority { get; set; } = RequestPriority.Low;
    public string? AssignedTo { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public ICollection<StatusHistory> StatusHistories { get; set; } = new List<StatusHistory>();

    public bool CanTransitionTo(RequestStatus newStatus) =>
        RequestStatusTransitions.IsAllowed(Status, newStatus);
}
