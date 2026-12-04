using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge.Fingerprinting;

/// <summary>
/// Turns a row into a short, fixed-length "fingerprint" (a SHA-256 hash, as 64 hex characters).
/// Same contents in = same fingerprint out, every time, on any PC.
/// Change any value (or null it) and the fingerprint changes.
/// </summary>
public static class RowFingerprinter
{
    public static string Compute(ErpRow row)
    {
        var text = new StringBuilder();

        // Sort the column names so the result never depends on the order they were read in.
        foreach (var column in row.Values.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            var value = Format(row.Values[column]);

            // Write each part with its length in front ("4:Item"), so values can never run into
            // each other. Without it, "AB" + "C" and "A" + "BC" would give the same text.
            // A null is written as "~", which no real value can produce because real values start with a digit.
            text.Append(column.Length).Append(':').Append(column.ToUpperInvariant());
            text.Append(value is null ? "~" : $"{value.Length}:{value}");
            text.Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        return Convert.ToHexString(hash);
    }

    // Turn a value into text the same way regardless of the PC's regional settings
    // (so 12.5 is never written "12,5").
    private static string? Format(object? value) => value switch
    {
        null => null,
        string s => s,
        bool b => b ? "1" : "0",
        DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("O", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
