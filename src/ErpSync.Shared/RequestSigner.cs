using System.Security.Cryptography;
using System.Text;

namespace ErpSync.Shared;

/// <summary>
/// Signs and checks requests from the bridge to the API with HMAC-SHA512.
///
/// Both sides know the same secret. The bridge computes HMAC(secret, timestamp + "\n" + body)
/// and sends it in a header. The API computes the same thing from what it received.
/// If even one byte of the body (or the timestamp) was changed on the way, the two won't match.
/// Without the secret, nobody can produce a matching signature.
///
/// This class lives in ErpSync.Shared so the bridge (#38) and the API use the exact same code.
/// </summary>
public static class RequestSigner
{
    public const string TimestampHeader = "X-ErpSync-Timestamp";
    public const string SignatureHeader = "X-ErpSync-Signature";

    /// <summary>The signature as 128 hex characters.</summary>
    public static string Sign(string secret, long timestamp, ReadOnlySpan<byte> body) =>
        Convert.ToHexString(ComputeHash(secret, timestamp, body));

    /// <summary>True only if the signature matches this secret, timestamp and body exactly.</summary>
    public static bool Verify(string secret, long timestamp, ReadOnlySpan<byte> body, string signature)
    {
        byte[] given;
        try
        {
            given = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false; // Not even hex: can't be a real signature.
        }

        // FixedTimeEquals takes the same time whether the first byte differs or the last one does.
        // A normal comparison stops at the first difference, and an attacker timing many attempts
        // could use that to guess a valid signature one byte at a time.
        return CryptographicOperations.FixedTimeEquals(given, ComputeHash(secret, timestamp, body));
    }

    private static byte[] ComputeHash(string secret, long timestamp, ReadOnlySpan<byte> body)
    {
        // The signed message is "<timestamp>\n<body bytes>". Including the timestamp means
        // an attacker can't take an old signed request and stick a fresh timestamp on it.
        var prefix = Encoding.UTF8.GetBytes($"{timestamp}\n");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(prefix.Length));

        return HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), message);
    }
}
