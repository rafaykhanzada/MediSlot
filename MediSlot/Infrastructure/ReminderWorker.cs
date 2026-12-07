using Service.IServices;

namespace MediSlot.Infrastructure
{
    /// <summary>
    /// Once a minute, writes the reminder notifications that have come due (1 hour before a confirmed
    /// appointment; the 6 PM batch for tomorrow). Idempotent: each reminder has a unique key.
    /// </summary>
    public sealed class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> logger) : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Let start-up (migrations, seeding) finish first.
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) { return; }

            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();
                    var created = await notifications.SendDueRemindersAsync(DateTime.Now);
                    if (created > 0) logger.LogInformation("Created {Count} reminder notifications", created);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Reminder run failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
    }
}
