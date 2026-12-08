using System.Globalization;
using System.Text.Json.Serialization;
using RequestManager.Api.Middleware;
using RequestManager.Infrastructure;
using RequestManager.Infrastructure.Seeding;

var isSeedCommand = args.Length > 0 && string.Equals(args[0], "seed", StringComparison.OrdinalIgnoreCase);
var builder = WebApplication.CreateBuilder(isSeedCommand ? Array.Empty<string>() : args);

// Add services to the container.

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddCors(options =>
    options.AddPolicy("DevelopmentAngularClient", policy =>
        policy.WithOrigins("http://localhost:4200")
            .WithMethods("GET", "POST", "PATCH")
            .WithHeaders("Content-Type", "X-User-Name")));
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

if (isSeedCommand)
{
    var (count, reset) = ParseSeedArguments(args);
    await using var scope = app.Services.CreateAsyncScope();
    var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
    await seeder.SeedAsync(count, reset, app.Lifetime.ApplicationStopping);
    return;
}

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevelopmentAngularClient");
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapControllers();

app.Run();

static (int Count, bool Reset) ParseSeedArguments(string[] arguments)
{
    const int defaultCount = 100_000;
    var count = defaultCount;
    var reset = false;

    for (var index = 1; index < arguments.Length; index++)
    {
        switch (arguments[index])
        {
            case "--count":
                if (++index >= arguments.Length
                    || !int.TryParse(
                        arguments[index],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out count)
                    || count <= 0)
                {
                    throw new ArgumentException("--count must be followed by a positive integer.");
                }

                break;
            case "--reset":
                reset = true;
                break;
            default:
                throw new ArgumentException($"Unknown seed option '{arguments[index]}'.");
        }
    }

    return (count, reset);
}

public partial class Program { }
