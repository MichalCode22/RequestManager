using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RequestManager.Application.Requests;
using RequestManager.Domain;
using RequestManager.Domain.Entities;
using RequestManager.Infrastructure.Persistence;
using RequestManager.Infrastructure.Services;

namespace IntegrationTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server integration tests";
}

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly string _databaseName = $"RequestManagerTests_{Guid.NewGuid():N}";
    private readonly string _connectionString;
    private WebApplicationFactory<Program> _factory = null!;

    public SqlServerFixture()
    {
        var connectionStringBuilder = new SqlConnectionStringBuilder
        {
            DataSource = @".\SQLEXPRESS",
            InitialCatalog = _databaseName,
            IntegratedSecurity = true,
            TrustServerCertificate = true
        };
        _connectionString = connectionStringBuilder.ConnectionString;
    }

    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await CreateDatabaseAsync();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseSqlServer(_connectionString));
            }));

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!string.Equals(
                dbContext.Database.GetDbConnection().Database,
                _databaseName,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Integration tests are connected to '{dbContext.Database.GetDbConnection().Database}', "
                + $"not their isolated database '{_databaseName}'.");
        }

        await dbContext.Database.MigrateAsync();
        Client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        _factory?.Dispose();
        await DropDatabaseAsync();
    }

    public async Task ResetDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.StatusHistories.ExecuteDeleteAsync();
        await dbContext.ServiceRequests.ExecuteDeleteAsync();
        scope.ServiceProvider.GetRequiredService<IStatsCache>().Invalidate();
    }

    public async Task<ServiceRequest[]> SeedAsync(params ServiceRequest[] requests)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.ServiceRequests.AddRange(requests);
        await dbContext.SaveChangesAsync();
        return requests;
    }

    private async Task CreateDatabaseAsync()
    {
        var masterConnectionString = new SqlConnectionStringBuilder(_connectionString)
        {
            InitialCatalog = "master"
        };
        await using var connection = new SqlConnection(masterConnectionString.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE [{_databaseName}]";
        await command.ExecuteNonQueryAsync();
    }

    private async Task DropDatabaseAsync()
    {
        var masterConnectionString = new SqlConnectionStringBuilder(_connectionString)
        {
            InitialCatalog = "master"
        };
        await using var connection = new SqlConnection(masterConnectionString.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]";
        await command.ExecuteNonQueryAsync();
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class RequestsApiIntegrationTests(SqlServerFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task GetRequests_AppliesCombinedFiltersSortAndPaging()
    {
        await fixture.ResetDatabaseAsync();
        var createdAt = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var requests = await fixture.SeedAsync(
            CreateRequest("Needle ticket early", "Acme Operations", RequestStatus.New, RequestPriority.High, "Alice", createdAt),
            CreateRequest("Needle ticket middle", "Acme Support", RequestStatus.New, RequestPriority.High, "Alice", createdAt.AddDays(2)),
            CreateRequest("Needle ticket late", "Acme Research", RequestStatus.New, RequestPriority.High, "Alice", createdAt.AddDays(4)),
            CreateRequest("Needle excluded status", "Acme Operations", RequestStatus.InProgress, RequestPriority.High, "Alice", createdAt.AddDays(1)),
            CreateRequest("Needle excluded assignee", "Acme Operations", RequestStatus.New, RequestPriority.High, "Bob", createdAt.AddDays(1)));

        var response = await fixture.Client.GetFromJsonAsync<RequestListResponse>(
            "/api/requests?status=New&priority=High&organizationName=Acme&assignedTo=Alice"
            + "&createdFrom=2026-04-01&createdTo=2026-04-30&search=Needle"
            + "&sortBy=createdAt&sortDir=asc&page=2&pageSize=1",
            JsonOptions);

        Assert.NotNull(response);
        Assert.Equal(3, response.TotalCount);
        Assert.Equal(2, response.Page);
        Assert.Equal(1, response.PageSize);
        Assert.Equal(requests[1].Id, Assert.Single(response.Items).Id);
    }

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?pageSize=101")]
    [InlineData("?sortBy=invalid")]
    public async Task GetRequests_ReturnsBadRequestForInvalidParameters(string query)
    {
        var response = await fixture.Client.GetAsync($"/api/requests{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateStatus_ConcurrentRequestsWithSameRowVersionHaveOneSuccess()
    {
        await fixture.ResetDatabaseAsync();
        var request = Assert.Single(await fixture.SeedAsync(
            CreateRequest("Concurrent update", "Acme", RequestStatus.New, RequestPriority.Medium, null)));

        var firstUpdate = UpdateStatusAsync(request.Id, request.RowVersion);
        var secondUpdate = UpdateStatusAsync(request.Id, request.RowVersion);
        var responses = await Task.WhenAll(firstUpdate, secondUpdate);

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        var historyResponse = await fixture.Client.GetAsync($"/api/requests/{request.Id}/history");
        historyResponse.EnsureSuccessStatusCode();
        var history = await historyResponse.Content.ReadFromJsonAsync<StatusHistoryResponse[]>(JsonOptions);
        Assert.Single(history!);
    }

    [Fact]
    public async Task BulkStatusUpdate_ReturnsPerRequestMixedResults()
    {
        await fixture.ResetDatabaseAsync();
        var requests = await fixture.SeedAsync(
            CreateRequest("Update succeeds", "Acme", RequestStatus.New, RequestPriority.Low, null),
            CreateRequest("Invalid transition", "Acme", RequestStatus.Completed, RequestPriority.Low, null));

        var response = await fixture.Client.PostAsJsonAsync(
            "/api/requests/bulk-status",
            new
            {
                newStatus = "InProgress",
                items = new[]
                {
                    new { id = requests[0].Id, rowVersion = Convert.ToBase64String(requests[0].RowVersion) },
                    new { id = requests[1].Id, rowVersion = Convert.ToBase64String(requests[1].RowVersion) },
                    new { id = int.MaxValue, rowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 }) }
                }
            });

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<BulkStatusUpdateResponse>(JsonOptions);

        Assert.NotNull(result);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(2, result.Failed);
        Assert.Equal(RequestStatusUpdateOutcome.Updated, result.Outcomes[0].Outcome);
        Assert.Equal(RequestStatusUpdateOutcome.InvalidTransition, result.Outcomes[1].Outcome);
        Assert.Equal(RequestStatusUpdateOutcome.NotFound, result.Outcomes[2].Outcome);
    }

    [Fact]
    public async Task UpdateStatus_InvalidatesStatsCacheImmediately()
    {
        await fixture.ResetDatabaseAsync();
        var requests = await fixture.SeedAsync(
            CreateRequest("New request", "Acme", RequestStatus.New, RequestPriority.Low, null),
            CreateRequest("In progress request", "Acme", RequestStatus.InProgress, RequestPriority.High, null));
        var cachedResponse = await fixture.Client.GetAsync("/api/requests/stats");
        cachedResponse.EnsureSuccessStatusCode();
        var cachedStats = await cachedResponse.Content.ReadFromJsonAsync<RequestStatsResponse>(JsonOptions);
        Assert.Equal(1, GetStatusCount(cachedStats!, RequestStatus.New));
        Assert.Equal(1, GetStatusCount(cachedStats!, RequestStatus.InProgress));

        using var updateResponse = await UpdateStatusAsync(requests[0].Id, requests[0].RowVersion);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var refreshedResponse = await fixture.Client.GetAsync("/api/requests/stats");
        refreshedResponse.EnsureSuccessStatusCode();
        var refreshedStats = await refreshedResponse.Content.ReadFromJsonAsync<RequestStatsResponse>(JsonOptions);
        Assert.Equal(0, GetStatusCount(refreshedStats!, RequestStatus.New));
        Assert.Equal(2, GetStatusCount(refreshedStats!, RequestStatus.InProgress));
    }

    private async Task<HttpResponseMessage> UpdateStatusAsync(int id, byte[] rowVersion) =>
        await fixture.Client.PatchAsJsonAsync(
            $"/api/requests/{id}/status",
            new
            {
                newStatus = "InProgress",
                rowVersion = Convert.ToBase64String(rowVersion)
            });

    private static long GetStatusCount(RequestStatsResponse stats, RequestStatus status) =>
        stats.ByStatus.SingleOrDefault(item => item.Status == status)?.Count ?? 0;

    private static ServiceRequest CreateRequest(
        string title,
        string organizationName,
        RequestStatus status,
        RequestPriority priority,
        string? assignedTo,
        DateTime? createdAt = null)
    {
        var requestDate = createdAt ?? DateTime.UtcNow;
        return new ServiceRequest
        {
            Title = title,
            OrganizationName = organizationName,
            Status = status,
            Priority = priority,
            AssignedTo = assignedTo,
            CreatedAt = requestDate,
            UpdatedAt = requestDate
        };
    }
}
