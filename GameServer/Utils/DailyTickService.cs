using GameServer.Implementation.Common;
using GameServer.Implementation.Player;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GameServer.Utils
{
    public class DailyTickService(ILogger<DailyTickService> logger) : IHostedService, IDisposable
    {
        private readonly ILogger<DailyTickService> Logger = logger;
        private Timer Timer;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Logger.LogDebug("DailyTickService started");

            Timer = new(Tick, null, TimeUtils.UntilNextDay, TimeSpan.FromDays(1));

            return Task.CompletedTask;
        }

        private void Tick(object state)
        {
            Logger.LogDebug("DailyTickService tick");

            try
            {
                using var database = Database.GetContext();

                try
                {
                    var hotlap = ContentUpdates.ReadHotlapData();
                    if (hotlap != null && hotlap.TrackId > 0)
                        AlertTriggers.AwardHotLap(database, hotlap.TrackId);
                }
                catch (Exception e)
                {
                    Logger.LogError(e, "There was an error trying to reward the hot lap:");
                    database.ChangeTracker.Clear();
                }

                ContentUpdates.GetNewHotLap(database);
                ServerCommunication.NotifyRankedPoolReset();
            }
            catch (Exception e)
            {
                Logger.LogError(e, "There was an error trying to process daily tick:");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Logger.LogDebug("DailyTickService stopped");

            Timer.Change(Timeout.Infinite, 0);

            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Timer.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
