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
        private static readonly (int Threshold, AchievementType Type)[] RaceXpMilestones =
        [
            (10_000, AchievementType.RaceXp10000),
            (100_000, AchievementType.RaceXp100000),
            (1_000_000, AchievementType.RaceXp1000000)
        ];

        private static readonly (int Xp, AchievementType Type, int Slots)[] SlotRewards =
        [
            (1_000, AchievementType.SlotsReward1000CreateXp, 5),
            (5_000, AchievementType.SlotsReward5000CreateXp, 5),
            (10_000, AchievementType.SlotsReward10000CreateXp, 10),
            (100_000, AchievementType.SlotsReward100000CreateXp, 10),
            (250_000, AchievementType.SlotsReward250000CreateXp, 10)
        ];

        private static readonly (int Threshold, AchievementType Type)[] DownloadMilestones =
        [
            (5, AchievementType.CreationDownloads5),
            (10, AchievementType.CreationDownloads10),
            (25, AchievementType.CreationDownloads25),
            (100, AchievementType.CreationDownloads100),
            (500, AchievementType.CreationDownloads500)
        ];

        private static readonly (int Threshold, AchievementType Type)[] CreationXpMilestones =
        [
            (100, AchievementType.CreationCreateXp100),
            (1_000, AchievementType.CreationCreateXp1000),
            (10_000, AchievementType.CreationCreateXp10000)
        ];

        private const int SharingTrophyDownloads = 10;

        private static AchievementType? NextMilestone(IReadOnlyList<(int Threshold, AchievementType Type)> milestones, double amount, ICollection<AchievementType> alerted)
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
            int lastAlertedLevel = sent.Where(alert => alert.TypeId == AchievementType.LevelUp).Max(alert => alert.Value) ?? 1;
            if (level > lastAlertedLevel)
                Alerts.Add(database, playerId, AchievementType.LevelUp, value: level, platform: platform);

            AchievementType? raceMilestone = NextMilestone(RaceXpMilestones, totals.RaceXp, sentTypes);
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

            AchievementType? downloadMilestone = NextMilestone(DownloadMilestones, creation.Downloads, sentForCreation);
            if (downloadMilestone != null)
                Alerts.Add(database, creation.PlayerId, downloadMilestone.Value, creationId: creationId, platform: creation.Platform);

            AchievementType? xpMilestone = NextMilestone(CreationXpMilestones, creation.Points, sentForCreation);
            if (xpMilestone != null)
                Alerts.Add(database, creation.PlayerId, xpMilestone.Value, creationId: creationId, platform: creation.Platform);

            // These are technically silent 
            if (creation.Downloads >= SharingTrophyDownloads)
            {
                AchievementType? sharingType = creation.Type switch
                {
                    PlayerCreationType.KART => AchievementType.SharingKartsTrophy,
                    PlayerCreationType.CHARACTER => AchievementType.SharingModsTrophy,
                    PlayerCreationType.TRACK => AchievementType.SharingSplinesTrophy,
                    _ => null
                };

                if (sharingType != null && !database.PlayerAchievements.Any(alert =>
                        alert.PlayerId == creation.PlayerId && alert.TypeId == sharingType.Value))
                    Alerts.Add(database, creation.PlayerId, sharingType.Value, creationId: creationId,
                        platform: creation.Platform, relevant: false);
            }
        }

        public static void CheckWinStreak(Database database, int playerId)
        {
            var player = database.Users
                .AsNoTracking()
                .Where(user => user.UserId == playerId && user.PlayedMNR && !user.IsBanned)
                .Select(user => new { user.WinStreak })
                .FirstOrDefault();
            if (player == null || player.WinStreak < Math.Max(1, ServerConfig.Instance.MinWinStreak)) return;

            int othersBest = database.Users
                .Where(user => user.UserId != playerId && user.PlayedMNR && !user.IsBanned)
                .Max(user => (int?) user.WinStreak) ?? 0;
            if (player.WinStreak <= othersBest) return;

            DateTime? streakStart = database.OnlineRacesFinished
                .Where(race => race.PlayerId == playerId && !race.IsWinner)
                .Max(race => (DateTime?) race.FinishedAt);

            bool alreadySent = database.PlayerAchievements.Any(alert =>
                alert.PlayerId == playerId
                && alert.TypeId == AchievementType.HottestWinStreak
                && (streakStart == null || alert.CreatedAt > streakStart));

            if (!alreadySent)
                Alerts.Add(database, playerId, AchievementType.HottestWinStreak);
        }

        private const int HotLapScoreGroup = 700;


        public static void AwardHotLap(Database database, int trackId)
        {
            // step back to award based on previous results, making sure we are in the previous day
            DateTime dayStart = TimeUtils.Now.AddHours(-12).Date;
            DateTime dayEnd = dayStart.AddDays(1);

            var results = database.Scores
                .AsNoTracking()
                .Where(score => score.SubGroupId == HotLapScoreGroup && score.IsMNR && score.SubKeyId == trackId
                        && score.CreatedAt >= dayStart && score.CreatedAt < dayEnd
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
                (int Xp, AchievementType Type) reward;
                if (place == 1) reward = (10_000, AchievementType.HotLapTop1);
                else if (place <= 10) reward = (1_000, AchievementType.HotLapTop10);
                else if (place <= topTenPercent) reward = (100, AchievementType.HotLapTop10Percent);
                else break;

                var result = results[i];
                if (!rewarded.Add(result.PlayerId)) continue;    // one reward per player

                database.PlayerExperiencePoints.Add(new PlayerExperiencePoint
                {
                    PlayerId = result.PlayerId,
                    Platform = result.Platform,
                    Amount = reward.Xp * Math.Max(0, ServerConfig.Instance.HotLapXpMultiplier),
                    CreatedAt = TimeUtils.Now
                });
                database.SaveChanges();

                Alerts.Add(database, result.PlayerId, reward.Type, platform: result.Platform);
            }
        }

        private static readonly int[] Tiers = [10, 25, 100, 1000];

        private static readonly AchievementType[] RankTypes =
        [
            AchievementType.EnteredTop10RaceXp, AchievementType.EnteredTop25RaceXp,
            AchievementType.EnteredTop100RaceXp, AchievementType.EnteredTop1000RaceXp,
            AchievementType.FellOutOfTop10RaceXp, AchievementType.FellOutOfTop25RaceXp,
            AchievementType.FellOutOfTop100RaceXp, AchievementType.FellOutOfTop1000RaceXp
        ];

        private static int TierOf(int rank) => Tiers.FirstOrDefault(tier => rank <= tier);   // 0 = outside the top 1000

        private static AchievementType EnteredType(int tier) => tier switch
        {
            10 => AchievementType.EnteredTop10RaceXp,
            25 => AchievementType.EnteredTop25RaceXp,
            100 => AchievementType.EnteredTop100RaceXp,
            _ => AchievementType.EnteredTop1000RaceXp
        };

        private static AchievementType FellOutType(int tier) => tier switch
        {
            10 => AchievementType.FellOutOfTop10RaceXp,
            25 => AchievementType.FellOutOfTop25RaceXp,
            100 => AchievementType.FellOutOfTop100RaceXp,
            _ => AchievementType.FellOutOfTop1000RaceXp
        };


        private static int TierFromAlert(AchievementType type) => type switch
        {
            AchievementType.EnteredTop10RaceXp => 10,
            AchievementType.EnteredTop25RaceXp => 25,
            AchievementType.EnteredTop100RaceXp => 100,
            AchievementType.EnteredTop1000RaceXp => 1000,
            AchievementType.FellOutOfTop10RaceXp => 25,
            AchievementType.FellOutOfTop25RaceXp => 100,
            AchievementType.FellOutOfTop100RaceXp => 1000,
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
                AchievementType type = improved ? EnteredType(now) : FellOutType(last);

                Alerts.Add(database, playerId, type, platform: platform, read: firstRun);
            }
        }
    }
}