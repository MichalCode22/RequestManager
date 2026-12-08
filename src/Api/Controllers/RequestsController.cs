using Microsoft.AspNetCore.Mvc;
using RequestManager.Application.Requests;
using RequestManager.Domain;

namespace RequestManager.Api.Controllers;

[ApiController]
[Route("api/requests")]
public sealed class RequestsController(IRequestService requestService) : ControllerBase
{
    [HttpGet("stats")]
    [ProducesResponseType<RequestStatsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RequestStatsResponse>> GetStats(
        CancellationToken cancellationToken)
    {
        return Ok(await requestService.GetStatsAsync(cancellationToken));
    }

    [HttpGet]
    [ProducesResponseType<RequestListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequestListResponse>> GetAll(
        [FromQuery] string? status,
        [FromQuery] string? priority,
        [FromQuery] string? organizationName,
        [FromQuery] string? assignedTo,
        [FromQuery] DateOnly? createdFrom,
        [FromQuery] DateOnly? createdTo,
        [FromQuery] string? search,
        [FromQuery] string sortBy = "createdAt",
        [FromQuery] string sortDir = "desc",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            return InvalidQuery("page", "Page must be greater than or equal to 1.");
        }

        if (pageSize is < 1 or > 100)
        {
            return InvalidQuery("pageSize", "Page size must be between 1 and 100.");
        }

        RequestStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParseEnum(status, out RequestStatus parsedValue))
            {
                return InvalidQuery("status", "Status must be a valid status name.");
            }

            parsedStatus = parsedValue;
        }

        RequestPriority? parsedPriority = null;
        if (!string.IsNullOrWhiteSpace(priority))
        {
            if (!TryParseEnum(priority, out RequestPriority parsedValue))
            {
                return InvalidQuery("priority", "Priority must be a valid priority name.");
            }

            parsedPriority = parsedValue;
        }

        if (!TryParseSortField(sortBy, out var parsedSortBy))
        {
            return InvalidQuery("sortBy", "Sort field must be createdAt, updatedAt, or priority.");
        }

