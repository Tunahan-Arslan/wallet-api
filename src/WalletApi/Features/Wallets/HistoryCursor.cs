using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace WalletApi.Features.Wallets;

/// <summary>
/// The opaque "continue from here" value of the history. It holds a ledger entry id, encrypted and
/// signed by ASP.NET Core Data Protection for one wallet: a client can neither read it, change it, nor
/// use it for another wallet.
/// </summary>
public sealed class HistoryCursor(IDataProtectionProvider dataProtection)
{
    /// <summary>Far longer than any real cursor; longer input is not even decoded.</summary>
    public const int MaxLength = 512;

    private IDataProtector ProtectorFor(long walletId) =>
        dataProtection.CreateProtector("wallet-history-cursor", walletId.ToString(CultureInfo.InvariantCulture));

    public string Encode(long walletId, long lastEntryId)
    {
        var id = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(id, lastEntryId);
        return Base64Url.EncodeToString(ProtectorFor(walletId).Protect(id));
    }

    public bool TryDecode(long walletId, string cursor, out long lastEntryId)
    {
        lastEntryId = 0;
        if (cursor.Length is 0 or > MaxLength || !Base64Url.IsValid(cursor))
        {
            return false;
        }

        var bytes = Base64Url.DecodeFromChars(cursor);

        // Several texts can decode to the same bytes; accept only the one that was handed out.
        if (Base64Url.EncodeToString(bytes) != cursor)
        {
            return false;
        }

        try
        {
            var id = ProtectorFor(walletId).Unprotect(bytes);
            lastEntryId = BinaryPrimitives.ReadInt64BigEndian(id);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
