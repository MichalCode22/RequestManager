namespace RequestManager.Application.Requests;

public interface IStatsCache
{
    bool TryGet(out RequestStatsResponse? stats);

    void Set(RequestStatsResponse stats);

    void Invalidate();
}
