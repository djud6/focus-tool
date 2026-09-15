using FocusTool.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusTool.Api.Enforcement;

/// <summary>
/// Keeps the clock synchronised and pending countdowns moving.
/// </summary>
/// <remarks>
/// This has to run on a timer rather than only when someone looks at the app.
///
/// Credit is the difference between two trusted readings, and a single credit is
/// capped so that one wild reading cannot complete a wait on its own. If the only
/// readings happened when the user opened the UI, a request nobody looked at for a
/// fortnight would arrive as one enormous credit and be clipped, quietly costing
/// real waiting time that had genuinely passed. Frequent small credits are never
/// clipped.
///
/// Synchronising more often while untrusted is deliberate too: a countdown that
/// paused because the network dropped should resume promptly, not up to a quarter
/// of an hour later.
/// </remarks>
public sealed class TrustedTimeTicker : BackgroundService
{
    private static readonly TimeSpan WhenTrusted = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan WhenUntrusted = TimeSpan.FromSeconds(60);

    private readonly ITrustedClock _clock;
    private readonly RuleProposalService _proposals;
    private readonly ILogger<TrustedTimeTicker> _logger;

    public TrustedTimeTicker(
        ITrustedClock clock,
        RuleProposalService proposals,
        ILogger<TrustedTimeTicker> logger)
    {
        _clock = clock;
        _proposals = proposals;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var status = await Synchronise(stoppingToken).ConfigureAwait(false);

            var interval = status == TrustedTimeState.Trusted ? WhenTrusted : WhenUntrusted;

            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task<TrustedTimeState> Synchronise(CancellationToken cancellationToken)
    {
        try
        {
            var status = await _clock.SynchroniseAsync(cancellationToken).ConfigureAwait(false);

            if (status.State != TrustedTimeState.Trusted)
            {
                _logger.LogWarning(
                    "Time is not trusted ({Failure}, {Agreeing} agreeing sources). Countdowns are paused; "
                    + "restrictions remain enforced.",
                    status.LastFailure,
                    status.AgreeingSources);

                return status.State;
            }

            await _proposals.CreditAllAsync(cancellationToken).ConfigureAwait(false);

            return status.State;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never let one bad cycle stop the loop. A stalled ticker would freeze
            // every countdown silently, which is the failure nobody would notice.
            _logger.LogError(ex, "A time synchronisation cycle failed. Retrying on the next tick.");

            return TrustedTimeState.Untrusted;
        }
    }
}
