using Microsoft.EntityFrameworkCore;
using RequestManager.Application.Requests;
using RequestManager.Domain;
using RequestManager.Domain.Entities;
using RequestManager.Infrastructure.Persistence;

namespace RequestManager.Infrastructure.Services;

public sealed class RequestService(AppDbContext dbContext, IStatsCache statsCache) : IRequestService
{
    public async Task<RequestStatsResponse> GetStatsAsync(CancellationToken cancellationToken)
    {
        if (statsCache.TryGet(out var cachedStats) && cachedStats is not null)
        {
            return cachedStats;
        }

        var byStatus = await dbContext.ServiceRequests
            .AsNoTracking()
            .GroupBy(request => request.Status)
            .OrderBy(group => group.Key)
            .Select(group => new RequestStatusCount(group.Key, group.LongCount()))
            .ToListAsync(cancellationToken);

        var byPriority = await dbContext.ServiceRequests
            .AsNoTracking()
            .GroupBy(request => request.Priority)
            .OrderBy(group => group.Key)
            .Select(group => new RequestPriorityCount(group.Key, group.LongCount()))
            .ToListAsync(cancellationToken);

        var stats = new RequestStatsResponse(byStatus, byPriority);
        statsCache.Set(stats);
        return stats;
    }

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
                request.Title.StartsWith(query.Search)
                || request.OrganizationName.StartsWith(query.Search));
        }

        var totalCount = await requests.LongCountAsync(cancellationToken);

        var orderedRequests = OrderRequests(requests, query);

        var offset = ((long)query.Page - 1) * query.PageSize;
        IReadOnlyList<RequestResponse> items = offset > int.MaxValue
            ? Array.Empty<RequestResponse>()
            : await OrderRequests(
                    dbContext.ServiceRequests
                        .AsNoTracking()
                        .Where(request => orderedRequests
                            .Select(orderedRequest => orderedRequest.Id)
                            .Skip((int)offset)
                            .Take(query.PageSize)
                            .Contains(request.Id)),
                    query)
                .Select(request => new RequestResponse(
                    request.Id,
                    request.Title,
                    request.OrganizationName,
                    request.Status,
                    request.Priority,
                    request.AssignedTo,
                    request.CreatedAt,
                    request.UpdatedAt,
                    request.RowVersion))
                .ToListAsync(cancellationToken);

        return new RequestListResponse(items, query.Page, query.PageSize, totalCount);
    }

    private static IOrderedQueryable<Domain.Entities.ServiceRequest> OrderRequests(
        IQueryable<Domain.Entities.ServiceRequest> requests,
        RequestSearchQuery query)
    {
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

        return query.SortAscending
            ? orderedRequests.ThenBy(request => request.Id)
            : orderedRequests.ThenByDescending(request => request.Id);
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
                request.UpdatedAt,
                request.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<StatusHistoryResponse>?> GetHistoryAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ServiceRequests
            .AnyAsync(request => request.Id == id, cancellationToken);

        if (!exists)
        {
            return null;
        }

        return await dbContext.StatusHistories
            .AsNoTracking()
            .Where(history => history.RequestId == id)
            .OrderByDescending(history => history.ChangedAt)
            .ThenByDescending(history => history.Id)
            .Select(history => new StatusHistoryResponse(
                history.Id,
                history.RequestId,
                history.PreviousStatus,
                history.NewStatus,
                history.ChangedAt,
                history.ChangedBy))
            .ToListAsync(cancellationToken);
    }

    public async Task<RequestStatusUpdateOutcome> UpdateStatusAsync(
        int id,
        RequestStatus newStatus,
        byte[] rowVersion,
        string changedBy,
        CancellationToken cancellationToken)
    {
        var outcome = await UpdateSingleStatusAsync(
            id,
            newStatus,
            rowVersion,
            changedBy,
            cancellationToken);

        if (outcome == RequestStatusUpdateOutcome.Updated)
        {
            statsCache.Invalidate();
        }

        return outcome;
    }

    public async Task<BulkStatusUpdateResponse> UpdateStatusesAsync(
        RequestStatus newStatus,
        IReadOnlyList<BulkStatusUpdateItem> items,
        string changedBy,
        CancellationToken cancellationToken)
    {
        var outcomes = new List<BulkStatusUpdateResult>(items.Count);
        try
        {
            foreach (var item in items)
            {
                try
                {
                    var outcome = await UpdateSingleStatusAsync(
                        item.Id,
                        newStatus,
                        item.RowVersion!,
                        changedBy,
                        cancellationToken);
                    outcomes.Add(new BulkStatusUpdateResult(item.Id, outcome));
                }
                finally
                {
                    dbContext.ChangeTracker.Clear();
                }
            }

            var succeeded = outcomes.Count(result => result.Outcome == RequestStatusUpdateOutcome.Updated);
            return new BulkStatusUpdateResponse(succeeded, outcomes.Count - succeeded, outcomes);
        }
        finally
        {
            statsCache.Invalidate();
        }
    }

    private async Task<RequestStatusUpdateOutcome> UpdateSingleStatusAsync(
        int id,
        RequestStatus newStatus,
        byte[] rowVersion,
        string changedBy,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.ServiceRequests
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

        if (request is null)
        {
            return RequestStatusUpdateOutcome.NotFound;
        }

        if (!request.RowVersion.SequenceEqual(rowVersion))
        {
            return RequestStatusUpdateOutcome.Conflict;
        }

        if (!request.CanTransitionTo(newStatus))
        {
            return RequestStatusUpdateOutcome.InvalidTransition;
        }

        var previousStatus = request.Status;
        var changedAt = DateTime.UtcNow;
        request.Status = newStatus;
        request.UpdatedAt = changedAt;
        dbContext.Entry(request).Property(entity => entity.RowVersion).OriginalValue = rowVersion;
        dbContext.StatusHistories.Add(new StatusHistory
        {
            RequestId = request.Id,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            ChangedAt = changedAt,
            ChangedBy = changedBy
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return RequestStatusUpdateOutcome.Updated;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.ChangeTracker.Clear();
            return RequestStatusUpdateOutcome.Conflict;
        }
    }
}
