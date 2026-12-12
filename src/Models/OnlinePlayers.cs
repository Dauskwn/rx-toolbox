using System;
using System.Collections.Generic;

public class A2SPlayerInfo
{
    public string Name = "";
    public int Score = 0;
    public int DurationSec = 0;
    public PinyinTitle NamePinyin;
    public bool IsBot = false;

    public static bool DetectBotName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string s = name.Trim();
        if (!s.StartsWith("Bot", StringComparison.OrdinalIgnoreCase) || s.Length <= 3) return false;
        for (int i = 3; i < s.Length; i++)
            if (!char.IsDigit(s[i])) return false;
        return true;
    }

    public static string FormatDuration(int sec)
    {
        if (sec < 60) return "刚进服";
        if (sec < 3600) return (sec / 60) + "m";
        int h = sec / 3600;
        int m = (sec % 3600) / 60;
        return h + "h" + m + "m";
    }
}

public class OnlinePlayerCache
{
    public List<A2SPlayerInfo> Players = new List<A2SPlayerInfo>();
    public int PingMs = -1;
    public DateTime FetchedAt = DateTime.MinValue;
    public string DisplayServerName = "";
}

public class OnlineServerEntry
{
    public string Addr = "";
    public string Label = "";
}
