using System.Globalization;

namespace Server.Utils;

public static class FileSizeFormatter
{
    public static string ToKilobytes(long sizeBytes) =>
        (sizeBytes / 1000m).ToString("N2", CultureInfo.InvariantCulture);
}
