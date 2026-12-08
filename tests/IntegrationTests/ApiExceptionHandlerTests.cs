using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using RequestManager.Api.Middleware;

namespace IntegrationTests;

public sealed class ApiExceptionHandlerTests
{
    [Fact]
    public async Task TimeoutReturnsFriendlyProblemDetailsWithoutExceptionDetails()
    {
        var handler = new ApiExceptionHandler(NullLogger<ApiExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/requests";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new TimeoutException("Sensitive database command details."),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status504GatewayTimeout, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var problem = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(
            "The request took too long to process. Please try again.",
            problem.RootElement.GetProperty("detail").GetString());
        Assert.DoesNotContain("Sensitive database command details.", problem.RootElement.ToString());
    }
}
