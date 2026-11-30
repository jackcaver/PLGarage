using System;
using System.Collections.Generic;
using System.Linq;
using GameServer.Models.Config;
using GameServer.Models.PlayerData;
using GameServer.Models.PlayerData.PlayerCreations;
using GameServer.Utils;
using Microsoft.EntityFrameworkCore;

namespace GameServer.Implementation.Player
{
    public static class AlertTriggers
    {
        private static readonly (int Threshold, int Type)[] RaceXpMilestones =
        [
            (10_000, AchievementTypes.RaceXp10000),
            (100_000, AchievementTypes.RaceXp100000),
            (1_000_000, AchievementTypes.RaceXp1000000)
        ];

        private static readonly (int Xp, int Type, int Slots)[] SlotRewards =
        [
            (1_000, AchievementTypes.SlotsReward1000CreateXp, 5),
            (5_000, AchievementTypes.SlotsReward5000CreateXp, 5),
            (10_000, AchievementTypes.SlotsReward10000CreateXp, 10),
            (100_000, AchievementTypes.SlotsReward100000CreateXp, 10),
            (250_000, AchievementTypes.SlotsReward250000CreateXp, 10)
        ];

        private static readonly (int Threshold, int Type)[] DownloadMilestones =
        [
            (5, AchievementTypes.CreationDownloads5),
            (10, AchievementTypes.CreationDownloads10),
            (25, AchievementTypes.CreationDownloads25),
            (100, AchievementTypes.CreationDownloads100),
            (500, AchievementTypes.CreationDownloads500)
        ];

        private static readonly (int Threshold, int Type)[] CreationXpMilestones =
        [
            (100, AchievementTypes.CreationCreateXp100),
            (1_000, AchievementTypes.CreationCreateXp1000),
            (10_000, AchievementTypes.CreationCreateXp10000)
        ];

        private const int SharingTrophyDownloads = 10;

        private static int? NextMilestone(IReadOnlyList<(int Threshold, int Type)> milestones, double amount, ICollection<int> alerted)
        {
            int reached = -1, done = -1;
            for (int i = 0; i < milestones.Count; i++)
            {
                if (amount >= milestones[i].Threshold) reached = i;
                if (alerted.Contains(milestones[i].Type)) done = i;
            }
            return reached > done ? milestones[reached].Type : null;
        }

        public static void CheckPlayer(Database database, int playerId, Platform platform)
        {
            var totals = database.Users
                .AsNoTracking()
                .Where(user => user.UserId == playerId && user.PlayedMNR && !user.IsBanned && user.Username != "ufg")
                .Select(user => new
                {
                    RaceXp = user.ExperiencePoints(platform),
                    CreateXp = user.CreatorPoints(platform),
                    TotalXp = user.TotalXP(platform)
                })
                .FirstOrDefault();
            if (totals == null) return;

            var sent = database.PlayerAchievements
                .AsNoTracking()
                .Where(alert => alert.PlayerId == playerId && alert.Platform == platform && alert.PlayerCreationId == null)
                .Select(alert => new { alert.TypeId, alert.Value })
                .ToList();
            var sentTypes = sent.Select(alert => alert.TypeId).ToHashSet();

            int level = SkillConfig.Instance.GetSkillLevel((int) Math.Floor(totals.TotalXp)).Id;
            int lastAlertedLevel = sent.Where(alert => alert.TypeId == AchievementTypes.LevelUp).Max(alert => alert.Value) ?? 1;
            if (level > lastAlertedLevel)
                Alerts.Add(database, playerId, AchievementTypes.LevelUp, value: level, platform: platform);

            int? raceMilestone = NextMilestone(RaceXpMilestones, totals.RaceXp, sentTypes);
            if (raceMilestone != null)
                Alerts.Add(database, playerId, raceMilestone.Value, platform: platform);

            int slots = 0;
            foreach (var reward in SlotRewards)
            {
                if (totals.CreateXp < reward.Xp || sentTypes.Contains(reward.Type)) continue;

                Alerts.Add(database, playerId, reward.Type, value: reward.Xp, platform: platform);
                slots += reward.Slots;
            }

            if (slots > 0)
                database.Users
                    .Where(user => user.UserId == playerId)
                    .ExecuteUpdate(setters => setters.SetProperty(user => user.Quota, user => user.Quota + slots));
        }

