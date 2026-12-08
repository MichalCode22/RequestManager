using RequestManager.Domain;

namespace RequestManager.Application.Requests;

public sealed record RequestSearchQuery(
    RequestStatus? Status,
    RequestPriority? Priority,
    string? OrganizationName,
    string? AssignedTo,
    DateTime? CreatedFromUtc,
    DateTime? CreatedToExclusiveUtc,
    string? Search,
    RequestSortField SortBy,
    bool SortAscending,
    int Page,
    int PageSize);
