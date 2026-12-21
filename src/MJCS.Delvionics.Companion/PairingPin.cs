using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MJCS.Delvionics.Companion;

/// <summary>Process-wide single-use challenge. Only the local desktop app can issue a new one.</summary>
public sealed class PairingPin(TimeProvider clock)
{
    private readonly Lock gate = new();
    private byte[] digits = [];
    private DateTimeOffset expires;
    private int attempts;

    /// <summary>Invalidate any previous PIN and return six digits for display on the PC.</summary>
    public string Issue()
    {
        lock (gate)
        {
            string pin = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(CultureInfo.InvariantCulture);
            digits = Encoding.ASCII.GetBytes(pin);
            expires = clock.GetUtcNow().AddMinutes(5);
            attempts = 5;
            return pin;
        }
    }

    /// <summary>When the current code stops working, or null before the first code is issued.</summary>
    public DateTimeOffset? Expires
    {
        get
        {
            lock (gate) return digits.Length == 0 ? null : expires;
        }
    }

    /// <summary>True while the current code is unexpired, unused and has guesses remaining.</summary>
    public bool IsActive
    {
        get
        {
            lock (gate) return attempts > 0 && clock.GetUtcNow() < expires;
        }
    }

    /// <summary>Consume a guess and invalidate the challenge atomically on success.</summary>
    public bool Redeem(string? input)
    {
        lock (gate)
        {
            if (attempts == 0 || clock.GetUtcNow() >= expires)
                return false;
            attempts--;
            if (input?.Length != 6 || !CryptographicOperations.FixedTimeEquals(digits, Encoding.UTF8.GetBytes(input)))
                return false;
            attempts = 0;
            return true;
        }
    }
}
