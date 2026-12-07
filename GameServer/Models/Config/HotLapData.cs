using System;
using System.Collections.Generic;
using GameServer.Utils;

namespace GameServer.Models.Config
{
    public class HotLapData
    {
        private const int HistoryLength = 10;   // more than enough for any number of moderator changes in a day

        public int TrackId { get; set; }
        public List<int> Queue { get; set; }

        public List<HotLapHistoryEntry> History { get; set; }

        public void ChangeTrack(int newTrackId)
        {
            if (TrackId > 0 && TrackId != newTrackId)
            {
                History ??= [];
                History.Add(new HotLapHistoryEntry { TrackId = TrackId, EndedAt = TimeUtils.Now });
                if (History.Count > HistoryLength)
                    History.RemoveRange(0, History.Count - HistoryLength);
            }

            TrackId = newTrackId;
        }
    }

    public class HotLapHistoryEntry
    {
        public int TrackId { get; set; }
        public DateTime EndedAt { get; set; }
    }
}