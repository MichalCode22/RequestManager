namespace RequestManager.Application.Requests;

public interface IRequestService
{
    Task<RequestListResponse> GetAllAsync(
        RequestSearchQuery query,
        CancellationToken cancellationToken);

    Task<RequestResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);
}