        public static void CheckCreation(Database database, int creationId)
        {
            var creation = database.PlayerCreations
                .AsNoTracking()
                .Where(match => match.PlayerCreationId == creationId && match.IsMNR
                                && match.Type != PlayerCreationType.DELETED
                                && !match.Author.IsBanned && match.Author.Username != "ufg")
                .Select(match => new { match.PlayerId, match.Platform, match.Type, match.Downloads, match.Points })
                .FirstOrDefault();
            if (creation == null) return;

            var sentForCreation = database.PlayerAchievements
                .AsNoTracking()
                .Where(alert => alert.PlayerId == creation.PlayerId && alert.PlayerCreationId == creationId)
                .Select(alert => alert.TypeId)
                .ToHashSet();

            int? downloadMilestone = NextMilestone(DownloadMilestones, creation.Downloads, sentForCreation);
            if (downloadMilestone != null)
                Alerts.Add(database, creation.PlayerId, downloadMilestone.Value, creationId: creationId, platform: creation.Platform);

            int? xpMilestone = NextMilestone(CreationXpMilestones, creation.Points, sentForCreation);
            if (xpMilestone != null)
                Alerts.Add(database, creation.PlayerId, xpMilestone.Value, creationId: creationId, platform: creation.Platform);

            // These are technically silent 
            if (creation.Downloads >= SharingTrophyDownloads)
            {
                int? sharingType = creation.Type switch
                {
                    PlayerCreationType.KART => AchievementTypes.SharingKartsTrophy,
                    PlayerCreationType.CHARACTER => AchievementTypes.SharingModsTrophy,
                    PlayerCreationType.TRACK => AchievementTypes.SharingSplinesTrophy,
                    _ => null
                };

                if (sharingType != null && !database.PlayerAchievements.Any(alert =>
                        alert.PlayerId == creation.PlayerId && alert.TypeId == sharingType.Value))
                    Alerts.Add(database, creation.PlayerId, sharingType.Value, creationId: creationId,
                        platform: creation.Platform, relevant: false);
            }
        }

        private const int MinWinStreak = 3; // tweakable

        public static void CheckWinStreak(Database database, int playerId)
        {
            var player = database.Users
                .AsNoTracking()
                .Where(user => user.UserId == playerId && user.PlayedMNR && !user.IsBanned)
                .Select(user => new { user.WinStreak })
                .FirstOrDefault();
            if (player == null || player.WinStreak < MinWinStreak) return;

            int othersBest = database.Users
                .Where(user => user.UserId != playerId && user.PlayedMNR && !user.IsBanned)
                .Max(user => (int?) user.WinStreak) ?? 0;
            if (player.WinStreak <= othersBest) return;

            DateTime? streakStart = database.OnlineRacesFinished
                .Where(race => race.PlayerId == playerId && !race.IsWinner)
                .Max(race => (DateTime?) race.FinishedAt);

            bool alreadySent = database.PlayerAchievements.Any(alert =>
                alert.PlayerId == playerId
                && alert.TypeId == AchievementTypes.HottestWinStreak
                && (streakStart == null || alert.CreatedAt > streakStart));

            if (!alreadySent)
                Alerts.Add(database, playerId, AchievementTypes.HottestWinStreak);
        }

        private const int HotLapScoreGroup = 700;

        private const int HotLapXpMultiplier = 2; // adjust based on player count or later down the line in a config

        public static void AwardHotLap(Database database, int trackId)
        {
            var results = database.Scores
                .AsNoTracking()
                .Where(score => score.SubGroupId == HotLapScoreGroup && score.IsMNR && score.SubKeyId == trackId
                                && score.BestLapTime > 0 && !score.User.IsBanned)
                .OrderBy(score => score.BestLapTime)
                .ThenBy(score => score.UpdatedAt)
                .ThenBy(score => score.Id)
                .Select(score => new { score.PlayerId, score.Platform })
                .ToList();

            if (results.Count == 0) return;

            int topTenPercent = (int) Math.Ceiling(results.Count * 0.1);
            var rewarded = new HashSet<int>();

            for (int i = 0; i < results.Count; i++)
            {
                int place = rewarded.Count + 1;
                (int Xp, int Type) reward;
                if (place == 1) reward = (10_000, AchievementTypes.HotLapTop1);
                else if (place <= 10) reward = (1_000, AchievementTypes.HotLapTop10);
                else if (place <= topTenPercent) reward = (100, AchievementTypes.HotLapTop10Percent);
                else break;

                var result = results[i];
                if (!rewarded.Add(result.PlayerId)) continue;    // one reward per player

                database.PlayerExperiencePoints.Add(new PlayerExperiencePoint
                {
                    PlayerId = result.PlayerId,
                    Platform = result.Platform,
                    Amount = reward.Xp * HotLapXpMultiplier,
                    CreatedAt = TimeUtils.Now
                });
                database.SaveChanges();

                Alerts.Add(database, result.PlayerId, reward.Type, platform: result.Platform);
            }
        }

