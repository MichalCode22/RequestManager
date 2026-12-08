namespace RequestManager.Application.Requests;

public enum RequestStatusUpdateOutcome
{
    Updated,
    NotFound,
    Conflict,
    InvalidTransition
}
