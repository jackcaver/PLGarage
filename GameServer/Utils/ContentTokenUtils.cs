using System;
using System.Security.Cryptography;
using System.Text;
using GameServer.Models.Config;

namespace GameServer.Utils
{
    public static class ContentTokenUtils
    {
        public static bool Enabled => !string.IsNullOrEmpty(ServerConfig.Instance.ContentSigningKey);

        static string Sign(int userId)
        {
            byte[] key = Encoding.UTF8.GetBytes(ServerConfig.Instance.ContentSigningKey);
            byte[] mac = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"content:{userId}"));
            return Convert.ToHexString(mac, 0, 6).ToLowerInvariant();
        }

        public static string Create(int userId) => $"{userId}-{Sign(userId)}";

        public static bool TryValidate(string token, out int userId)
        {
            userId = 0;
            if (!Enabled || string.IsNullOrEmpty(token))
                return false;

            int dash = token.IndexOf('-');
            if (dash <= 0 || !int.TryParse(token.AsSpan(0, dash), out userId))
                return false;

            byte[] expected = Encoding.ASCII.GetBytes(Sign(userId));
            byte[] given = Encoding.ASCII.GetBytes(token[(dash + 1)..]);
            return CryptographicOperations.FixedTimeEquals(expected, given);
        }
    }
}
