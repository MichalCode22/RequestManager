using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using RequestManager.Domain;
using RequestManager.Infrastructure.Persistence;

namespace RequestManager.Infrastructure.Seeding;

public sealed class DataSeeder(AppDbContext dbContext, ILogger<DataSeeder> logger)
{
    private const int RandomSeed = 42;
    private const int BatchSize = 5_000;

    public async Task SeedAsync(int count, bool reset, CancellationToken cancellationToken = default)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "The request count must be greater than zero.");
        }

        await dbContext.Database.MigrateAsync(cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (reset)
        {
            await dbContext.StatusHistories.ExecuteDeleteAsync(cancellationToken);
            await dbContext.ServiceRequests.ExecuteDeleteAsync(cancellationToken);
        }
        else if (await dbContext.ServiceRequests.AnyAsync(cancellationToken)
                 || await dbContext.StatusHistories.AnyAsync(cancellationToken))
        {
            logger.LogInformation("Seeding skipped because data already exists.");
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        var (requests, histories) = CreateData(count);
        var connection = (SqlConnection)dbContext.Database.GetDbConnection();
        var sqlTransaction = (SqlTransaction)transaction.GetDbTransaction();

        using (var requestBulkCopy = new SqlBulkCopy(
                   connection,
                   SqlBulkCopyOptions.KeepIdentity,
                   sqlTransaction)
               {
                   DestinationTableName = "[dbo].[ServiceRequests]",
                   BatchSize = BatchSize,
                   BulkCopyTimeout = 120
               })
        {
            MapRequestColumns(requestBulkCopy);
            await requestBulkCopy.WriteToServerAsync(requests, cancellationToken);
        }

        using (var historyBulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, sqlTransaction)
               {
                   DestinationTableName = "[dbo].[StatusHistories]",
                   BatchSize = BatchSize,
                   BulkCopyTimeout = 120
               })
        {
            MapHistoryColumns(historyBulkCopy);
            await historyBulkCopy.WriteToServerAsync(histories, cancellationToken);
        }

        var reseedCommand = string.Format(
            CultureInfo.InvariantCulture,
            "DBCC CHECKIDENT ('dbo.ServiceRequests', RESEED, {0});",
            count);
        await dbContext.Database.ExecuteSqlRawAsync(reseedCommand, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation(
            "Seeded {RequestCount} service requests and {HistoryCount} status history records.",
            requests.Rows.Count,
            histories.Rows.Count);
    }

    private static (DataTable Requests, DataTable Histories) CreateData(int count)
    {
        var requests = new DataTable();
        requests.Columns.Add("Id", typeof(int));
        requests.Columns.Add("Title", typeof(string));
        requests.Columns.Add("OrganizationName", typeof(string));
        requests.Columns.Add("Status", typeof(int));
        requests.Columns.Add("Priority", typeof(int));
        requests.Columns.Add("AssignedTo", typeof(string));
        requests.Columns.Add("CreatedAt", typeof(DateTime));
        requests.Columns.Add("UpdatedAt", typeof(DateTime));

        var histories = new DataTable();
        histories.Columns.Add("RequestId", typeof(int));
        histories.Columns.Add("PreviousStatus", typeof(int));
        histories.Columns.Add("NewStatus", typeof(int));
        histories.Columns.Add("ChangedAt", typeof(DateTime));
        histories.Columns.Add("ChangedBy", typeof(string));

        var random = new Random(RandomSeed);
        var now = DateTime.UtcNow;
        string[] requestTitles =
        [
            "Set up an account",
            "Restore access",
            "Update billing details",
            "Resolve a service issue",
            "Request a permissions change",
            "Investigate a data discrepancy"
        ];
        string[] titleSubjects =
        [
            "for a new employee",
            "in the customer portal",
            "for the reporting workspace",
            "after a recent update",
            "for the finance team",
            "before the next review"
        ];

        for (var index = 0; index < count; index++)
        {
            var id = index + 1;
            var status = ChooseStatus(random);
            var priority = ChoosePriority(random);
            var createdAt = now
                .AddDays(-random.Next(0, 730))
                .AddMinutes(-random.Next(0, 1_440));
            var maxUpdateTicks = Math.Min(
                (now - createdAt).Ticks,
                TimeSpan.FromDays(30).Ticks);
            var updatedAt = createdAt.AddTicks(random.NextInt64(maxUpdateTicks + 1));
            object assignedTo = random.Next(100) < 25
                ? DBNull.Value
                : $"Agent {random.Next(1, 31):D2}";

            requests.Rows.Add(
                id,
                $"{requestTitles[random.Next(requestTitles.Length)]} {titleSubjects[random.Next(titleSubjects.Length)]}",
                $"Organization {random.Next(1, 201):D3}",
                (int)status,
                (int)priority,
                assignedTo,
                createdAt,
                updatedAt);

            AddHistoryRows(histories, id, status, createdAt, updatedAt, random);
        }

        return (requests, histories);
    }

    private static RequestStatus ChooseStatus(Random random)
    {
        var value = random.Next(100);
        return value switch
        {
            < 50 => RequestStatus.New,
            < 78 => RequestStatus.InProgress,
            < 95 => RequestStatus.Waiting,
            _ => RequestStatus.Completed
        };
    }

    private static RequestPriority ChoosePriority(Random random)
    {
        var value = random.Next(100);
        return value switch
        {
            < 50 => RequestPriority.Low,
            < 85 => RequestPriority.Medium,
            _ => RequestPriority.High
        };
    }

    private static void AddHistoryRows(
        DataTable histories,
        int requestId,
        RequestStatus status,
        DateTime createdAt,
        DateTime updatedAt,
        Random random)
    {
        if (status == RequestStatus.New)
        {
            return;
        }

        var elapsedTicks = (updatedAt - createdAt).Ticks;
        var firstChangeAt = createdAt.AddTicks(elapsedTicks / 3);
        histories.Rows.Add(
            requestId,
            (int)RequestStatus.New,
            (int)RequestStatus.InProgress,
            firstChangeAt,
            $"Agent {random.Next(1, 31):D2}");

        if (status is RequestStatus.Waiting or RequestStatus.Completed)
        {
            var secondChangeAt = createdAt.AddTicks(elapsedTicks * 2 / 3);
            histories.Rows.Add(
                requestId,
                (int)RequestStatus.InProgress,
                (int)status,
                secondChangeAt,
                $"Agent {random.Next(1, 31):D2}");
        }
    }

    private static void MapRequestColumns(SqlBulkCopy bulkCopy)
    {
        foreach (var column in new[]
                 {
                     "Id", "Title", "OrganizationName", "Status", "Priority",
                     "AssignedTo", "CreatedAt", "UpdatedAt"
                 })
        {
            bulkCopy.ColumnMappings.Add(column, column);
        }
    }

    private static void MapHistoryColumns(SqlBulkCopy bulkCopy)
    {
        foreach (var column in new[]
                 {
                     "RequestId", "PreviousStatus", "NewStatus", "ChangedAt", "ChangedBy"
                 })
        {
            bulkCopy.ColumnMappings.Add(column, column);
        }
    }
}
