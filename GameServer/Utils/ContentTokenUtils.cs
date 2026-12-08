using System;
using System.Security.Cryptography;
using System.Text;
using GameServer.Models.Config;

namespace GameServer.Utils
{
    public static class ContentTokenUtils
    {
        public static bool Enabled => !string.IsNullOrEmpty(ServerConfig.Instance.ContentSigningKey);

        static string Sign(int userId, Guid sessionId)
        {
            byte[] key = Encoding.UTF8.GetBytes(ServerConfig.Instance.ContentSigningKey);
            byte[] mac = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"content:{userId}:{sessionId:N}"));
            return Convert.ToHexString(mac, 0, 6).ToLowerInvariant();
        }

        public static string Create(int userId, Guid sessionId) => $"{userId}-{Sign(userId, sessionId)}";

        public static bool TryParse(string token, out int userId, out string signature)
        {
            userId = 0;
            signature = null;
            if (!Enabled || string.IsNullOrEmpty(token))
                return false;

            int dash = token.IndexOf('-');
            if (dash <= 0 || !int.TryParse(token.AsSpan(0, dash), out userId))
                return false;

            signature = token[(dash + 1)..];
            return signature.Length == 12;
        }

        public static bool Matches(int userId, Guid sessionId, string signature) =>
            CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Sign(userId, sessionId)),
                Encoding.ASCII.GetBytes(signature));
    }
}
