using RequestManager.Domain;

namespace UnitTests;

public class RequestStatusTransitionsTests
{
    [Theory]
    [InlineData(RequestStatus.New, RequestStatus.InProgress)]
    [InlineData(RequestStatus.InProgress, RequestStatus.Waiting)]
    [InlineData(RequestStatus.InProgress, RequestStatus.Completed)]
    [InlineData(RequestStatus.Waiting, RequestStatus.InProgress)]
    public void IsAllowed_ReturnsTrueForAllowedTransitions(
        RequestStatus currentStatus,
        RequestStatus newStatus)
    {
        Assert.True(RequestStatusTransitions.IsAllowed(currentStatus, newStatus));
    }

    [Theory]
    [InlineData(RequestStatus.New, RequestStatus.New)]
    [InlineData(RequestStatus.New, RequestStatus.Waiting)]
    [InlineData(RequestStatus.New, RequestStatus.Completed)]
    [InlineData(RequestStatus.InProgress, RequestStatus.New)]
    [InlineData(RequestStatus.InProgress, RequestStatus.InProgress)]
    [InlineData(RequestStatus.Waiting, RequestStatus.New)]
    [InlineData(RequestStatus.Waiting, RequestStatus.Waiting)]
    [InlineData(RequestStatus.Waiting, RequestStatus.Completed)]
    [InlineData(RequestStatus.Completed, RequestStatus.New)]
    [InlineData(RequestStatus.Completed, RequestStatus.InProgress)]
    [InlineData(RequestStatus.Completed, RequestStatus.Waiting)]
    [InlineData(RequestStatus.Completed, RequestStatus.Completed)]
    public void IsAllowed_ReturnsFalseForForbiddenTransitions(
        RequestStatus currentStatus,
        RequestStatus newStatus)
    {
        Assert.False(RequestStatusTransitions.IsAllowed(currentStatus, newStatus));
    }
}
