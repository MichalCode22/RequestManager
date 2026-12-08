using Microsoft.AspNetCore.Mvc;
using RequestManager.Application.Requests;
using RequestManager.Domain;

namespace RequestManager.Api.Controllers;

[ApiController]
[Route("api/requests")]
public sealed class RequestsController(IRequestService requestService) : ControllerBase
{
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

    private BadRequestObjectResult InvalidQuery(string parameter, string detail) =>
        BadRequest(new ValidationProblemDetails(
            new Dictionary<string, string[]> { [parameter] = [detail] })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more query parameters are invalid.",
            Instance = HttpContext.Request.Path
        });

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
