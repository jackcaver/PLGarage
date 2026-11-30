using System;
using System.Collections.Generic;

namespace GameServer.Models.Config
{
    public class RankedPoolData
    {
        public const int FirstPlayerCreationId = 10000; 

        public List<int> Weekday { get; set; } = [];

        // for auto enabling and disabling on weekends for fun events
        public List<int> Weekend { get; set; } = [];

        public List<int> GetList(bool weekend) => weekend ? (Weekend ??= []) : (Weekday ??= []);

        public static bool IsWeekend(DateTime time) => time.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

        public bool IsWeekendActive(DateTime time) => IsWeekend(time) && GetList(true).Count > 0;

        public List<int> GetActive(DateTime time) => GetList(IsWeekendActive(time));
    }
}