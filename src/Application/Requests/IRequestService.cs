using RequestManager.Domain;

namespace RequestManager.Application.Requests;

public interface IRequestService
{
    Task<RequestStatsResponse> GetStatsAsync(CancellationToken cancellationToken);

    Task<RequestListResponse> GetAllAsync(
        RequestSearchQuery query,
        CancellationToken cancellationToken);

    Task<RequestResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StatusHistoryResponse>?> GetHistoryAsync(
        int id,
        CancellationToken cancellationToken);

    Task<RequestStatusUpdateOutcome> UpdateStatusAsync(
        int id,
        RequestStatus newStatus,
        byte[] rowVersion,
        string changedBy,
        CancellationToken cancellationToken);

    Task<BulkStatusUpdateResponse> UpdateStatusesAsync(
        RequestStatus newStatus,
        IReadOnlyList<BulkStatusUpdateItem> items,
        string changedBy,
        CancellationToken cancellationToken);
}
