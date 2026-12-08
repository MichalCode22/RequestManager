using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RequestManager.Application.Requests;
using RequestManager.Infrastructure.Persistence;
using RequestManager.Infrastructure.Seeding;
using RequestManager.Infrastructure.Services;

namespace RequestManager.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<DataSeeder>();
        services.AddScoped<IRequestService, RequestService>();
        return services;
    }
}
