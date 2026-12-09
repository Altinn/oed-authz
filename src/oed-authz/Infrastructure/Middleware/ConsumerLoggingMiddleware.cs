using Microsoft.AspNetCore.Http.Features;

namespace oed_authz.Infrastructure.Middleware;

public class ConsumerLoggingMiddleware(
    RequestDelegate next, 
    ILogger<ConsumerLoggingMiddleware> logger)
{
    private const string ConsumerClaimType = "consumer";
    private const string ConsumerTag = "Consumer";

    public async Task InvokeAsync(HttpContext context)
    {
        var consumer = context.User.Claims.FirstOrDefault(c => c.Type == ConsumerClaimType)?.Value ?? "Unknown";
        var state = new Dictionary<string, object>
        {
            { "Consumer", consumer }
        };

        // Also on the request itself, so every call records its caller in the requests table: most calls
        // write no log line at Information in production, so the log scope alone no longer says who called.
        context.Features.Get<IHttpActivityFeature>()?.Activity.SetTag(ConsumerTag, consumer);

        using (logger.BeginScope(state))
        {
            await next(context);
        }
    }
}

public static class ApplicationBuilderExtensions
{
    public static IApplicationBuilder UseConsumerLogging(this IApplicationBuilder app)
    {
        app.UseMiddleware<ConsumerLoggingMiddleware>();
        return app;
    }
}