# Project: Request management system (developer assessment)

Stack: .NET 10, ASP.NET Core Web API with controllers, EF Core 10, SQL Server Express, xUnit.

Solution layout and dependencies:
- src/Domain: entities, enums, status transition rules. No dependencies.
- src/Application: DTOs, validation, interfaces. References Domain.
- src/Infrastructure: DbContext, services, cache, seeder. References Application.
- src/Api: controllers, error handling, DI. References Application and Infrastructure.

Connection string (appsettings.json, name "Default"):
Server=.\\SQLEXPRESS;Database=RequestManager;Trusted_Connection=True;TrustServerCertificate=True

Rules:
- Keep it simple. No MediatR, no CQRS, no generic repository.
- async/await with CancellationToken on all I/O.
- Never return entities from the API, only DTOs.
- Filtering, sorting, paging and counting must run in the database.
- Errors are returned as ProblemDetails.
- Structured logging without titles or organization names.
- Dates are stored and returned as UTC.
- Do only the stage I ask for. Then run "dotnet build", fix all errors, and explain in Hebrew what you wrote and why.