using RequestManager.Domain;

namespace RequestManager.Application.Requests;

public sealed record StatusHistoryResponse(
    int Id,
    int RequestId,
    RequestStatus PreviousStatus,
    RequestStatus NewStatus,
    DateTime ChangedAt,
    string ChangedBy);
