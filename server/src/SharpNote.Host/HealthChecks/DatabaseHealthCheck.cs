using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Host.HealthChecks;

internal sealed class DatabaseHealthCheck(
    IServiceScopeFactory scopeFactory,
    IOptions<HealthCheckSettings> settings,
    TimeProvider timeProvider
) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        var timeout = TimeSpan.FromSeconds(settings.Value.ReadyTimeoutSeconds);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var probe = scope.ServiceProvider.GetRequiredService<IDatabaseConnectivityProbe>();

            using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
            using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

            return await probe.CanConnectAsync(linkedSource.Token)
                ? HealthCheckResult.Healthy("The database is reachable.")
                : HealthCheckResult.Unhealthy("The database reported that it cannot be reached.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy($"The database did not respond within {timeout.TotalSeconds} s.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("The database check failed.", exception);
        }
    }
}
