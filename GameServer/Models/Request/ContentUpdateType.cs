namespace GameServer.Models.Request
{
    public enum ContentUpdateType
    {
        AUTO_CIRCLE_PLAYLIST, 
        HOT_SEAT_PLAYLIST, 
        ROM_STATUES, 
        THEMED_EVENTS,
        RANKED_POOL      // this is to send to Bombd for custom xp race tracks, not used by the game
    }
}
