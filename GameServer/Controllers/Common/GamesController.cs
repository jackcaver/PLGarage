using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GameServer.Implementation.Common;
using GameServer.Implementation.Player_Creation;
using GameServer.Models;
using GameServer.Models.GameBrowser;
using GameServer.Models.PlayerData;
using GameServer.Models.PlayerData.PlayerCreations;
using GameServer.Models.Request;
using GameServer.Models.Response;
using GameServer.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameServer.Controllers.Common
{
    public class GamesController(Database database, IUGCStorage storage) : Controller
    {
        [HttpGet]
        [Authorize]
        [AllowAnonymous]
        [Route("/resources/single_player_game.create_finish_and_post_stats.xml")]
        public IActionResult GetSinglePlayerXML()
        { //Because for whatever reason MNR: Road Trip Refuses to take my xml with LBPK variables in it -_-
            var session = Session.GetSession(database, User);
            string resp;
            if (session.IsMNR && System.IO.File.Exists("GameResources/MNR.single_player_game.create_finish_and_post_stats.xml"))
                resp = System.IO.File.ReadAllText("GameResources/MNR.single_player_game.create_finish_and_post_stats.xml");
            else if (System.IO.File.Exists("GameResources/single_player_game.create_finish_and_post_stats.xml"))
                resp = System.IO.File.ReadAllText("GameResources/single_player_game.create_finish_and_post_stats.xml");
            else
                return NotFound();
            return Content(resp, "application/xml;charset=utf-8");
        }

        [HttpPost]
        [Authorize]
        [Route("single_player_games/create_finish_and_post_stats.xml")]
        public IActionResult PostSinglePlayerGameStats(Game game, GamePlayer game_player, GamePlayerStats game_player_stats)
        {
            var session = Session.GetSession(database, User);
            var user = session.User;
            var hotlap = ContentUpdates.ReadHotlapData();
            string FormScore = Request.Form["game_player_stats[score]"];
            string FormFinishTime = Request.Form["game_player_stats[finish_time]"];
            string FormPoints = Request.Form["game_player_stats[points]"];
            string FormVolatility = Request.Form["game_player_stats[volatility]"];
            string FormDeviation = Request.Form["game_player_stats[deviation]"];
            string FormBestLapTime = Request.Form["game_player_stats[best_lap_time]"];
            string FormLongestDrift = Request.Form["game_player_stats[longest_drift]"];
            string FormLongestHangTime = Request.Form["game_player_stats[longest_hang_time]"];
            string FormLatitude = Request.Form["game_player_stats[latitude]"];
            string FormLongitude = Request.Form["game_player_stats[longitude]"];

            if (session.IsMNR)
            {
                game.host_player_id = database.Users.FirstOrDefault(match => match.Username == session.Username).UserId;
                game.track_idx = game_player_stats.track_idx;
            }
            UserGeneratedContentUtils.AddStoryLevel(database, game.track_idx);
            var Track = database.PlayerCreations.FirstOrDefault(match => match.PlayerCreationId == game.track_idx);

            if (Track == null || user == null)
            {
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -620, message = "No player creation exists for the given ID" },
                    response = new EmptyResponse { }
                };
                return Content(errorResp.Serialize(), "application/xml;charset=utf-8");
            }

            if (FormScore != null)
                game_player_stats.score = float.Parse(FormScore, CultureInfo.InvariantCulture.NumberFormat);
            if (FormFinishTime != null)
                game_player_stats.finish_time = float.Parse(FormFinishTime, CultureInfo.InvariantCulture.NumberFormat);
            if (FormPoints != null)
                game_player_stats.points = float.Parse(FormPoints, CultureInfo.InvariantCulture.NumberFormat);
            if (FormVolatility != null)
                game_player_stats.volatility = float.Parse(FormVolatility, CultureInfo.InvariantCulture.NumberFormat);
            if (FormDeviation != null)
                game_player_stats.deviation = float.Parse(FormDeviation, CultureInfo.InvariantCulture.NumberFormat);
            if (FormBestLapTime != null)
                game_player_stats.best_lap_time = float.Parse(FormBestLapTime, CultureInfo.InvariantCulture.NumberFormat);
            if (FormLongestDrift != null)
                game_player_stats.longest_drift = float.Parse(FormLongestDrift, CultureInfo.InvariantCulture.NumberFormat);
            if (FormLongestHangTime != null)
                game_player_stats.longest_hang_time = float.Parse(FormLongestHangTime, CultureInfo.InvariantCulture.NumberFormat);
            if (FormLatitude != null)
                game_player_stats.latitude = float.Parse(FormLatitude, CultureInfo.InvariantCulture.NumberFormat);
            if (FormLongitude != null)
                game_player_stats.longitude = float.Parse(FormLongitude, CultureInfo.InvariantCulture.NumberFormat);
            if (session.IsMNR)
                game_player_stats.ghost_car_data = Request.Form.Files.GetFile("game_player_stats[ghost_car_data]");

            if (FormLongitude != null && FormLatitude != null)
            {
                //gps isn't 100% accurate so here is my way to get around it
                game_player_stats.latitude = float.Parse(game_player_stats.latitude.ToString("0.000", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                game_player_stats.longitude = float.Parse(game_player_stats.longitude.ToString("0.000", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            }

            Score score;

            if(session.IsMNR && session.Platform == Platform.PS3 && user.CharacterIdx != game_player_stats.character_idx)
                user.CharacterIdx = game_player_stats.character_idx;

            if (session.IsMNR && session.Platform == Platform.PS3 && user.KartIdx != game_player_stats.kart_idx)
                user.KartIdx = game_player_stats.kart_idx;

            if (user.LongestDrift < game_player_stats.longest_drift)
                user.LongestDrift = game_player_stats.longest_drift;

            if (user.LongestHangTime < game_player_stats.longest_hang_time)
                user.LongestHangTime = game_player_stats.longest_hang_time;

            if (!session.IsMNR)
            {
                score = database.Scores.FirstOrDefault(match => match.PlayerId == game.host_player_id
                    && match.SubKeyId == game.track_idx
                    && match.SubGroupId == (int)game.game_type
                    && match.Platform == game.platform
                    && match.PlaygroupSize == game_player_stats.playgroup_size && match.IsMNR == session.IsMNR);
            }
            else if (session.Platform == Platform.PSV)
            {
                float marginOfError = 0.0001f;

                score = database.Scores.FirstOrDefault(match => match.PlayerId == game.host_player_id
                    && match.SubKeyId == game_player_stats.track_idx
                    && match.SubGroupId == (int)game.game_type - 10
                    && match.Platform == session.Platform && match.IsMNR == session.IsMNR
                    && match.Latitude >= game_player_stats.latitude - marginOfError
                    && match.Latitude <= game_player_stats.latitude + marginOfError 
                    && match.Longitude >= game_player_stats.longitude - marginOfError
                    && match.Longitude <= game_player_stats.longitude + marginOfError);
                if (score == null)
                {
                    score = database.Scores.FirstOrDefault(match => match.PlayerId == game.host_player_id
                        && match.SubKeyId == game_player_stats.track_idx
                        && match.SubGroupId == (int)game.game_type - 10
                        && match.Platform == session.Platform && match.IsMNR == session.IsMNR
                        && match.LocationTag == null);
                }

                if (game_player_stats.location_tag != null)
                    foreach (var dbscore in database.Scores.Where(match => match.PlayerId == game.host_player_id
                        && match.Platform == session.Platform
                        && match.Latitude >= game_player_stats.latitude - marginOfError
                        && match.Latitude <= game_player_stats.latitude + marginOfError
                        && match.Longitude >= game_player_stats.longitude - marginOfError
                        && match.Longitude <= game_player_stats.longitude + marginOfError))
                            dbscore.LocationTag = game_player_stats.location_tag;
            }
            else if (game.game_type == GameType.ONLINE_HOT_SEAT_RACE)
            {
                score = database.Scores.FirstOrDefault(match => match.PlayerId == game.host_player_id
                    && match.SubKeyId == game_player_stats.track_idx
                    && match.SubGroupId == (int)game.game_type - 10
                    && match.Platform == session.Platform && match.IsMNR == session.IsMNR
                    && match.CreatedAt >= TimeUtils.DayStart);
            }
            else
            {
                score = database.Scores.FirstOrDefault(match => match.PlayerId == game.host_player_id
                    && match.SubKeyId == game_player_stats.track_idx
                    && match.SubGroupId == (int)game.game_type - 10
                    && match.Platform == session.Platform && match.IsMNR == session.IsMNR);
            }

            if (!database.PlayerCreationUniqueRacers.Any(match => match.PlayerId == user.UserId && match.PlayerCreationId == Track.PlayerCreationId && match.Version == Track.Version))
            {
                database.PlayerCreationUniqueRacers.Add(new PlayerCreationUniqueRacer
                {
                    PlayerId = user.UserId,
                    PlayerCreationId = Track.PlayerCreationId,
                    Version = Track.Version
                });
            }
            
            if (game.game_type == GameType.ONLINE_HOT_SEAT_RACE && score == null)
            {
                database.PlayerCreationRacesStarted.Add(new PlayerCreationRaceStarted { PlayerCreationId = game.track_idx, StartedAt = TimeUtils.Now });
                Track.RacesFinished++;
                if (game_player_stats.is_winner == 1)
                    Track.RacesWon++;

                if (Track.Type == PlayerCreationType.TRACK)
                    CreateExperience.Add(database, Track);
            }

            if (session.IsMNR)
            {
                var character = database.PlayerCreations.FirstOrDefault(match => match.PlayerCreationId == game_player_stats.character_idx && match.Type == PlayerCreationType.CHARACTER);
                var kart = database.PlayerCreations.FirstOrDefault(match => match.PlayerCreationId == game_player_stats.kart_idx && match.Type == PlayerCreationType.KART);
                
                if (character != null)
                {
                    if (game_player_stats.longest_drift > character.LongestDrift)
                        character.LongestDrift = game_player_stats.longest_drift;
                    if (game_player_stats.longest_hang_time > character.LongestHangTime)
                        character.LongestHangTime = game_player_stats.longest_hang_time;
                    if (game_player_stats.best_lap_time > 0 && (character.BestLapTime <= 0 || game_player_stats.best_lap_time < character.BestLapTime))
                        character.BestLapTime = game_player_stats.best_lap_time;
                }

                if (kart != null)
                {
                    if (game_player_stats.longest_drift > kart.LongestDrift)
                        kart.LongestDrift = game_player_stats.longest_drift;
                    if (game_player_stats.longest_hang_time > kart.LongestHangTime)
                        kart.LongestHangTime = game_player_stats.longest_hang_time;
                    if (game_player_stats.best_lap_time > 0 && (kart.BestLapTime <= 0 || game_player_stats.best_lap_time < kart.BestLapTime))
                        kart.BestLapTime = game_player_stats.best_lap_time;
                }

                if (game_player_stats.longest_drift > Track.LongestDrift)
                    Track.LongestDrift = game_player_stats.longest_drift;
                if (game_player_stats.longest_hang_time > Track.LongestHangTime)
                    Track.LongestHangTime = game_player_stats.longest_hang_time;
                if (game_player_stats.best_lap_time > 0 && (Track.BestLapTime <= 0 || game_player_stats.best_lap_time < Track.BestLapTime))
                    Track.BestLapTime = game_player_stats.best_lap_time;
            }

            if (!session.IsMNR)
            {
                database.ActivityLog.Add(new ActivityEvent
                {
                    AuthorId = user.UserId,
                    Type = ActivityType.player_creation_event,
                    List = ActivityList.activity_log,
                    Topic = "player_creation_played",
                    Description = "",
                    PlayerId = null,
                    PlayerCreationId = Track.PlayerCreationId,
                    CreatedAt = TimeUtils.Now,
                    AllusionId = Track.PlayerCreationId,
                    AllusionType = "PlayerCreation::Track"
                });
                
                var leaderboard = database.Scores.Where(match => match.SubKeyId == game.track_idx 
                    && match.SubGroupId == (int)game.game_type 
                    && match.PlaygroupSize == game_player_stats.playgroup_size 
                    && match.Platform == game.platform);

                if (Track.ScoreboardMode == 1)
                    leaderboard = leaderboard.OrderBy(s => s.FinishTime);
                else
                    leaderboard = leaderboard.OrderByDescending(s => s.Points);

                if (leaderboard.Any())
                {
                    var HighScore = leaderboard.FirstOrDefault();
                    if (Track.ScoreboardMode == 1 && HighScore != null && HighScore.FinishTime > game_player_stats.finish_time)
                    {
                        database.ActivityLog.Add(new ActivityEvent
                        {
                            AuthorId = user.UserId,
                            Type = ActivityType.player_event,
                            List = ActivityList.both,
                            Topic = "player_beat_finish_time",
                            Description = $"{game_player_stats.finish_time}",
                            PlayerId = null,
                            PlayerCreationId = Track.PlayerCreationId,
                            CreatedAt = TimeUtils.Now,
                            AllusionId = Track.PlayerCreationId,
                            AllusionType = "PlayerCreation::Track"
                        });
                    }
                    if (Track.ScoreboardMode == 0 && HighScore != null && HighScore.Points < game_player_stats.score)
                    {
                        database.ActivityLog.Add(new ActivityEvent
                        {
                            AuthorId = user.UserId,
                            Type = ActivityType.player_event,
                            List = ActivityList.both,
                            Topic = "player_beat_score",
                            Description = $"{game_player_stats.score}",
                            PlayerId = null,
                            PlayerCreationId = Track.PlayerCreationId,
                            CreatedAt = TimeUtils.Now,
                            AllusionId = Track.PlayerCreationId,
                            AllusionType = "PlayerCreation::Track"
                        });
                    }
                }
            }

            string GhostDataMD5 = "";
            MemoryStream GhostData = new();
            if (session.IsMNR)
            {
                game_player_stats.ghost_car_data.OpenReadStream().CopyTo(GhostData);
                GhostData.Position = 0;
                GhostDataMD5 = UserGeneratedContentUtils.CalculateMD5(GhostData);
                GhostData.Position = 0;
            }
            bool SaveGhost = false;

            if (score != null)
            {               
                if (score.FinishTime > game_player_stats.finish_time)
                {
                    score.FinishTime = game_player_stats.finish_time;
                    score.UpdatedAt = TimeUtils.Now;
                    score.CharacterIdx = game_player_stats.character_idx;
                    score.KartIdx = game_player_stats.kart_idx;
                    SaveGhost = true;
                }
                if (score.Points < game_player_stats.score)
                {
                    score.Points = game_player_stats.score;
                    score.UpdatedAt = TimeUtils.Now;
                }
                if (score.BestLapTime > game_player_stats.best_lap_time)
                {
                    score.BestLapTime = game_player_stats.best_lap_time;
                    score.UpdatedAt = TimeUtils.Now;
                    score.CharacterIdx = game_player_stats.character_idx;
                    score.KartIdx = game_player_stats.kart_idx;
                    SaveGhost = true;
                }
                if (SaveGhost)
                    score.GhostCarDataMD5 = GhostDataMD5;
            }
            else
            {
                if (session.IsMNR && game.game_type == GameType.ONLINE_HOT_SEAT_RACE && game.track_idx != hotlap.TrackId)
                    game.game_type = GameType.ONLINE_TIME_TRIAL_RACE;

                database.Scores.Add(new Score
                {
                    CreatedAt = TimeUtils.Now,
                    FinishTime = game_player_stats.finish_time,
                    Platform = session.Platform,
                    PlayerId = game.host_player_id,
                    Username = user.Username,
                    PlaygroupSize = game_player_stats.playgroup_size,
                    Points = game_player_stats.score,
                    SubGroupId = session.IsMNR ? (int)game.game_type - 10 : (int)game.game_type,
                    SubKeyId = game.track_idx,
                    UpdatedAt = TimeUtils.Now,
                    Latitude = game_player_stats.latitude,
                    Longitude = game_player_stats.longitude,
                    BestLapTime = game_player_stats.best_lap_time,
                    KartIdx = game_player_stats.kart_idx,
                    CharacterIdx = game_player_stats.character_idx,
                    GhostCarDataMD5 = GhostDataMD5,
                    IsMNR = session.IsMNR,
                    LocationTag = game_player_stats.location_tag
                });
                SaveGhost = true;
            }
            if (session.IsMNR && SaveGhost)
            {
                GhostData.Position = 0;
                storage.SaveGhostCarData(game.game_type, session.Platform,
                    game_player_stats.track_idx, database.Users.FirstOrDefault(match => match.Username == session.Username).UserId,
                    GhostData);
            }
            database.SaveChanges();

            var resp = new Response<List<GameResponse>>
            {
                status = new ResponseStatus { id = 0, message = "Successful completion" },
                response = [ new GameResponse {
                    id = 0,
                    game_player_id = 0,
                    game_player_stats_id = 0
                } ]
            };

            return Content(resp.Serialize(), "application/xml;charset=utf-8");
        }

        [HttpGet]
        [Route("/multiplayer_games.xml")]
        public IActionResult GetGameList(int page, int per_page, [FromQuery]Filters filters)
        {
            if (Request.Query.ContainsKey("filters[game_state]"))
            {
                GameState StateFilter = GameState.PENDING;
                Enum.TryParse(Request.Query["filters[game_state]"], out StateFilter);
                filters.game_state = StateFilter;
            }
            if (Request.Query.ContainsKey("filters[game_type]"))
            {
                GameType TypeFilter = GameType.ONLINE_PURE_RACE;
                Enum.TryParse(Request.Query["filters[game_type]"], out TypeFilter);
                filters.game_type = TypeFilter;
            }
            if (Request.Query.ContainsKey("filters[platform]"))
            {
                Platform PlatformFilter = Platform.PSP;
                Enum.TryParse(Request.Query["filters[platform]"], out PlatformFilter);
                filters.platform = PlatformFilter;
            }
            if (Request.Query.ContainsKey("filters[track_group]"))
                filters.track_group = Request.Query["filters[track_group]"];
            if (Request.Query.ContainsKey("filters[is_ranked]"))
                filters.is_ranked = bool.Parse(Request.Query["filters[is_ranked]"]);
            if (Request.Query.ContainsKey("filters[speed_class]"))
                filters.speed_class = Request.Query["filters[speed_class]"];
            if (Request.Query.ContainsKey("filters[privacy]"))
                filters.privacy = Request.Query["filters[privacy]"];
            if (Request.Query.ContainsKey("filters[track]"))
                filters.track = int.Parse(Request.Query["filters[track]"]);
            if (Request.Query.ContainsKey("filters[number_laps]"))
                filters.number_laps = int.Parse(Request.Query["filters[number_laps]"]);
            return Content(Games.GetList(page, per_page, filters), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games.xml")]
        public IActionResult CreateGame(Game game)
        {
            var user = Session.GetUser(database, User);
            var HostIP = HttpContext.Connection.RemoteIpAddress?.ToString();
            return Content(Games.CreateGame(database, user, game, HostIP), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{id}.xml")]
        public IActionResult LaunchGame(int id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.LaunchGame(database, user, id), "application/xml;charset=utf-8");
        }

        [Authorize]
        [HttpDelete]
        [Route("/multiplayer_games/{id}.xml")]
        public IActionResult CancelGame(int id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.CancelGame(database, user, id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/join.xml")]
        public IActionResult JoinGame(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.JoinGame(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpDelete]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/players.xml")]
        public IActionResult RemovePlayer(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.RemovePlayer(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/disconnect.xml")]
        public IActionResult LeaveGame(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.LeaveGame(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/checkin.xml")]
        public IActionResult PlayerCheckin(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.PlayerCheckin(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/forfeit.xml")]
        public IActionResult PlayerForfeit(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.PlayerForfeit(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/finish.xml")]
        public IActionResult PlayerFinish(int game_id)
        {
            var user = Session.GetUser(database, User);
            return Content(Games.PlayerFinish(database, user, game_id), "application/xml;charset=utf-8");
        }

        [HttpPut]
        [Authorize]
        [Route("/multiplayer_games/{game_id}/stats.xml")]
        public IActionResult PlayerPostStats(int game_id, GamePlayerStats stats)
        {
            var session = Session.GetSession(database, User);
            return Content(Games.PlayerPostStats(database, session, game_id, stats), "application/xml;charset=utf-8");
        }

        protected override void Dispose(bool disposing)
        {
            database.Dispose();
            base.Dispose(disposing);
        }
    }
}