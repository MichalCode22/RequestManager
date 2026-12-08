namespace RequestManager.Domain.Entities;

public class StatusHistory
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public RequestStatus PreviousStatus { get; set; }
    public RequestStatus NewStatus { get; set; }
    public DateTime ChangedAt { get; set; }
    public string ChangedBy { get; set; } = string.Empty;
    public ServiceRequest Request { get; set; } = null!;
}
