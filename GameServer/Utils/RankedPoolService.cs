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
        private readonly ILogger<RankedPoolService> Logger = logger;
        private Timer Timer;
        private bool? lastWeekendActive;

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
                bool weekendActive = pool.IsWeekendActive(DateTime.UtcNow);

                if (lastWeekendActive != null && weekendActive != lastWeekendActive)
                {
                    Logger.LogInformation(weekendActive ? "Ranked pool: weekend mode on" : "Ranked pool: weekend mode off");
                    ServerCommunication.NotifyRankedPoolReset();
                }

                lastWeekendActive = weekendActive;
            }
            catch (Exception e)
            {
                Logger.LogError(e, "There was an error checking the ranked pool weekend mode:");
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