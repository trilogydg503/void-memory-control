using System.Globalization;

namespace VoidMemoryControl.Core.Formatting;

/// <summary>Formats byte counts in IEC units (KiB = 1024 B, MiB, GiB, ...), one decimal place.</summary>
public static class ByteFormatter
{
    public const string Unavailable = "unavailable";

    private static readonly string[] Units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    public static string Format(ulong bytes, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;

        if (bytes < 1024)
        {
            return bytes.ToString(provider) + " B";
        }

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // 1023.96 MiB would print as "1024.0 MiB". Promote it to "1.0 GiB" instead.
        if (Math.Round(value, 1) >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString("0.0", provider) + " " + Units[unit];
    }

    public static string FormatOrUnavailable(ulong? bytes, IFormatProvider? provider = null) =>
        bytes is { } b ? Format(b, provider) : Unavailable;
}
