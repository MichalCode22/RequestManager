namespace RequestManager.Application.Requests;

public sealed record BulkStatusUpdateItem(int Id, byte[]? RowVersion);
