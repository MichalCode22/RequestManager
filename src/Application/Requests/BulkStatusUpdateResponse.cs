namespace RequestManager.Application.Requests;

public sealed record BulkStatusUpdateResponse(
    int Succeeded,
    int Failed,
    IReadOnlyList<BulkStatusUpdateResult> Outcomes);

public sealed record BulkStatusUpdateResult(
    int Id,
    RequestStatusUpdateOutcome Outcome);
