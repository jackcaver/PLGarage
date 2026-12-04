using GameServer.Implementation.Common;
using GameServer.Models.Config;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GameServer.Utils
{
    public class RankedPoolService(ILogger<RankedPoolService> logger) : IHostedService, IDisposable
    {
        private Timer Timer;
        private bool? LastWeekendActive;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Timer = new(Tick, null, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1));
            return Task.CompletedTask;
        }

        private void Tick(object state)
        {
            try
            {
                var pool = ContentUpdates.ReadRankedPoolData() ?? new RankedPoolData();
                bool WeekendActive = pool.IsWeekendActive(DateTime.UtcNow);

                if (LastWeekendActive != null && WeekendActive != LastWeekendActive)
                {
                    logger.LogInformation(WeekendActive ? "Ranked pool: weekend mode on" : "Ranked pool: weekend mode off");
                    ServerCommunication.NotifyRankedPoolReset();
                }

                LastWeekendActive = WeekendActive;
            }
            catch (Exception e)
            {
                logger.LogError(e, "There was an error checking the ranked pool weekend mode:");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Timer?.Change(Timeout.Infinite, 0);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Timer?.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
