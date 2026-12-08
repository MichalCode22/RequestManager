using RequestManager.Domain;

namespace RequestManager.Application.Requests;

public sealed record UpdateRequestStatusRequest(
    RequestStatus? NewStatus,
    byte[]? RowVersion);
