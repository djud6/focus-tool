using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusTool.Api.Enforcement;

/// <summary>
/// Applies served rule changes every minute, so a change asked for last night is in
/// force at six this morning whether or not anyone opens the app.
/// </summary>
public sealed class UnlockTicker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly RuleProposalService _proposals;
    private readonly ILogger<UnlockTicker> _logger;

    public UnlockTicker(RuleProposalService proposals, ILogger<UnlockTicker> logger)
    {
        _proposals = proposals;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var applied = await _proposals.ApplyServedAsync(stoppingToken).ConfigureAwait(false);
                if (applied > 0) _logger.LogInformation("Applied {Count} rule change(s) whose wait was served.", applied);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Applying served rule changes failed. Retrying next minute.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
