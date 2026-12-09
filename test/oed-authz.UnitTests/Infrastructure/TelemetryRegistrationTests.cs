using Azure.Monitor.OpenTelemetry.AspNetCore;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using oed_authz.Infrastructure.Telemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace oed_authz.UnitTests.Infrastructure;

public class TelemetryRegistrationTests
{
    private const string ConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://localhost/";

    private static ServiceProvider BuildProvider(string? connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = connectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOedAuthzTelemetry(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddOedAuthzTelemetry_WithConnectionString_RegistersTracing()
    {
        using var provider = BuildProvider(ConnectionString);

        provider.GetService<TracerProvider>().Should().NotBeNull();
    }

    [Fact]
    public void AddOedAuthzTelemetry_WithConnectionString_KeepsEveryTraceAndLog()
    {
        using var provider = BuildProvider(ConnectionString);

        var options = provider.GetRequiredService<IOptionsMonitor<AzureMonitorOptions>>().Get(Options.DefaultName);

        options.SamplingRatio.Should().Be(1.0F);
        options.TracesPerSecond.Should().BeNull();
        options.EnableTraceBasedLogsSampler.Should().BeFalse();
    }

    [Fact]
    public void AddOedAuthzTelemetry_WithConnectionString_LogsThroughTheOpenTelemetryProvider()
    {
        // appsettings.json filters this provider's log levels under Logging:OpenTelemetry.
        using var provider = BuildProvider(ConnectionString);

        provider.GetServices<ILoggerProvider>()
            .Select(p => p.GetType().GetCustomAttributes(typeof(ProviderAliasAttribute), false)
                .Cast<ProviderAliasAttribute>().SingleOrDefault()?.Alias)
            .Should().Contain("OpenTelemetry");
    }

    [Fact]
    public void AddOedAuthzTelemetry_WithConnectionString_IncludesLogScopes()
    {
        // ConsumerLoggingMiddleware adds the caller's Consumer to every log line through a scope.
        using var provider = BuildProvider(ConnectionString);

        provider.GetRequiredService<IOptionsMonitor<OpenTelemetryLoggerOptions>>().Get(Options.DefaultName)
            .IncludeScopes.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AddOedAuthzTelemetry_WithoutConnectionString_RegistersNothing(string? connectionString)
    {
        using var provider = BuildProvider(connectionString);

        provider.GetService<TracerProvider>().Should().BeNull();
    }
}
