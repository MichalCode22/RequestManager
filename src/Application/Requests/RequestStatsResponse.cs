using RequestManager.Domain;

namespace RequestManager.Application.Requests;

/// <summary>Aggregated request counts grouped by status and priority.</summary>
public sealed record RequestStatsResponse(
    IReadOnlyList<RequestStatusCount> ByStatus,
    IReadOnlyList<RequestPriorityCount> ByPriority);

/// <summary>Request count for a status.</summary>
public sealed record RequestStatusCount(RequestStatus Status, long Count);

/// <summary>Request count for a priority.</summary>
public sealed record RequestPriorityCount(RequestPriority Priority, long Count);