        var sortDirection = sortDir.Trim();
        if (!string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase))
        {
            return InvalidQuery("sortDir", "Sort direction must be asc or desc.");
        }

        var normalizedSearch = search?.Trim();
        if (normalizedSearch is not null && normalizedSearch.Length < 2)
        {
            return InvalidQuery("search", "Search must contain at least 2 characters.");
        }

        if (createdFrom is not null && createdTo is not null && createdFrom > createdTo)
        {
            return InvalidQuery("createdFrom", "createdFrom must not be later than createdTo.");
        }

        var createdFromUtc = createdFrom?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime? createdToExclusiveUtc = createdTo is null || createdTo == DateOnly.MaxValue
            ? null
            : createdTo.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var query = new RequestSearchQuery(
            parsedStatus,
            parsedPriority,
            NormalizeFilter(organizationName),
            NormalizeFilter(assignedTo),
            createdFromUtc,
            createdToExclusiveUtc,
            string.IsNullOrWhiteSpace(normalizedSearch) ? null : normalizedSearch,
            parsedSortBy,
            string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase),
            page,
            pageSize);

        return Ok(await requestService.GetAllAsync(query, cancellationToken));
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<RequestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequestResponse>> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var request = await requestService.GetByIdAsync(id, cancellationToken);
        return request is null ? NotFound() : Ok(request);
    }

    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateRequestStatusRequest request,
        [FromHeader(Name = "X-User-Name")] string? userName,
        CancellationToken cancellationToken)
    {
        if (request.NewStatus is null || !Enum.IsDefined(request.NewStatus.Value))
        {
            return InvalidInput("newStatus", "newStatus must be a valid status name.");
        }

        if (request.RowVersion is null || request.RowVersion.Length == 0)
        {
            return InvalidInput("rowVersion", "rowVersion must be a non-empty base64 value.");
        }

        var changedBy = NormalizeUserName(userName);
        if (changedBy.Length > 100)
        {
            return InvalidInput("X-User-Name", "X-User-Name must not exceed 100 characters.");
        }

        var outcome = await requestService.UpdateStatusAsync(
            id,
            request.NewStatus.Value,
            request.RowVersion,
            changedBy,
            cancellationToken);

        return outcome switch
        {
            RequestStatusUpdateOutcome.Updated => NoContent(),
            RequestStatusUpdateOutcome.NotFound => StatusProblem(
                StatusCodes.Status404NotFound,
                "Request not found.",
                $"Request {id} does not exist."),
            RequestStatusUpdateOutcome.Conflict => StatusProblem(
                StatusCodes.Status409Conflict,
                "Request has changed.",
                "The supplied rowVersion is stale."),
            RequestStatusUpdateOutcome.InvalidTransition => StatusProblem(
                StatusCodes.Status422UnprocessableEntity,
                "Status transition is not allowed.",
                "The request cannot transition to the specified status."),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
    }

    [HttpGet("{id:int}/history")]
    [ProducesResponseType<IReadOnlyList<StatusHistoryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetHistory(int id, CancellationToken cancellationToken)
    {
        var history = await requestService.GetHistoryAsync(id, cancellationToken);
        return history is null
            ? StatusProblem(
                StatusCodes.Status404NotFound,
                "Request not found.",
                $"Request {id} does not exist.")
            : Ok(history);
    }

    [HttpPost("bulk-status")]
    [ProducesResponseType<BulkStatusUpdateResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BulkStatusUpdateResponse>> UpdateStatuses(
        [FromBody] BulkStatusUpdateRequest request,
        [FromHeader(Name = "X-User-Name")] string? userName,
        CancellationToken cancellationToken)
    {
        if (request.NewStatus is null || !Enum.IsDefined(request.NewStatus.Value))
        {
            return InvalidInput("newStatus", "newStatus must be a valid status name.");
        }

        var items = request.Items;
        if (items is null || items.Count is < 1 or > 100)
        {
            return InvalidInput("items", "items must contain between 1 and 100 requests.");
        }

        if (items.Any(item => item is null || item.Id <= 0
                || item.RowVersion is null || item.RowVersion.Length == 0))
        {
            return InvalidInput("items", "Each item must have a positive id and non-empty rowVersion.");
        }

        if (items.Select(item => item!.Id).Distinct().Count() != items.Count)
        {
            return InvalidInput("items", "Request ids must be unique.");
        }

        var changedBy = NormalizeUserName(userName);
        if (changedBy.Length > 100)
        {
            return InvalidInput("X-User-Name", "X-User-Name must not exceed 100 characters.");
        }

        var validItems = items.Select(item => item!).ToArray();
        return Ok(await requestService.UpdateStatusesAsync(
            request.NewStatus.Value,
            validItems,
            changedBy,
            cancellationToken));
    }

    private BadRequestObjectResult InvalidQuery(string parameter, string detail) =>
        BadRequest(new ValidationProblemDetails(
            new Dictionary<string, string[]> { [parameter] = [detail] })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more query parameters are invalid.",
            Instance = HttpContext.Request.Path
        });

    private BadRequestObjectResult InvalidInput(string parameter, string detail) =>
        BadRequest(new ValidationProblemDetails(
            new Dictionary<string, string[]> { [parameter] = [detail] })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more request values are invalid.",
            Instance = HttpContext.Request.Path
        });

    private ObjectResult StatusProblem(int status, string title, string detail) =>
        new(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = HttpContext.Request.Path
        })
        {
            StatusCode = status
        };

    private static string NormalizeUserName(string? userName) =>
        string.IsNullOrWhiteSpace(userName) ? "anonymous" : userName.Trim();

    private static string? NormalizeFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryParseEnum<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var enumName = Enum.GetNames<TEnum>()
            .FirstOrDefault(name => string.Equals(name, value.Trim(), StringComparison.OrdinalIgnoreCase));

        return enumName is not null && Enum.TryParse(enumName, out result);
    }

    private static bool TryParseSortField(string? value, out RequestSortField sortField)
    {
        sortField = value?.Trim().ToLowerInvariant() switch
        {
            "createdat" => RequestSortField.CreatedAt,
            "updatedat" => RequestSortField.UpdatedAt,
            "priority" => RequestSortField.Priority,
            _ => default
        };

        return value is not null
            && new[] { "createdat", "updatedat", "priority" }
                .Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);
    }
}
