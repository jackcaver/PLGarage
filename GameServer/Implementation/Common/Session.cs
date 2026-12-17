using GameServer.Models;
using GameServer.Models.PlayerData;
using GameServer.Models.Response;
using System.Collections.Generic;
using System;
using GameServer.Utils;
using System.Linq;
using NPTicket;
using Serilog;
using GameServer.Models.Config;
using Microsoft.EntityFrameworkCore;
using System.IO;
using Newtonsoft.Json;
using NPTicket.Verification;
using NPTicket.Verification.Keys;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;

namespace GameServer.Implementation.Common
{
    public class Session
    {
        public static string Login(Database database, IPAddress ip, Platform platform, string ticket, string hmac, string console_id, bool policyAccepted, out string token)
        {
            token = null;
            
            byte[] ticketData = Convert.FromBase64String(ticket.Trim('\n').Trim('\0'));
            List<string> whitelist = [];
            if (ServerConfig.Instance.Whitelist)
                whitelist = LoadWhitelist();

            List<IPAddress> bannedIPs = LoadBannedIPs();
            List<string> bannedConsoles = LoadBannedConsoleIds();
            
            Ticket NPTicket;
            try
            {
                NPTicket = Ticket.ReadFromBytes(ticketData);
            }
            catch (Exception exception)
            {
                Log.Error($"Unable to parse ticket: {exception}");
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }

            bool IsPSN = false;
            bool IsRPCN = false;

            TicketVerifier verifier;
            switch (NPTicket.SignatureIdentifier)
            {
                case "q�\u001dJ":
                    verifier = new(ticketData, NPTicket, new LbpkSigningKey());
                    IsPSN = true;
                    break;

                case "RPCN":
                    verifier = new(ticketData, NPTicket, RpcnSigningKey.Instance);
                    IsRPCN = true;
                    break;

                default:
                    verifier = null;
                    break;
            }

            if (NPTicket.Username == "ufg" || verifier == null || !verifier.IsTicketValid())
            {
                Log.Error($"Invalid ticket from {NPTicket.Username}");
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }
            
            if (bannedIPs.Contains(ip))
            {
                Log.Warning($"{NPTicket.Username} tried to login from a banned IP");
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }
            
            if (bannedConsoles.Contains(console_id))
            {
                Log.Warning($"{NPTicket.Username} tried to login from a banned console");
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }

	    if (IsSpoofedID(console_id, IsRPCN))
	    {
    		Log.Warning("{User} logged in with a spoofed ID (console_id {ConsoleId})", NPTicket.Username, console_id);

    	        if (ServerConfig.Instance.BlockSpoofedIDs)
    	    	{
        	    var errorResp = new Response<EmptyResponse>
            	    {
            	        status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
            	   	response = new EmptyResponse { }
        	    };
            	return errorResp.Serialize();
    	    	}
	    }
            
            User user;

            if (IsPSN)
                user = database.Users.FirstOrDefault(match => match.PSNID == NPTicket.UserId);
            else if (IsRPCN)
                user = database.Users.FirstOrDefault(match => match.RPCNID == NPTicket.UserId);
            else
                user = null;

            if (user != null && user.Username != NPTicket.Username && IsPSN)
            {
                if (ServerConfig.Instance.Whitelist)
                    whitelist = UpdateWhitelist(user.Username, NPTicket.Username);
                user.Username = NPTicket.Username;
                database.SaveChanges();
            }

            var userByUsername = database.Users.FirstOrDefault(match => match.Username == NPTicket.Username);
            if (userByUsername != null && user == null)
            {
                if (IsPSN && userByUsername.PSNID == 0
                    && (userByUsername.RPCNID == 0 || userByUsername.AllowOppositePlatform))
                {
                    userByUsername.PSNID = NPTicket.UserId;
                    user = userByUsername;
                    database.SaveChanges();
                }
                else if (IsRPCN && (userByUsername.PSNID == 0 || userByUsername.AllowOppositePlatform)
                    && userByUsername.RPCNID == 0)
                {
                    userByUsername.RPCNID = NPTicket.UserId;
                    user = userByUsername;
                    database.SaveChanges();
                }
                if (userByUsername.AllowOppositePlatform)
                {
                    userByUsername.AllowOppositePlatform = false;
                    database.SaveChanges();
                }
            }

            if (user == null && userByUsername == null && (!ServerConfig.Instance.Whitelist || whitelist.Contains(NPTicket.Username)))
            {
                user = new User
                {
                    Username = NPTicket.Username,
                    Quota = 30,
                    CreatedAt = TimeUtils.Now,
                    UpdatedAt = TimeUtils.Now,
                    PolicyAccepted = policyAccepted,
                };
                if (IsPSN)
                    user.PSNID = NPTicket.UserId;
                else if (IsRPCN)
                    user.RPCNID = NPTicket.UserId;
                
                database.Users.Add(user);
                database.SaveChanges();
                
                if (user.UserId < 10)
                {
                    database.Users.Remove(user);
                    database.SaveChanges();

                    user.UserId = 11;
                    database.Users.Add(user);
                    database.SaveChanges();
                }
            }

            if (user == null || user.IsBanned
                || (ServerConfig.Instance.Whitelist && !whitelist.Contains(user.Username)))
            {
                if (user == null)
                    Log.Warning($"Unable find or create user for {NPTicket.Username}");

                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }

            SessionData session = new()
            {
                UserId = user.UserId,
                SessionId = Guid.NewGuid(),
                Platform = platform,
                LastPing = TimeUtils.Now,
                Presence = Presence.ONLINE,
                IsRpcn = IsRPCN,
                ConsoleId = console_id,
                IpAddress = ip
            };

            List<string> MNR_IDs = [ "BCUS98167", "BCES00701", "BCES00764", "BCJS30041", "BCAS20105", 
                "BCKS10122", "NPEA00291", "NPUA80535", "BCET70020", "NPUA70074", "NPEA90062", "NPUA70096", "NPJA90132", "NPWR00300"];

            if (MNR_IDs.Contains(NPTicket.TitleId) || platform != Platform.PS3)
                session.IsMNR = true;

            if (session.IsMNR && !user.PlayedMNR)
            {
                user.PlayedMNR = true;
                database.SaveChanges();
            }

            if ((ServerConfig.Instance.BlockMNRPS3 && session.IsMNR && session.Platform == Platform.PS3)
                || (ServerConfig.Instance.BlockMNRPSP && session.Platform == Platform.PSP)
                || (ServerConfig.Instance.BlockMNRRT && session.Platform == Platform.PSV)
                || (ServerConfig.Instance.BlockLBPK && !session.IsMNR))
            {
                var errorResp = new Response<EmptyResponse>
                {
                    status = new ResponseStatus { id = -130, message = "The player doesn't exist" },
                    response = new EmptyResponse { }
                };
                return errorResp.Serialize();
            }
            
            var sessions = database.Sessions.Where(match => match.UserId == user.UserId && match.Platform == platform && match.IsMNR == session.IsMNR);
            
            foreach (var id in sessions.Select(s => s.SessionId).ToList())
                ServerCommunication.NotifySessionDestroyed(id);

            sessions.ExecuteDelete();
            
            database.Sessions.Add(session);
            database.SaveChanges();
            token = JWTUtils.GenerateToken(user.UserId, session.SessionId);
            
            ServerCommunication.NotifySessionCreated(session.SessionId, user.UserId, NPTicket.Username, (int)NPTicket.IssuerId, platform);

            var resp = new Response<List<login_data>>
            {
                status = new ResponseStatus { id = 0, message = "Successful completion" },
                response = [
                    new login_data {
                        ip_address = ip != null ? ip.ToString() : "127.0.0.1",
                        login_time = TimeUtils.Now.ToString("yyyy-MM-ddThh:mm:sszzz"),
                        platform = platform.ToString(),
                        player_id = user.UserId,
                        player_name = user.Username,
                        presence = user.Presence(database, platform, session.IsMNR).ToString()
                    }
                ]
            };
            return resp.Serialize();
        }

