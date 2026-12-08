using Microsoft.EntityFrameworkCore;
using RequestManager.Application.Requests;
using RequestManager.Infrastructure.Persistence;

namespace RequestManager.Infrastructure.Services;

public sealed class RequestService(AppDbContext dbContext) : IRequestService
{
    public async Task<RequestListResponse> GetAllAsync(
        RequestSearchQuery query,
        CancellationToken cancellationToken)
    {
        var requests = dbContext.ServiceRequests.AsNoTracking();

        if (query.Status is not null)
        {
            requests = requests.Where(request => request.Status == query.Status);
        }

        if (query.Priority is not null)
        {
            requests = requests.Where(request => request.Priority == query.Priority);
        }

        if (!string.IsNullOrWhiteSpace(query.OrganizationName))
        {
            requests = requests.Where(
                request => request.OrganizationName.StartsWith(query.OrganizationName));
        }

        if (!string.IsNullOrWhiteSpace(query.AssignedTo))
        {
            requests = requests.Where(request => request.AssignedTo == query.AssignedTo);
        }

        if (query.CreatedFromUtc is not null)
        {
            requests = requests.Where(request => request.CreatedAt >= query.CreatedFromUtc);
        }

        if (query.CreatedToExclusiveUtc is not null)
        {
            requests = requests.Where(request => request.CreatedAt < query.CreatedToExclusiveUtc);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            requests = requests.Where(request =>
                request.Title.Contains(query.Search)
                || request.OrganizationName.Contains(query.Search));
        }

        var totalCount = await requests.LongCountAsync(cancellationToken);

        IOrderedQueryable<Domain.Entities.ServiceRequest> orderedRequests = query.SortBy switch
        {
            RequestSortField.CreatedAt => query.SortAscending
                ? requests.OrderBy(request => request.CreatedAt)
                : requests.OrderByDescending(request => request.CreatedAt),
            RequestSortField.UpdatedAt => query.SortAscending
                ? requests.OrderBy(request => request.UpdatedAt)
                : requests.OrderByDescending(request => request.UpdatedAt),
            RequestSortField.Priority => query.SortAscending
                ? requests.OrderBy(request => request.Priority)
                : requests.OrderByDescending(request => request.Priority),
            _ => throw new ArgumentOutOfRangeException(nameof(query.SortBy))
        };

        var offset = ((long)query.Page - 1) * query.PageSize;
        IReadOnlyList<RequestResponse> items = offset > int.MaxValue
            ? Array.Empty<RequestResponse>()
            : await orderedRequests
                .ThenBy(request => request.Id)
                .Skip((int)offset)
                .Take(query.PageSize)
                .Select(request => new RequestResponse(
                    request.Id,
                    request.Title,
                    request.OrganizationName,
                    request.Status,
                    request.Priority,
                    request.AssignedTo,
                    request.CreatedAt,
                    request.UpdatedAt))
                .ToListAsync(cancellationToken);

        return new RequestListResponse(items, query.Page, query.PageSize, totalCount);
    }

    public Task<RequestResponse?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        dbContext.ServiceRequests
            .AsNoTracking()
            .Where(request => request.Id == id)
            .Select(request => new RequestResponse(
                request.Id,
                request.Title,
                request.OrganizationName,
                request.Status,
                request.Priority,
                request.AssignedTo,
                request.CreatedAt,
                request.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);
}
