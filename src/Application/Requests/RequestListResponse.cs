namespace RequestManager.Application.Requests;

/// <summary>Represents a paged collection of service requests.</summary>
public sealed record RequestListResponse(
    IReadOnlyList<RequestResponse> Items,
    int Page,
    int PageSize,
    long TotalCount);
