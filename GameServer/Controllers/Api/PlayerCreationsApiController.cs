using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using GameServer.Implementation.Common;
using GameServer.Models.PlayerData;
using GameServer.Models.PlayerData.PlayerCreations;
using GameServer.Utils;
using GameServer.Models.Request;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GameServer.Controllers.Api
{
    public class PlayerCreationsApiController(Database database) : Controller
    {
        [HttpGet]
        [Route("/api/creationcount")]
        public IActionResult GetCreationCount()
        {
            var q = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.Type != PlayerCreationType.DELETED 
                && x.Type != PlayerCreationType.STORY
                && x.Type != PlayerCreationType.PLANET
                && x.ModerationStatus != ModerationStatus.BANNED
                && x.ModerationStatus != ModerationStatus.ILLEGAL);

            var total = q.Count();

            var lbpkTypeCounts = q
                .Where(x => !x.IsMNR)
                .GroupBy(x => x.Type)
                .Select(g => new
                {
                    Type = g.Key,
                    Count = g.Count()
                })
                .ToList()
                .ToDictionary(
                    g => g.Type.ToString(),
                    g => g.Count
                );

            var mnrRows = q
                .Where(x => x.IsMNR)
                .GroupBy(x => new { x.Platform, x.Type })
                .Select(g => new
                {
                    Platform = g.Key.Platform,
                    Type = g.Key.Type,
                    Count = g.Count()
                })
                .ToList();

            var mnrPlatformCounts = mnrRows
                .GroupBy(x => x.Platform)
                .ToDictionary(
                    g => g.Key.ToString(),
                    g => g.ToDictionary(
                        x => x.Type.ToString(),
                        x => x.Count
                    )
                );

            var lbpkTotal = q.Count(x => !x.IsMNR);
            var mnrPS3Total = q.Count(x => x.IsMNR && x.Platform == Platform.PS3);
            var mnrPSPTotal = q.Count(x => x.IsMNR && x.Platform == Platform.PSP);
            var mnrPSVTotal = q.Count(x => x.IsMNR && x.Platform == Platform.PSV);

            return Json(new
            {
                total,
                totalLBPK = lbpkTotal,
                totalMNRPS3 = mnrPS3Total,
                totalMNRPSP = mnrPSPTotal,
                totalMNRPSV = mnrPSVTotal,
                lbpk = lbpkTypeCounts,
                mnr = mnrPlatformCounts
            });
        }

        [HttpGet]
        [Route("/api/creation/{id}")]
        public IActionResult GetCreationById(int id)
        {
            var creation = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.PlayerCreationId == id
                && x.Type != PlayerCreationType.DELETED
                && x.Type != PlayerCreationType.STORY)
                .Select(x => new
                {
                    x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    rating = x.RatingsData.Count != 0 ? (float?)x.RatingsData.Average(r => r.Rating) : 0,
                    x.Hearts,
                    x.Author.UserId,
                    x.Author.Username,
                    x.Type,
                    x.Tags,
                    x.Platform,
                    x.IsMNR,
                    ModerationStatus = x.ModerationStatus == 0 ? "APPROVED" : x.ModerationStatus.ToString(),
                    x.CreatedAt,
                    pointsAllTime = x.Points,
                    pointsThisWeek = x.PointsThisWeek,
                    pointsLastWeek = x.PointsLastWeek,
                    downloadsAllTime = x.Downloads,
                    downloadsThisWeek = x.DownloadsThisWeek,
                    downloadsLastWeek = x.DownloadsLastWeek,
                    viewsAllTime = x.Views,
                    viewsThisWeek = x.ViewsThisWeek,
                    viewsLastWeek = x.ViewsLastWeek,
                    recordBestLapTime = x.Type == PlayerCreationType.TRACK && x.IsMNR
                        ? x.Scores.Where(s => s.SubGroupId == 703).OrderBy(s => s.BestLapTime).Select(s => (float?)s.BestLapTime).FirstOrDefault()
                        : null,
                    recordScore = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.Points)
                        : null,
                    recordFinishTime = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.FinishTime)
                        : null,
                    recordLongestDrift = x.LongestDrift,
                    recordLongestHangTime = x.LongestHangTime
                })
                .FirstOrDefault();

            if (creation == null)
                return NotFound(new { error = "error_creation_not_found"});

            return Json(new
            {
                creation.PlayerCreationId,
                creation.Name,
                creation.Description,
                rating = (creation.rating ?? 0).ToString("0.0", CultureInfo.InvariantCulture),
                hearts = creation.Hearts,
                creatorUserId = creation.UserId,
                creatorUsername = creation.Username,
                Type = creation.Type.ToString(),
                creation.Tags,
                Platform = creation.Platform.ToString(),
                creation.IsMNR,
                creation.ModerationStatus,
                creation.CreatedAt,
                points = new
                {
                    all_time = creation.pointsAllTime,
                    this_week = creation.pointsThisWeek,
                    last_week = creation.pointsLastWeek
                },
                downloads = new
                {
                    all_time = creation.downloadsAllTime,
                    this_week = creation.downloadsThisWeek,
                    last_week = creation.downloadsLastWeek
                },
                views = new
                {
                    all_time = creation.viewsAllTime,
                    this_week = creation.viewsThisWeek,
                    last_week = creation.viewsLastWeek
                },
                records = creation.Type == PlayerCreationType.TRACK
                    ? creation.IsMNR
                        ? (object)new { bestLapTime = creation.recordBestLapTime, longestDrift = creation.recordLongestDrift, longestHangTime = creation.recordLongestHangTime }
                        : new { score = creation.recordScore, finishTime = creation.recordFinishTime }
                    : null
            });
        }

        [HttpGet]
        [Route("api/creations/search")]
        public IActionResult SearchCreations(string query, 
            PlayerCreationType? type, 
            Platform? platform, 
            bool? isMnr, 
            int page = 1, int perPage = 10, SortOrder? sortOrder = null)
        {
            if (page < 1) page = 1;
            if (perPage < 1) perPage = 10;
            if (perPage > 10) perPage = 10;

            var q = database.PlayerCreations
                .AsNoTracking()
                .Where(x =>
                    (x.Type == PlayerCreationType.CHARACTER
                    || x.Type == PlayerCreationType.KART
                    || x.Type == PlayerCreationType.TRACK)
                    && x.ModerationStatus != ModerationStatus.BANNED
                    && x.ModerationStatus != ModerationStatus.ILLEGAL);

            if (type.HasValue)
            {
                q = q.Where(x => x.Type == type.Value);
            }

            if (platform.HasValue)
            {
                q = q.Where(x => x.Platform == platform.Value);
            }

            if (isMnr.HasValue)
            {
                q = q.Where(x => x.IsMNR == isMnr.Value);
            }
            
            if (!string.IsNullOrEmpty(query))
            {
                q = q.Where(x => x.Name.Contains(query) || x.Author.Username.Contains(query));
            }

            var total = q.Count();
            var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                ? q.OrderBy(x => x.CreatedAt)
                : q.OrderByDescending(x => x.CreatedAt);

            var creations = orderedQuery
                .Skip((page - 1) * perPage)
                .Take(perPage)
                .Select(x => new
                {
                    x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    rating = x.RatingsData.Count != 0 ? (float?)x.RatingsData.Average(r => r.Rating) : 0,
                    x.Hearts,
                    x.Author.UserId,
                    x.Author.Username,
                    x.Type,
                    x.Tags,
                    x.Platform,
                    x.IsMNR,
                    x.CreatedAt,
                    pointsAllTime = x.Points,
                    pointsThisWeek = x.PointsThisWeek,
                    pointsLastWeek = x.PointsLastWeek,
                    downloadsAllTime = x.Downloads,
                    downloadsThisWeek = x.DownloadsThisWeek,
                    downloadsLastWeek = x.DownloadsLastWeek,
                    viewsAllTime = x.Views,
                    viewsThisWeek = x.ViewsThisWeek,
                    viewsLastWeek = x.ViewsLastWeek,
                    recordBestLapTime = x.Type == PlayerCreationType.TRACK && x.IsMNR
                        ? x.Scores.Where(s => s.SubGroupId == 703).OrderBy(s => s.BestLapTime).Select(s => (float?)s.BestLapTime).FirstOrDefault()
                        : null,
                    recordScore = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.Points)
                        : null,
                    recordFinishTime = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.FinishTime)
                        : null,
                    recordLongestDrift = x.LongestDrift,
                    recordLongestHangTime = x.LongestHangTime
                })
                .ToList();

            if (creations.Count == 0)
                return NotFound(new { error = "error_creation_not_found"});

            return Json(new {
                total,
                creations = creations.Select(x => new
                {
                    x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    rating = (x.rating ?? 0).ToString("0.0", CultureInfo.InvariantCulture),
                    hearts = x.Hearts,
                    creatorUserId = x.UserId,
                    creatorUsername = x.Username,
                    Type = x.Type.ToString(),
                    x.Tags,
                    Platform = x.Platform.ToString(),
                    x.IsMNR,
                    x.CreatedAt,
                    points = new
                    {
                        all_time = x.pointsAllTime,
                        this_week = x.pointsThisWeek,
                        last_week = x.pointsLastWeek
                    },
                    downloads = new
                    {
                        all_time = x.downloadsAllTime,
                        this_week = x.downloadsThisWeek,
                        last_week = x.downloadsLastWeek
                    },
                    views = new
                    {
                        all_time = x.viewsAllTime,
                        this_week = x.viewsThisWeek,
                        last_week = x.viewsLastWeek
                    },
                    records = x.Type == PlayerCreationType.TRACK
                        ? x.IsMNR
                            ? (object)new { bestLapTime = x.recordBestLapTime, longestDrift = x.recordLongestDrift, longestHangTime = x.recordLongestHangTime }
                            : new { score = x.recordScore, finishTime = x.recordFinishTime }
                        : null
                })
            });
        }

        [HttpGet]
        [Route("/api/creations/{username}")]
        public IActionResult GetCreationsByUsername(string username, 
            PlayerCreationType? type, Platform? platform, bool? isMnr, 
            int page = 1, int perPage = 10, SortOrder? sortOrder = null)
        {
            if (page < 1) page = 1;
            if (perPage < 1) perPage = 10;
            if (perPage > 10) perPage = 10;

            var q = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.Author.Username == username
                && (x.Type == PlayerCreationType.CHARACTER
                || x.Type == PlayerCreationType.KART
                || x.Type == PlayerCreationType.TRACK)
                && x.ModerationStatus != ModerationStatus.BANNED
                && x.ModerationStatus != ModerationStatus.ILLEGAL);

            if (isMnr.HasValue)
            {
                q = q.Where(x => x.IsMNR == isMnr.Value);
            }

            if (type.HasValue)
            {
                q = q.Where(x => x.Type == type.Value);
            }

            if (platform.HasValue)
            {
                q = q.Where(x => x.Platform == platform.Value);
            }

            var total = q.Count();
            var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                ? q.OrderBy(x => x.CreatedAt)
                : q.OrderByDescending(x => x.CreatedAt);

            var creations = orderedQuery
                .Skip((page - 1) * perPage)
                .Take(perPage)
                .Select(x => new
                {
                    x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    rating = x.RatingsData.Count != 0 ? (float?)x.RatingsData.Average(r => r.Rating) : 0,
                    x.Hearts,
                    x.Author.UserId,
                    x.Author.Username,
                    x.Type,
                    x.Tags,
                    x.Platform,
                    x.IsMNR,
                    x.CreatedAt,
                    pointsAllTime = x.PointsData.Sum(p => p.Amount),
                    pointsThisWeek = x.PointsData.Where(p => p.CreatedAt >= TimeUtils.ThisWeekStart).Sum(p => p.Amount),
                    pointsLastWeek = x.PointsData.Where(p => p.CreatedAt >= TimeUtils.LastWeekStart && p.CreatedAt < TimeUtils.ThisWeekStart).Sum(p => p.Amount),
                    downloadsAllTime = x.DownloadsData.Count,
                    downloadsThisWeek = x.DownloadsData.Count(d => d.DownloadedAt >= TimeUtils.ThisWeekStart),
                    downloadsLastWeek = x.DownloadsData.Count(d => d.DownloadedAt >= TimeUtils.LastWeekStart && d.DownloadedAt < TimeUtils.ThisWeekStart),
                    viewsAllTime = x.ViewsData.Count,
                    viewsThisWeek = x.ViewsData.Count(v => v.ViewedAt >= TimeUtils.ThisWeekStart),
                    viewsLastWeek = x.ViewsData.Count(v => v.ViewedAt >= TimeUtils.LastWeekStart && v.ViewedAt < TimeUtils.ThisWeekStart),
                    recordBestLapTime = x.Type == PlayerCreationType.TRACK && x.IsMNR
                        ? x.Scores.Where(s => s.SubGroupId == 703).OrderBy(s => s.BestLapTime).Select(s => (float?)s.BestLapTime).FirstOrDefault()
                        : null,
                    recordScore = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.Points)
                        : null,
                    recordFinishTime = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.FinishTime)
                        : null,
                    recordLongestDrift = x.LongestDrift,
                    recordLongestHangTime = x.LongestHangTime
                })
                .ToList();

            if (creations.Count == 0)
                return NotFound(new { error = "error_player_not_found"});

            return Json(new {
                total,
                creations = creations.Select(x => new
                {
                    x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    rating = (x.rating ?? 0).ToString("0.0", CultureInfo.InvariantCulture),
                    hearts = x.Hearts,
                    creatorUserId = x.UserId,
                    creatorUsername = x.Username,
                    Type = x.Type.ToString(),
                    x.Tags,
                    Platform = x.Platform.ToString(),
                    x.IsMNR,
                    x.CreatedAt,
                    points = new
                    {
                        all_time = x.pointsAllTime,
                        this_week = x.pointsThisWeek,
                        last_week = x.pointsLastWeek
                    },
                    downloads = new
                    {
                        all_time = x.downloadsAllTime,
                        this_week = x.downloadsThisWeek,
                        last_week = x.downloadsLastWeek
                    },
                    views = new
                    {
                        all_time = x.viewsAllTime,
                        this_week = x.viewsThisWeek,
                        last_week = x.viewsLastWeek
                    },
                    records = x.Type == PlayerCreationType.TRACK
                        ? x.IsMNR
                            ? (object)new { bestLapTime = x.recordBestLapTime, longestDrift = x.recordLongestDrift, longestHangTime = x.recordLongestHangTime }
                            : new { score = x.recordScore, finishTime = x.recordFinishTime }
                        : null
                })
            });
        }

        [HttpGet]
        [Route("/api/creation/{id}/comments")]
        public IActionResult GetCreationComments(int id, int page = 1, int perPage = 10, SortOrder? sortOrder = null)
        {
            if (page < 1) page = 1;
            if (perPage < 1) perPage = 10;
            if (perPage > 10) perPage = 10;

            var creation = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.PlayerCreationId == id)
                .Select(x => new { x.IsMNR })
                .FirstOrDefault();

            if (creation == null)
                return NotFound(new { error = "error_creation_not_found" });

            if (creation.IsMNR)
            {
                var baseQuery = database.PlayerCreationRatings
                    .AsNoTracking()
                    .Where(x => x.PlayerCreationId == id && x.Comment != null && x.Comment != "");

                var total = baseQuery.Count();
                var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                    ? baseQuery.OrderBy(x => x.RatedAt)
                    : baseQuery.OrderByDescending(x => x.RatedAt);

                var comments = orderedQuery
                    .Skip((page - 1) * perPage)
                    .Take(perPage)
                    .Select(x => new
                    {
                        x.Id,
                        x.Comment,
                        CreatedAt = x.RatedAt,
                        x.Player.Username
                    })
                    .ToList();

                return Json(new { total, comments });
            }
            else
            {
                var baseQuery = database.PlayerCreationComments
                    .AsNoTracking()
                    .Where(x => x.PlayerCreationId == id);

                var total = baseQuery.Count();
                var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                    ? baseQuery.OrderBy(x => x.CreatedAt)
                    : baseQuery.OrderByDescending(x => x.CreatedAt);

                var comments = orderedQuery
                    .Skip((page - 1) * perPage)
                    .Take(perPage)
                    .Select(x => new
                    {
                        x.Id,
                        comment = x.Body,
                        x.CreatedAt,
                        x.Player.UserId,
                        x.Player.Username
                    })
                    .ToList();

                return Json(new { total, comments });
            }
        }

        [HttpGet]
        [Route("/api/topmods")]
        public IActionResult GetTopMods([FromQuery] Platform platform = Platform.PS3)
        {
            return TopCreations(PlayerCreationType.CHARACTER, platform);
        }

        [HttpGet]
        [Route("/api/topkarts")]
        public IActionResult GetTopKarts([FromQuery] Platform platform = Platform.PS3)
        {
            return TopCreations(PlayerCreationType.KART, platform);
        }

        [HttpGet]
        [Route("/api/toptracks")]
        public IActionResult GetTopTracks([FromQuery] Platform platform = Platform.PS3)
        {
            return TopCreations(PlayerCreationType.TRACK, platform);
        }

        [HttpGet]
        [Route("/api/mosthearted")]
        public IActionResult GetMostHeartedTracks([FromQuery] Platform platform = Platform.PS3, SortOrder? sortOrder = null)
        {
            var query = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.Platform == platform
                    && !x.IsMNR
                    && x.Type == PlayerCreationType.TRACK
                    && x.ModerationStatus != ModerationStatus.BANNED
                    && x.ModerationStatus != ModerationStatus.ILLEGAL);

            var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                ? query.OrderBy(x => x.Hearts).ThenBy(x => x.CreatedAt)
                : query.OrderByDescending(x => x.Hearts).ThenByDescending(x => x.CreatedAt);

            var total = orderedQuery.Count();

            var creations = orderedQuery
                .Take(5)
                .Select(x => new
                {
                    id = x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    x.Type,
                    creatorUserId = x.Author.UserId,
                    creatorUsername = x.Author.Username,
                    platform = x.Platform.ToString(),
                    x.Tags,
                    x.CreatedAt,
                    x.UpdatedAt,
                    hearts = x.Hearts,
                    rating = x.RatingUp,
                    racesStarted = x.RacesStarted,
                    recordScore = x.Scores.Max(s => (float?)s.Points),
                    recordFinishTime = x.Scores.Max(s => (float?)s.FinishTime),
                })
                .ToList();

            return Json(creations.Select(x => new
            {
                x.id,
                x.Name,
                x.Description,
                Type = x.Type.ToString(),
                x.creatorUserId,
                x.creatorUsername,
                x.platform,
                x.Tags,
                x.CreatedAt,
                x.UpdatedAt,
                x.hearts,
                x.rating,
                x.racesStarted,
                records = new
                {
                    score = x.recordScore,
                    finishTime = x.recordFinishTime
                }
            }));
        }

        [HttpGet]
        [Route("/api/teampicks")]
        public IActionResult GetTeamPicks(int page = 1, int perPage = 10, SortOrder? sortOrder = null)
        {
            var query = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.IsTeamPick
                    && x.Type == PlayerCreationType.TRACK
                    && x.ModerationStatus != ModerationStatus.BANNED
                    && x.ModerationStatus != ModerationStatus.ILLEGAL);

            var orderedQuery = ((sortOrder ?? SortOrder.desc) == SortOrder.asc)
                ? query.OrderBy(x => x.UpdatedAt)
                : query.OrderByDescending(x => x.UpdatedAt);

            var total = orderedQuery.Count();

            var creations = orderedQuery
                .Skip((page - 1) * perPage)
                .Take(perPage)
                .Select(x => new
                {
                    id = x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    Type = x.Type.ToString(),
                    creatorUserId = x.Author.UserId,
                    creatorUsername = x.Author.Username,
                    platform = x.Platform.ToString(),
                    isMnr = x.IsMNR,
                    x.Tags,
                    x.CreatedAt,
                    x.UpdatedAt,
                    hearts = x.Hearts,
                })
                .ToList();

            return Json(new
            {
                total,
                creations
            });
        }

        [HttpGet]
        [Route("/api/ranked_pool")]
        public IActionResult GetRankedPool(bool weekend = false, int page = 1, int perPage = 10)
        {
            if (page <= 0)
                page = 1;
            if (perPage <= 0)
                perPage = 10;

            var pool = ContentUpdates.ReadRankedPoolData();

            if (pool == null)
                return NotFound(new { error = "error_no_ranked_pool_file" });

            var list = pool.GetList(weekend);
            var pageIds = list
                .Skip(PageCalculator.GetPageStart(page, perPage))
                .Take(perPage)
                .ToList();

            var infos = database.PlayerCreations
                .AsNoTracking()
                .Where(x => pageIds.Contains(x.PlayerCreationId))
                .Select(x => new
                {
                    id = x.PlayerCreationId,
                    name = x.Name,
                    creatorUserId = x.PlayerId,
                    username = x.Author.Username,
                    x.StarRating
                })
                .ToList()
                .ToDictionary(info => info.id);

            var entries = pageIds
                .Select(id => infos[id])
                .ToList();

            return Json(new
            {
                total = list.Count,
                page = entries,
                weekendActive = pool.IsWeekendActive(DateTime.UtcNow)
            });
        }

        private IActionResult TopCreations(
            PlayerCreationType playerCreationType,
            Platform platform)
        {
            var query = database.PlayerCreations
                .AsNoTracking()
                .Where(x => x.Platform == platform
                    && x.IsMNR
                    && x.Type == playerCreationType
                    && x.Type != PlayerCreationType.DELETED
                    && x.Type != PlayerCreationType.STORY
                    && x.ModerationStatus != ModerationStatus.BANNED
                    && x.ModerationStatus != ModerationStatus.ILLEGAL);

            var total = query.Count();
            List<int> topTrackIds = null;
            if (playerCreationType == PlayerCreationType.TRACK)
            {
                var today = TimeUtils.DayStart;
                var yesterday = TimeUtils.YesterdayStart;
                var hotLapTracks = new HashSet<int>();
                var hotlap = ContentUpdates.ReadHotlapData();
                if (hotlap != null)
                {
                    hotLapTracks.Add(hotlap.TrackId);
                    foreach (var past in hotlap.History ?? [])
                        if (past.EndedAt >= yesterday.AddMinutes(5))
                            hotLapTracks.Add(past.TrackId);
                }

                var racesYesterday = database.PlayerCreationRacesStarted
                    .Where(race => race.StartedAt >= yesterday && race.StartedAt < today)
                    .GroupBy(race => race.PlayerCreationId)
                    .Select(group => new { Id = group.Key, Races = group.Count() })
                    .ToDictionary(entry => entry.Id, entry => entry.Races);
                var racedIds = racesYesterday.Keys.Where(id => !hotLapTracks.Contains(id)).ToList();

                topTrackIds = query
                    .Where(match => racedIds.Contains(match.PlayerCreationId))
                    .ToList()
                    .OrderByDescending(match => racesYesterday[match.PlayerCreationId])
                    .ThenByDescending(match => match.Downloads)
                    .ThenBy(match => match.PlayerCreationId)
                    .Take(5)
                    .Select(match => match.PlayerCreationId)
                    .ToList();
                query = query.Where(x => topTrackIds.Contains(x.PlayerCreationId));
            }
            else
            {
                query = query.OrderByDescending(x => x.PointsYesterday)
                    .ThenByDescending(x => x.Downloads)
                    .ThenBy(x => x.PlayerCreationId);
            }

            var creations = query
                .Take(5)
                .Select(x => new
                {
                    id = x.PlayerCreationId,
                    x.Name,
                    x.Description,
                    x.Type,
                    creatorUserId = x.Author.UserId,
                    creatorUsername = x.Author.Username,
                    platform = x.Platform.ToString(),
                    isMnr = x.IsMNR,
                    x.Tags,
                    x.CreatedAt,
                    x.UpdatedAt,
                    pointsYesterday = x.PointsYesterday,
                    points = x.Points,
                    pointsThisWeek = x.PointsThisWeek,
                    pointsLastWeek = x.PointsLastWeek,
                    downloads = x.Downloads,
                    downloadsThisWeek = x.DownloadsThisWeek,
                    downloadsLastWeek = x.DownloadsLastWeek,
                    views = x.Views,
                    viewsThisWeek = x.ViewsThisWeek,
                    viewsLastWeek = x.ViewsLastWeek,
                    hearts = x.Hearts,
                    racesStarted = x.RacesStarted,
                    longestDrift = x.LongestDrift,
                    longestHangTime = x.LongestHangTime,
                    recordBestLapTime = x.Type == PlayerCreationType.TRACK && x.IsMNR
                        ? x.Scores.Where(s => s.SubGroupId == 703).OrderBy(s => s.BestLapTime).Select(s => (float?)s.BestLapTime).FirstOrDefault()
                        : null,
                    recordScore = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.Points)
                        : null,
                    recordFinishTime = x.Type == PlayerCreationType.TRACK && !x.IsMNR
                        ? x.Scores.Max(s => (float?)s.FinishTime)
                        : null,
                    ratingValue = x.RatingsData.Count != 0 ? (float?)x.RatingsData.Average(r => r.Rating) : 0
                })
                .ToList();

            if (topTrackIds != null)
                creations = creations.OrderBy(x => topTrackIds.IndexOf(x.id)).ToList();

            return Json(creations.Select(x => new
            {
                x.id,
                x.Name,
                x.Description,
                Type = x.Type.ToString(),
                x.creatorUserId,
                x.creatorUsername,
                x.platform,
                x.isMnr,
                x.Tags,
                x.CreatedAt,
                x.UpdatedAt,
                x.hearts,
                x.racesStarted,
                x.longestDrift,
                x.longestHangTime,
                points = new
                {
                    yesterday = x.pointsYesterday,
                    all_time = x.points,
                    this_week = x.pointsThisWeek,
                    last_week = x.pointsLastWeek
                },
                downloads = new
                {
                    all_time = x.downloads,
                    this_week = x.downloadsThisWeek,
                    last_week = x.downloadsLastWeek
                },
                views = new
                {
                    all_time = x.views,
                    this_week = x.viewsThisWeek,
                    last_week = x.viewsLastWeek
                },
                records = x.Type == PlayerCreationType.TRACK
                    ? x.isMnr
                        ? (object)new
                        {
                            bestLapTime = x.recordBestLapTime,
                            x.longestDrift,
                            x.longestHangTime
                        }
                        : new
                        {
                            score = x.recordScore,
                            finishTime = x.recordFinishTime
                        }
                    : null,
                rating = (x.ratingValue ?? 0).ToString("0.0", CultureInfo.InvariantCulture)
            }));
        }

        protected override void Dispose(bool disposing)
        {
            database.Dispose();
            base.Dispose(disposing);
        }
    }
}