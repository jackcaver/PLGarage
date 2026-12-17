namespace GameServer.Models.Config
{
    public enum AchievementType
    {
        EnteredTop10RaceXp = 1,
        EnteredTop25RaceXp = 2,
        EnteredTop100RaceXp = 3,
        EnteredTop1000RaceXp = 4,
        FellOutOfTop10RaceXp = 5,
        FellOutOfTop25RaceXp = 6,
        FellOutOfTop100RaceXp = 7,
        FellOutOfTop1000RaceXp = 8,

        RaceXp1000000 = 9,
        RaceXp10000 = 10,
        RaceXp100000 = 11,

        CreationDownloads5 = 12,
        CreationDownloads10 = 13,
        CreationDownloads25 = 14,
        CreationDownloads100 = 15,
        CreationDownloads500 = 16,

        CreationCreateXp100 = 17,
        CreationCreateXp1000 = 18,
        CreationCreateXp10000 = 19,

        HottestWinStreak = 20,

        // trophy Modnation Superstar
        LevelUp = 21,

        SlotsReward1000CreateXp = 22,
        SlotsReward5000CreateXp = 23,
        SlotsReward10000CreateXp = 24,
        SlotsReward100000CreateXp = 25,
        SlotsReward250000CreateXp = 26,     // trophy Star Creator

        // these don't send an alert but adding them for posterity
        SharingKartsTrophy = 27,            // trophy Sharing Karts
        SharingModsTrophy = 28,             // trophy Sharing Mods
        SharingSplinesTrophy = 29,          // trophy Sharing Splines

        // trophy Flaming Hot!
        HotLapTop1 = 30,
        HotLapTop10 = 31,
        HotLapTop10Percent = 32,
    }
}