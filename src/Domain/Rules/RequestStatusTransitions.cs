namespace RequestManager.Domain;

public static class RequestStatusTransitions
{
    public static bool IsAllowed(RequestStatus currentStatus, RequestStatus newStatus) =>
        (currentStatus, newStatus) switch
        {
            (RequestStatus.New, RequestStatus.InProgress) => true,
            (RequestStatus.InProgress, RequestStatus.Waiting) => true,
            (RequestStatus.InProgress, RequestStatus.Completed) => true,
            (RequestStatus.Waiting, RequestStatus.InProgress) => true,
            _ => false
        };
}
