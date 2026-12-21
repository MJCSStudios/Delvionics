namespace MJCS.Delvionics.Companion.Compatibility;

/// <summary>Historical identifiers retained only to read existing installations and communicate with older clients.</summary>
internal static class LegacyBranding
{
    internal const string DirectoryName = "MJCS.StarDeck";
    internal const string InstanceName = @"Local\MJCS.StarDeck.Companion";
    internal const string DeviceCookie = "__Host-MJCS.StarDeck";
    internal const string RequestHeader = "X-StarDeck";
    internal const string PassphraseVariable = "STARDECK_PASSPHRASE";
    internal static readonly byte[] TlsPurpose = "MJCS.StarDeck.TLS.v1"u8.ToArray();
    internal static readonly byte[] AuthorityPurpose = "MJCS.StarDeck.CA.v1"u8.ToArray();
}