using System;
using System.Collections.Generic;
using Serilog;

namespace GameServer.Models.Config
{
    public class RankedPoolData
    {
        public const int FirstPlayerCreationId = 10000;   // ids below this are built-in tracks

        public List<int> Weekday { get; set; } = [];

        // stuff so i can automate fun ranked weekends
        public List<int> Weekend { get; set; } = [];

        // changing here so that i dont alter records and times in the database for a day
        public string TimeZone { get; set; } = "";

        public List<int> GetList(bool weekend) => weekend ? (Weekend ??= []) : (Weekday ??= []);


        public bool IsWeekend(DateTime utcNow)
        {
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, GetTimeZone());
            return local.DayOfWeek switch
            {
                DayOfWeek.Friday => local.Hour >= 18, // change hours here if needed
                DayOfWeek.Saturday or DayOfWeek.Sunday => true,
                _ => false
            };
        }

        public bool IsWeekendActive(DateTime utcNow) => IsWeekend(utcNow) && GetList(true).Count > 0;

        public List<int> GetActive(DateTime utcNow) => GetList(IsWeekendActive(utcNow));

        private TimeZoneInfo GetTimeZone()
        {

	    if (string.IsNullOrWhiteSpace(TimeZone))
		return TimeZoneInfo.Local;
	    
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(TimeZone) ? "UTC" : TimeZone);
            }
            catch (Exception)
            {
                Log.Error($"Unknown ranked pool time zone '{TimeZone}', using UTC");
                return TimeZoneInfo.Utc;
            }
        }
    }
}
