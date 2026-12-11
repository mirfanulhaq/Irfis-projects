using System.Globalization;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Service;

/// <summary>Deletes history older than the configured number of days (default 90).</summary>
internal sealed class Housekeeping(ShortGuardDatabase db, PolicyEngine engine, ILogger<Housekeeping> logger) : BackgroundService
{
    public const string HistoryDaysSetting = "history_days";
    public const int DefaultHistoryDays = 90;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var days = int.TryParse(db.GetSetting(HistoryDaysSetting), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d > 0
                    ? d
                    : DefaultHistoryDays;
                db.DeleteHistoryBefore(engine.Today.AddDays(-days));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "History clean-up failed.");
            }

            await Task.Delay(TimeSpan.FromHours(6), stoppingToken).ConfigureAwait(false);
        }
    }
}
