using System.Text;

namespace OpenHabitTracker.Data;

public static class CustomThemeLimits
{
    // localStorage holds 5 MiB per origin, about 2.6 million characters where a browser counts two bytes for each,
    // and a built-in theme with a whole Bootstrap build in it is under 260 KB.
    public const int MaxBytes = 1_048_576;

    public static bool IsEmpty(string? css) => string.IsNullOrEmpty(css);

    public static bool IsTooLarge(string css) => Encoding.UTF8.GetByteCount(css) > MaxBytes;
}
