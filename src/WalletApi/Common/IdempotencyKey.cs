using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WalletApi.Common;

/// <summary>Rules for the Idempotency-Key header and the fingerprint of the request sent with it.</summary>
public static class IdempotencyKey
{
    public const string HeaderName = "Idempotency-Key";
    public const int MaxLength = 64;

    private static readonly SearchValues<char> Allowed =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    /// <summary>1 to 64 letters, digits, '-' or '_'; a UUID fits.</summary>
    public static bool IsValid(string? key) =>
        key is { Length: > 0 and <= MaxLength } && !key.AsSpan().ContainsAnyExcept(Allowed);

    /// <summary>Tells whether a repeated key comes with the same operation and values.</summary>
    public static byte[] HashRequest(string operation, long amountMinor, Guid? recipient = null)
    {
        var request = string.Create(CultureInfo.InvariantCulture, $"{operation}|{amountMinor}");
        if (recipient is not null)
        {
            request += $"|{recipient:D}";
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(request));
    }
}
