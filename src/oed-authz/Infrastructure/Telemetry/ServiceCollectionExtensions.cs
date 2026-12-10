using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Logs;

namespace oed_authz.Infrastructure.Telemetry;

public static class ServiceCollectionExtensions
{
    private const string ConnectionStringKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Sends requests, dependencies and logs to Application Insights through the Azure Monitor OpenTelemetry
        /// distro. Without a connection string (a local run) nothing is registered: the exporter refuses to start
        /// without one.
        /// </summary>
        public IServiceCollection AddOedAuthzTelemetry(IConfiguration configuration)
        {
            if (string.IsNullOrEmpty(configuration[ConnectionStringKey]))
                return services;

            services.AddOpenTelemetry().UseAzureMonitor(ConfigureSampling);

            // Log scopes become custom dimensions only with IncludeScopes, which is off by default. The classic SDK
            // always sent them; ConsumerLoggingMiddleware puts the caller's "Consumer" on every log line through one.
            services.Configure<OpenTelemetryLoggerOptions>(options => options.IncludeScopes = true);

            return services;
        }
    }

    /// <summary>
    /// Keeps every trace and every log line, as oed-admin does (Altinn/oed#1935). The distro's default since 1.5.0
    /// is a rate-limited sampler that keeps almost nothing of a burst, and trace-based log sampling then drops
    /// every log line written inside a dropped request.
    /// </summary>
    private static void ConfigureSampling(AzureMonitorOptions options)
    {
        options.SamplingRatio = 1.0F;
        options.TracesPerSecond = null;
        options.EnableTraceBasedLogsSampler = false;
    }
}
