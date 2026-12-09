using System.Diagnostics;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using oed_authz.Infrastructure.Middleware;

namespace oed_authz.UnitTests.Infrastructure;

public class ConsumerLoggingMiddlewareTests
{
    private const string Consumer = """{"authority":"iso6523-actorid-upis","ID":"0192:991825827"}""";

    private sealed class ActivityFeature(Activity activity) : IHttpActivityFeature
    {
        public Activity Activity { get; set; } = activity;
    }

    private static async Task<Activity> InvokeWith(params Claim[] claims)
    {
        var activity = new Activity("request");
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
        };
        context.Features.Set<IHttpActivityFeature>(new ActivityFeature(activity));

        var middleware = new ConsumerLoggingMiddleware(_ => Task.CompletedTask, NullLogger<ConsumerLoggingMiddleware>.Instance);
        await middleware.InvokeAsync(context);

        return activity;
    }

    [Fact]
    public async Task InvokeAsync_WithConsumerClaim_TagsTheRequestWithIt()
    {
        var activity = await InvokeWith(new Claim("consumer", Consumer));

        // The tag name is what queries on the requests table use: customDimensions.Consumer
        activity.GetTagItem("Consumer").Should().Be(Consumer);
    }

    [Fact]
    public async Task InvokeAsync_WithoutConsumerClaim_TagsTheRequestAsUnknown()
    {
        var activity = await InvokeWith();

        activity.GetTagItem("Consumer").Should().Be("Unknown");
    }

    [Fact]
    public async Task InvokeAsync_WithoutActivityFeature_StillCallsNext()
    {
        var called = false;
        var middleware = new ConsumerLoggingMiddleware(_ => { called = true; return Task.CompletedTask; },
            NullLogger<ConsumerLoggingMiddleware>.Instance);

        await middleware.InvokeAsync(new DefaultHttpContext());

        called.Should().BeTrue();
    }
}
