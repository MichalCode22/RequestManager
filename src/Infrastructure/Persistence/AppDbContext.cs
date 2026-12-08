using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RequestManager.Domain;
using RequestManager.Domain.Entities;

namespace RequestManager.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<StatusHistory> StatusHistories => Set<StatusHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var utcDateTimeConverter = new ValueConverter<DateTime, DateTime>(
            value => value.Kind == DateTimeKind.Utc
                ? value
                : value.Kind == DateTimeKind.Local
                    ? value.ToUniversalTime()
                    : DateTime.SpecifyKind(value, DateTimeKind.Utc),
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        modelBuilder.Entity<ServiceRequest>(entity =>
        {
            entity.HasKey(request => request.Id);
            entity.Property(request => request.Title).HasMaxLength(200).IsRequired();
            entity.Property(request => request.OrganizationName).HasMaxLength(200).IsRequired();
            entity.Property(request => request.Status).HasConversion<int>();
            entity.Property(request => request.Priority).HasConversion<int>();
            entity.Property(request => request.AssignedTo).HasMaxLength(100);
            entity.Property(request => request.CreatedAt)
                .HasConversion(utcDateTimeConverter)
                .HasColumnType("datetime2");
            entity.Property(request => request.UpdatedAt)
                .HasConversion(utcDateTimeConverter)
                .HasColumnType("datetime2");
            entity.Property(request => request.RowVersion).IsRowVersion();

            entity.HasIndex(request => request.Title);
            entity.HasIndex(request => new { request.CreatedAt, request.Id })
                .IsDescending(true, true)
                .IncludeProperties(request => new
                {
                    request.Title,
                    request.OrganizationName
                });
            entity.HasIndex(request => request.UpdatedAt);
            entity.HasIndex(request => request.Priority);
            entity.HasIndex(request => request.Status);
            entity.HasIndex(request => request.AssignedTo);
            entity.HasIndex(request => request.OrganizationName);
        });

        modelBuilder.Entity<StatusHistory>(entity =>
        {
            entity.HasKey(history => history.Id);
            entity.Property(history => history.PreviousStatus).HasConversion<int>();
            entity.Property(history => history.NewStatus).HasConversion<int>();
            entity.Property(history => history.ChangedAt)
                .HasConversion(utcDateTimeConverter)
                .HasColumnType("datetime2");
            entity.Property(history => history.ChangedBy).HasMaxLength(100).IsRequired();
            entity.HasIndex(history => history.RequestId);
            entity.HasOne(history => history.Request)
                .WithMany(request => request.StatusHistories)
                .HasForeignKey(history => history.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
