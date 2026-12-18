using GameServer.Implementation.Common;
using GameServer.Models.Config;
using GameServer.Models.PlayerData.PlayerCreations;
using GameServer.Models.Response;
using GameServer.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameServer.Controllers.Api
{
    [ApiController]
    public class HotlapApiController(Database database) : Controller
    {
        private const int HotlapSubGroupId = 700;
        
        [HttpGet]
        [Route("/api/hotlap")]
        public IActionResult GetHotlap([FromQuery] int max = 10)
        {
            max = Math.Clamp(max, 0, 10);

            HotLapData hotlap = ContentUpdates.ReadHotlapData();
            if (hotlap == null)
                return NotFound(new { error = "error_no_hotlap_file" });

            PlayerCreationData track = database.PlayerCreations
                .AsNoTracking()
                .Include(c => c.Author)
                .Include(c => c.RatingsData)
                .FirstOrDefault(c => c.PlayerCreationId == hotlap.TrackId);

            if (track == null)
                return NotFound(new { error = "error_creation_not_found", trackId = hotlap.TrackId });

            var dto = new HotlapSnapshotDto
            {
                track = new HotlapTrackDto
                {
                    id = track.PlayerCreationId,
                    name = track.Name,
                    rating = track.StarRating,
                    creatorId = track.Author?.UserId,
                    creatorUsername = track.Author?.Username
                },
                resetInSeconds = (int)TimeUtils.UntilNextDay.TotalSeconds,
                topTimes = max == 0 ? new List<HotlapTimeDto>() : GetTopTimes(track.PlayerCreationId, TimeUtils.DayStart, max)
            };

            return Ok(dto);
        }

        [HttpGet]
        [Route("/api/hotlap/previous")]
        public IActionResult GetPreviousHotlap([FromQuery] int max = 10)
        {
            max = Math.Clamp(max, 0, 10);

            HotLapData hotlap = ContentUpdates.ReadHotlapData();
            if (hotlap == null)
                return NotFound(new { error = "error_no_hotlap_file" });

            HotLapHistoryEntry previousHotlap = hotlap.History?
                .OrderByDescending(entry => entry.EndedAt)
                .FirstOrDefault();

            if (previousHotlap == null)
                return NotFound(new { error = "error_no_previous_hotlap" });

            PlayerCreationData track = database.PlayerCreations
                .AsNoTracking()
                .Include(c => c.Author)
                .Include(c => c.RatingsData)
                .FirstOrDefault(c => c.PlayerCreationId == previousHotlap.TrackId);

            if (track == null || track.Type == PlayerCreationType.DELETED)
                return NotFound(new { error = "error_creation_not_found", trackId = previousHotlap.TrackId });

            var dto = new HotlapPreviousDto
            {
                track = new HotlapTrackDto
                {
                    id = track.PlayerCreationId,
                    name = track.Name,
                    rating = track.StarRating,
                    creatorId = track.Author?.UserId,
                    creatorUsername = track.Author?.Username
                },
                endedAt = new DateTimeOffset(previousHotlap.EndedAt),
                topTimes = max == 0
                    ? new List<HotlapTimeDto>()
                    : GetTopTimes(track.PlayerCreationId, TimeUtils.YesterdayStart, max)
            };

            return Ok(dto);
        }

        private List<HotlapTimeDto> GetTopTimes(int trackId, DateTime day, int limit)
        {
            var rows = database.Scores
                .AsNoTracking()
                .Include(s => s.User)
                .Where(s => s.IsMNR
                    && s.SubGroupId == HotlapSubGroupId
                    && s.SubKeyId == trackId
                    && s.UpdatedAt >= day
                    && s.UpdatedAt < day.AddDays(1))
                .OrderBy(s => s.BestLapTime)
                .ThenBy(s => s.UpdatedAt)
                .ThenBy(s => s.Id)
                .Take(limit)
                .Select(s => new { 
                    s.PlayerId, 
                    s.Id,
                    s.User.Username, 
                    s.BestLapTime, 
                    s.UpdatedAt
                })
                .ToList();

            var result = new List<HotlapTimeDto>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                result.Add(new HotlapTimeDto
                {
                    rank = i + 1,
                    scoreId = r.Id,
                    playerId = r.PlayerId,
                    playerUsername = r.Username,
                    bestLapTime = r.BestLapTime,
                    updatedAt = r.UpdatedAt
                });
            }

            return result;
        }

        protected override void Dispose(bool disposing)
        {
            database.Dispose();
            base.Dispose(disposing);
        }
    }
}