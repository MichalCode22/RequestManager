using RequestManager.Domain;

namespace RequestManager.Application.Requests;

public sealed record BulkStatusUpdateRequest(
    RequestStatus? NewStatus,
    IReadOnlyList<BulkStatusUpdateItem?>? Items);
