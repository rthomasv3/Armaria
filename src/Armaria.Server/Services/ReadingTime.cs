using System;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services;

// Reading speed and time left. The
// web reader measures the speed and estimates each book file's characters of text; the
// server turns those into time left for whichever device wrote the position (KOReader
// included), so Home and the book page show the same figure as the reader.
public static class ReadingTime
{
    // About 250 words a minute: the speed used until enough reading has been measured.
    public const double DefaultCharsPerMinute = 1400;
    // Minutes of measured reading before the measured speed is used.
    public const double WarmUpMinutes = 3;
    // Bounds on what the reader may send: far outside any real reading speed is junk.
    public const double MinCharsPerMinute = 100;
    public const double MaxCharsPerMinute = 20_000;
    public const long MaxTextLength = 1_000_000_000;

    // The speed time left is worked out with.
    public static double CharsPerMinute(ReadingSpeedData speed)
    {
        return speed != null && speed.Minutes >= WarmUpMinutes ? speed.CharsPerMinute : DefaultCharsPerMinute;
    }

    // Minutes left in the book from a total progression; null when either isn't known.
    public static double? MinutesLeft(double? totalProgression, long? textLength, ReadingSpeedData speed)
    {
        double? minutes = null;
        if (totalProgression != null && textLength is > 0)
        {
            minutes = (1 - Math.Clamp(totalProgression.Value, 0, 1)) * textLength.Value / CharsPerMinute(speed);
        }
        return minutes;
    }

    public static bool ValidSpeed(double charsPerMinute, double minutes)
    {
        return double.IsFinite(charsPerMinute) && charsPerMinute >= MinCharsPerMinute && charsPerMinute <= MaxCharsPerMinute
            && double.IsFinite(minutes) && minutes >= 0;
    }

    public static bool ValidTextLength(long textLength)
    {
        return textLength > 0 && textLength <= MaxTextLength;
    }
}
