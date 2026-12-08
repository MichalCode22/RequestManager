using RequestManager.Domain;

namespace RequestManager.Application.Requests;

/// <summary>Represents a service request returned by the API.</summary>
public sealed record RequestResponse(
    int Id,
    string Title,
    string OrganizationName,
    RequestStatus Status,
    RequestPriority Priority,
    string? AssignedTo,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    byte[] RowVersion);
