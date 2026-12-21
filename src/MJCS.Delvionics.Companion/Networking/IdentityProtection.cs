using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>Read current or historical DPAPI labels without replacing an unreadable identity.</summary>
[SupportedOSPlatform("windows")]
internal static class IdentityProtection
{
    internal static byte[] Unprotect(byte[] protectedData, byte[] purpose, byte[] previousPurpose)
    {
        try { return ProtectedData.Unprotect(protectedData, purpose, DataProtectionScope.CurrentUser); }
        catch (CryptographicException)
        {
            return ProtectedData.Unprotect(protectedData, previousPurpose, DataProtectionScope.CurrentUser);
        }
    }
}