	static bool IsSpoofedID(string consoleId, bool IsRpcn)
	{
    	    if (!IsRpcn || string.IsNullOrEmpty(consoleId))
                return false;

    	    var parts = consoleId.Split(':');
    	        return parts.Length == 6
                && int.TryParse(parts[0], out int a) && a == 0x00
                && int.TryParse(parts[1], out int b) && b == 0x1F
                && int.TryParse(parts[2], out int c) && c == 0xA7;
	}

        public static string SetPresence(Database database, string presenceString, SessionInfo sessionInfo)
        {
            ClearSessions(database);
            int id = -130;
            string message = "The player doesn't exist";

            var session = database.Sessions.FirstOrDefault(match => match.UserId == sessionInfo.UserId
                                                                    && match.SessionId == sessionInfo.SessionId);
            
            if (session != null && Enum.TryParse(presenceString, out Presence presence))
            {
                id = 0;
                message = "Successful completion";

                session.Presence = presence;
                session.LastPing = TimeUtils.Now;
                database.SaveChanges();
            }

            var resp = new Response<EmptyResponse>
            {
                status = new ResponseStatus { id = id, message = message },
                response = new EmptyResponse { }
            };
            return resp.Serialize();
        }

        public static Presence GetPresence(Database database, int userId, Platform platform, bool isMNR)
        {
            ClearSessions(database);
            
            var session = database.Sessions
                .AsNoTracking()
                .Include(s => s.User)
                .FirstOrDefault(match => match.UserId == userId && match.Platform == platform && match.IsMNR == isMNR);
            if (session == null) 
            {
                return Presence.OFFLINE;
            }
            return session.Presence;
        }

        public static string Ping(Database database, SessionInfo sessionInfo)
        {
            ClearSessions(database);
            int id = -130;
            string message = "The player doesn't exist";

            var session = database.Sessions.FirstOrDefault(match => match.UserId == sessionInfo.UserId
                                                                    && match.SessionId == sessionInfo.SessionId);
            
            if (session != null)
            {
                id = 0;
                message = "Successful completion";
                
                session.LastPing = TimeUtils.Now;
                database.SaveChanges();
            }
            
            var resp = new Response<EmptyResponse>
            {
                status = new ResponseStatus { id = id, message = message },
                response = new EmptyResponse { }
            };
            return resp.Serialize();
        }

