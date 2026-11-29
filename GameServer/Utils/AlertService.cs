using GameServer.Implementation.Player;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GameServer.Utils
{
    public class AlertService(ILogger<AlertService> logger) : IHostedService, IDisposable
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
        private const int RankCheckEvery = 15;   // ticks

        private readonly ILogger<AlertService> Logger = logger;
        private Timer Timer;
        private int running;
        private int ticks;

        private int lastExperiencePointId = -1, lastCreationPointId, lastDownloadId, lastRaceFinishedId;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Logger.LogDebug("AlertService started");
            Timer = new(Tick, null, TimeSpan.FromSeconds(30), Interval);
            return Task.CompletedTask;
        }

        private void Tick(object state)
        {

            if (Interlocked.Exchange(ref running, 1) == 1) return;

            try
            {
                using var database = Database.GetContext();

                if (lastExperiencePointId < 0)
                {
                    lastExperiencePointId = database.PlayerExperiencePoints.Max(row => (int?) row.Id) ?? 0;
                    lastCreationPointId = database.PlayerCreationPoints.Max(row => (int?) row.Id) ?? 0;
                    lastDownloadId = database.PlayerCreationDownloads.Max(row => (int?) row.Id) ?? 0;
                    lastRaceFinishedId = database.OnlineRacesFinished.Max(row => (int?) row.Id) ?? 0;
                }
                else
                {
                    CheckNewRows(database);
                }

                if (ticks++ % RankCheckEvery == 0)
                    AlertTriggers.UpdateRankAlerts(database);
            }
            catch (Exception e)
            {
                Logger.LogError(e, "There was an error trying to send alerts:");
            }
            finally
            {
                Interlocked.Exchange(ref running, 0);
            }
        }

        private void CheckNewRows(Database database)
        {
            var experiencePoints = database.PlayerExperiencePoints
                .Where(row => row.Id > lastExperiencePointId)
                .Select(row => new { row.Id, row.PlayerId, row.Platform })
                .ToList();
            var creationPoints = database.PlayerCreationPoints
                .Where(row => row.Id > lastCreationPointId)
                .Select(row => new { row.Id, row.PlayerId, row.PlayerCreationId, row.Platform })
                .ToList();
            var downloads = database.PlayerCreationDownloads
                .Where(row => row.Id > lastDownloadId)
                .Select(row => new { row.Id, row.PlayerCreationId })
                .ToList();
            var racesFinished = database.OnlineRacesFinished
                .Where(row => row.Id > lastRaceFinishedId)
                .Select(row => new { row.Id, row.PlayerId, row.IsWinner })
                .ToList();

            // Players whose Race XP or Create XP changed: level ups, Race XP milestones, slot rewards
            var players = experiencePoints.Select(row => (row.PlayerId, row.Platform))
                .Concat(creationPoints.Select(row => (row.PlayerId, row.Platform)))
                .Distinct();
            foreach (var (playerId, platform) in players)
                Safely(database, () => AlertTriggers.CheckPlayer(database, playerId, platform), $"player {playerId}");

            // Creations whose Create XP or downloads changed
            var creations = creationPoints.Select(row => row.PlayerCreationId)
                .Concat(downloads.Select(row => row.PlayerCreationId))
                .Distinct();
            foreach (int creationId in creations)
                Safely(database, () => AlertTriggers.CheckCreation(database, creationId), $"creation {creationId}");

            // Race winners: Hottest Win Streak
            foreach (int playerId in racesFinished.Where(row => row.IsWinner).Select(row => row.PlayerId).Distinct())
                Safely(database, () => AlertTriggers.CheckWinStreak(database, playerId), $"win streak of player {playerId}");

            if (experiencePoints.Count > 0) lastExperiencePointId = experiencePoints.Max(row => row.Id);
            if (creationPoints.Count > 0) lastCreationPointId = creationPoints.Max(row => row.Id);
            if (downloads.Count > 0) lastDownloadId = downloads.Max(row => row.Id);
            if (racesFinished.Count > 0) lastRaceFinishedId = racesFinished.Max(row => row.Id);
        }

        // failsafe in case one broken thing causes all alerts to halt
        private void Safely(Database database, Action check, string what)
        {
            try
            {
                check();
            }
            catch (Exception e)
            {
                Logger.LogError(e, $"There was an error checking alerts for {what}:");
                database.ChangeTracker.Clear();
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Logger.LogDebug("AlertService stopped");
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