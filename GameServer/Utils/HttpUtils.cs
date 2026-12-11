using System.Collections.Generic;
using System.Linq;
using System.Net;
using GameServer.Implementation.Common;
using Microsoft.AspNetCore.Http;

namespace GameServer.Utils
{
    public class HttpUtils
    {
        public static IPAddress GetClientIP(HttpContext context)
        {
            var ip = context.Connection.RemoteIpAddress;
            var proxyIPs = Session.LoadProxyIPs();

            if (proxyIPs.Contains(ip))
            {
                if (context.Request.Headers.TryGetValue("X-Real-IP", out var xRealIp) && IPAddress.TryParse(xRealIp.ToString(), out ip))
                    return ip;
                if (context.Request.Headers.TryGetValue("X-Forwarded-For", out var xForwardedFor) && IPAddress.TryParse(xForwardedFor.ToString().Split(',').First().Trim(), out ip))
                    return ip;
            }

            return ip ?? IPAddress.Loopback;
        }
    }
}