        private static readonly int[] Tiers = [10, 25, 100, 1000];

        private static readonly int[] RankTypes =
        [
            AchievementTypes.EnteredTop10RaceXp, AchievementTypes.EnteredTop25RaceXp,
            AchievementTypes.EnteredTop100RaceXp, AchievementTypes.EnteredTop1000RaceXp,
            AchievementTypes.FellOutOfTop10RaceXp, AchievementTypes.FellOutOfTop25RaceXp,
            AchievementTypes.FellOutOfTop100RaceXp, AchievementTypes.FellOutOfTop1000RaceXp
        ];

        private static int TierOf(int rank) => Tiers.FirstOrDefault(tier => rank <= tier);   // 0 = outside the top 1000

        private static int EnteredType(int tier) => tier switch
        {
            10 => AchievementTypes.EnteredTop10RaceXp,
            25 => AchievementTypes.EnteredTop25RaceXp,
            100 => AchievementTypes.EnteredTop100RaceXp,
            _ => AchievementTypes.EnteredTop1000RaceXp
        };

        private static int FellOutType(int tier) => tier switch
        {
            10 => AchievementTypes.FellOutOfTop10RaceXp,
            25 => AchievementTypes.FellOutOfTop25RaceXp,
            100 => AchievementTypes.FellOutOfTop100RaceXp,
            _ => AchievementTypes.FellOutOfTop1000RaceXp
        };


        private static int TierFromAlert(int type) => type switch
        {
            AchievementTypes.EnteredTop10RaceXp => 10,
            AchievementTypes.EnteredTop25RaceXp => 25,
            AchievementTypes.EnteredTop100RaceXp => 100,
            AchievementTypes.EnteredTop1000RaceXp => 1000,
            AchievementTypes.FellOutOfTop10RaceXp => 25,
            AchievementTypes.FellOutOfTop25RaceXp => 100,
            AchievementTypes.FellOutOfTop100RaceXp => 1000,
            _ => 0
        };


        public static void UpdateRankAlerts(Database database)
        {
            const Platform platform = Platform.PS3;

            bool firstRun = !database.PlayerAchievements.Any(alert => RankTypes.Contains(alert.TypeId) && alert.Platform == platform); // adding so that when first implemented not everyone gets spammed with alerts

            var ranks = database.Users
                .AsNoTracking()
                .Where(user => user.PlayedMNR && !user.IsBanned && user.Username != "ufg" && user.ExperiencePointsPS3 > 0)
                .OrderByDescending(user => user.ExperiencePointsPS3)
                .ThenBy(user => user.UserId)
                .Select(user => user.UserId)
                .Take(1000)
                .ToList()
                .Select((userId, index) => new { UserId = userId, Rank = index + 1 })
                .ToDictionary(entry => entry.UserId, entry => entry.Rank);

            var lastTiers = database.PlayerAchievements
                .AsNoTracking()
                .Where(alert => RankTypes.Contains(alert.TypeId) && alert.Platform == platform)
                .Select(alert => new { alert.Id, alert.PlayerId, alert.TypeId })
                .ToList()
                .GroupBy(alert => alert.PlayerId)
                .ToDictionary(group => group.Key, group => TierFromAlert(group.OrderByDescending(alert => alert.Id).First().TypeId));

            foreach (int playerId in ranks.Keys.Union(lastTiers.Keys).ToList())
            {
                int now = ranks.TryGetValue(playerId, out int rank) ? TierOf(rank) : 0;
                int last = lastTiers.GetValueOrDefault(playerId, 0);
                if (now == last) continue;

                bool improved = now != 0 && (last == 0 || now < last);
                int type = improved ? EnteredType(now) : FellOutType(last);

                Alerts.Add(database, playerId, type, platform: platform, read: firstRun);
            }
        }
    }
}