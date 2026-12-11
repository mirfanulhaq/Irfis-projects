using System.Globalization;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Service;

/// <summary>Deletes history older than the configured number of days (default 90).</summary>
internal sealed class Housekeeping(ShortGuardDatabase db, PolicyEngine engine, ILogger<Housekeeping> logger) : BackgroundService
{
    private const string HistoryDaysSetting = SettingKeys.HistoryDays;
    private const int DefaultHistoryDays = SettingKeys.DefaultHistoryDays;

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
