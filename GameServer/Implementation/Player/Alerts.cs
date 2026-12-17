using System;
using System.Collections.Generic;
using System.Linq;
using GameServer.Models;
using GameServer.Models.PlayerData;
using GameServer.Models.Response;
using GameServer.Models.Config;
using GameServer.Utils;
using Microsoft.EntityFrameworkCore;

namespace GameServer.Implementation.Player
{
    public static class Alerts
    {
        private const int BackgroundCheckPageSize = 50;

        private const string DateFormat = "yyyy-MM-ddTHH:mm:sszzz";

        public static string GetAlerts(Database database, SessionData session, int page, int per_page)
        {
            var list = new List<Achievement>();
            int total = 0;

            if (session?.User != null && session.IsMNR)
            {
                if (page < 1) page = 1;
                if (per_page < 1) per_page = BackgroundCheckPageSize;

                var query = database.PlayerAchievements
                    .Where(alert => alert.PlayerId == session.UserId && alert.Platform == session.Platform
                                    && alert.IsMNR == session.IsMNR)
                    .OrderByDescending(alert => alert.CreatedAt)
                    .ThenByDescending(alert => alert.Id);

                int pageStart = PageCalculator.GetPageStart(page, per_page);
                var alerts = query.Skip(pageStart).Take(per_page).ToList();
                total = alerts.Count;

                var creationIds = alerts
                    .Where(alert => alert.PlayerCreationId != null)
                    .Select(alert => alert.PlayerCreationId.Value)
                    .Distinct()
                    .ToList();
                var creationNames = database.PlayerCreations
                    .AsNoTracking()
                    .Where(creation => creationIds.Contains(creation.PlayerCreationId))
                    .Select(creation => new { creation.PlayerCreationId, creation.Name })
                    .ToDictionary(creation => creation.PlayerCreationId, creation => creation.Name);

                DateTime now = TimeUtils.Now;
                foreach (var alert in alerts)
                {
                    string creationName = "";
                    if (alert.PlayerCreationId != null)
                        creationNames.TryGetValue(alert.PlayerCreationId.Value, out creationName);

                    list.Add(new Achievement
                    {
                        id = alert.Id,
                        achievement_type_id = (int)alert.TypeId,
                        player_id = alert.PlayerId,
                        player_creation_id = alert.PlayerCreationId?.ToString() ?? "",
                        player_creation_name = creationName ?? "",
                        value = alert.Value?.ToString() ?? "",
                        has_read = alert.HasRead,
                        relevant = alert.Relevant,
                        created_at = alert.CreatedAt.ToString(DateFormat),
                        updated_at = alert.UpdatedAt.ToString(DateFormat)
                    });
                }

                if (per_page == BackgroundCheckPageSize)
                {
                    var delivered = alerts.Where(alert => !alert.HasRead).ToList();
                    foreach (var alert in delivered)
                    {
                        alert.HasRead = true;
                        alert.UpdatedAt = now;
                    }

                    if (delivered.Count > 0)
                        database.SaveChanges();
                }
            }

            var resp = new Response<List<Achievements>>
            {
                status = new ResponseStatus { id = 0, message = "Successful completion" },
                response = [new Achievements { total = total, AchievementList = list }]
            };
            return resp.Serialize();
        }

        public static void Add(Database database, int playerId, AchievementType typeId, int? value = null, int? creationId = null,
            Platform platform = Platform.PS3, bool relevant = true, bool read = false, bool isMNR = true)
        {
            DateTime now = TimeUtils.Now;
            database.PlayerAchievements.Add(new PlayerAchievement
            {
                PlayerId = playerId,
                TypeId = typeId,
                Value = value,
                PlayerCreationId = creationId,
                Platform = platform,
                IsMNR = isMNR,
                HasRead = read,
                Relevant = relevant,
                CreatedAt = now,
                UpdatedAt = now
            });
            database.SaveChanges();
        }
    }
}