        private static void ClearSessions(Database database)
        {
            var sessions = database.Sessions.Where(match => TimeUtils.Now > match.LastPing.AddHours(1));
            
            foreach (var id in sessions.Select(s => s.SessionId).ToList())
                ServerCommunication.NotifySessionDestroyed(id);

            sessions.ExecuteDelete();
        }

        private static SessionData GetSession(Database database, SessionInfo sessionInfo)
        {
            ClearSessions(database);

            var session = database.Sessions
                .Include(s => s.User)
                .FirstOrDefault(match => match.SessionId == sessionInfo.SessionId
                                         && match.UserId == sessionInfo.UserId);
            
            if (session == null)
                return new SessionData();
            else
            {
                session.LastPing = TimeUtils.Now;
                database.SaveChanges();
                return session;
            }
        }
        
        public static SessionData GetSession(Database database, ClaimsPrincipal user)
        {
            return GetSession(database, JWTUtils.GetSessionInfo(user));
        }
        
        public static User GetUser(Database database, ClaimsPrincipal user)
        {
            return GetSession(database, user).User;
        }

        public static void WriteWhitelist(List<string> whitelist)
        {
            File.WriteAllText("./whitelist.json", JsonConvert.SerializeObject(whitelist));
        }
        
        public static List<string> LoadWhitelist()
        {
            if (!File.Exists("./whitelist.json"))
            {
                List<string> whitelist = [];
                WriteWhitelist(whitelist);
                return whitelist;
            }
            return JsonConvert.DeserializeObject<List<string>>(File.ReadAllText("./whitelist.json"));
        }

        public static List<string> UpdateWhitelist(string oldUsername, string newUsername)
        {
            List<string> whitelist = LoadWhitelist();
            if (!whitelist.Contains(oldUsername))
                return whitelist;
            int entryIndex = whitelist.FindIndex(match => match == oldUsername);
            if (entryIndex != -1)
                whitelist[entryIndex] = newUsername;
            WriteWhitelist(whitelist);

            return whitelist;
        }
        
        public static void WriteBannedIPs(List<IPAddress> bannedIPs)
        {
            List<string> ipStrings = bannedIPs.Select(ip => ip.ToString()).ToList();
            File.WriteAllText("./bannedIPs.json", JsonConvert.SerializeObject(ipStrings));
        }
        
        public static List<IPAddress> LoadBannedIPs()
        {
            List<IPAddress> bannedIPs;
            if (!File.Exists("./bannedIPs.json"))
            {
                bannedIPs = [];
                WriteBannedIPs([]);
                return bannedIPs;
            }
            var ipStrings = JsonConvert.DeserializeObject<List<string>>(File.ReadAllText("./bannedIPs.json"));
            bannedIPs = ipStrings.Select(ip => IPAddress.TryParse(ip, out var parsedIp) ? parsedIp : null).ToList();

            foreach (var ip in bannedIPs.Where(match => match is { AddressFamily: AddressFamily.InterNetwork }).ToList())  //🩼
                bannedIPs.Add(IPAddress.Parse($"::ffff:{ip}"));
            
            return bannedIPs;
        }

        public static void WriteProxyIPs(List<IPAddress> proxyIPs)
        {
            List<string> ipStrings = proxyIPs.Select(ip => ip.ToString()).ToList();
            File.WriteAllText("./proxyIPs.json", JsonConvert.SerializeObject(ipStrings));
        }

        public static List<IPAddress> LoadProxyIPs()
        {
            List<IPAddress> proxyIPs;
            if (!File.Exists("./proxyIPs.json"))
            {
                proxyIPs = [];
                WriteProxyIPs([]);
                return proxyIPs;
            }
            var ipStrings = JsonConvert.DeserializeObject<List<string>>(File.ReadAllText("./proxyIPs.json"));
            proxyIPs = ipStrings.Select(ip => IPAddress.TryParse(ip, out var parsedIp) ? parsedIp : null).ToList();

            foreach (var ip in proxyIPs.Where(match => match is { AddressFamily: AddressFamily.InterNetwork }).ToList())  //🩼
                proxyIPs.Add(IPAddress.Parse($"::ffff:{ip}"));

            return proxyIPs;
        }

        public static void WriteBannedConsoleIds(List<string> whitelist)
        {
            File.WriteAllText("./bannedConsoleIds.json", JsonConvert.SerializeObject(whitelist));
        }
        
        public static List<string> LoadBannedConsoleIds()
        {
            if (!File.Exists("./bannedConsoleIds.json"))
            {
                List<string> whitelist = [];
                WriteBannedConsoleIds(whitelist);
                return whitelist;
            }
            return JsonConvert.DeserializeObject<List<string>>(File.ReadAllText("./bannedConsoleIds.json"));
        }
    }
}
