namespace Dm.Core.World;

/// <summary>
/// The hour of the campaign clock decides the light of a place. A location spec may ask for a time of day, but only the
/// opening one is heard (it sets the hour the adventure starts); from then on every map follows the same clock.
/// </summary>
public static class Daylight
{
    /// <summary>"night", "dawn", "day" or "dusk" at this moment; the same hours as <c>WorldTime.Format</c>.</summary>
    public static string TimeOfDay(long worldMinutes)
    {
        long hour = ((worldMinutes % 1440) + 1440) % 1440 / 60;
        return hour switch { < 5 => "night", < 7 => "dawn", < 18 => "day", < 21 => "dusk", _ => "night" };
    }

    /// <summary>What the sky is doing at this moment, in words for the DM: the finer steps that "dawn" and "day" leave out.</summary>
    public static string Sky(long worldMinutes)
    {
        long m = ((worldMinutes % 1440) + 1440) % 1440;
        return m switch
        {
            < 5 * 60 => "full night",
            < 6 * 60 => "first grey light, the sun not up",
            < 6 * 60 + 30 => "the sun just rising",
            < 7 * 60 => "the sun is up, low, with long shadows; dawn is ending",
            < 9 * 60 => "early morning: dawn is over, the sun stands clear of the roofs, lamps are out, the day's work has begun",
            < 11 * 60 + 30 => "full morning, the sun climbing",
            < 14 * 60 => "the sun at its height, short shadows",
            < 17 * 60 => "afternoon, the sun going over",
            < 18 * 60 => "late afternoon, long shadows",
            < 19 * 60 + 30 => "the sun going down, lamps being lit",
            < 21 * 60 => "the last light, the sun gone",
            _ => "full night",
        };
    }

    /// <summary>The minute of the first day at which an adventure opens, from the time of day its first place asks for.</summary>
    public static int OpeningMinute(string? timeOfDay) => timeOfDay switch { "dawn" => 6 * 60, "dusk" => 18 * 60 + 30, "night" => 21 * 60 + 30, _ => 8 * 60 };

    /// <summary>Base light of a place: <paramref name="kindLight"/> is what its kind of location has at noon.</summary>
    public static string BaseLight(bool outdoors, string kindLight, string timeOfDay, string weather) => outdoors
        ? timeOfDay switch { "night" => "dark", "dawn" or "dusk" => "dim", _ => kindLight == "dim" && weather is "fog" or "storm" or "overcast" ? "dim" : "bright" }
        : kindLight == "bright" && timeOfDay == "night" ? "dim" : kindLight;
}
