using Microsoft.CSharp.RuntimeBinder;
using MJCS.Delvionics.Companion.Hosting;
using System.Runtime.InteropServices;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>Reads Windows Firewall rules, and adds one narrow rule when run as administrator.</summary>
internal static class FirewallAccess
{
    internal const string RuleName = "MJCS Delvionics";
    private const int Tcp = 6, AnyProtocol = 256, Inbound = 1, Block = 0, AllowAction = 1, PrivateProfile = 2;

    /// <summary>Read the current state. Needs no administrator rights.</summary>
    internal static FirewallState Read(string? executable, int port)
    {
        if (!StartupRegistration.CanRegister(executable)) return FirewallState.Unknown;
        try
        {
            dynamic policy = Create("HNetCfg.FwPolicy2");
            FirewallState state = Evaluate(Rules(policy), executable!, port);
            return state == FirewallState.Allowed && ((int)policy.CurrentProfileTypes & PrivateProfile) == 0
                ? FirewallState.PublicNetwork : state;
        }
        catch (Exception error) when (IsExpected(error))
        {
            return FirewallState.Unknown;
        }
    }

    /// <summary>Add a narrow private rule without weakening existing firewall policy. Needs administrator rights.</summary>
    internal static bool Allow(string? executable, int port)
    {
        if (!StartupRegistration.CanRegister(executable)) return false;
        try
        {
            dynamic policy = Create("HNetCfg.FwPolicy2");
            List<FirewallRule> existing = Rules(policy);
            return AddPrivateException(existing, executable!, port, rule => policy.Rules.Add(rule));
        }
        catch (Exception error) when (IsExpected(error))
        {
            return false;
        }
    }

    /// <summary>Respect matching block rules on every profile and port; never delete or disable another rule.</summary>
    internal static bool AddPrivateException(IEnumerable<FirewallRule> rules, string executable, int port, Action<object> add)
    {
        FirewallState state = Evaluate(rules, executable, port);
        if (state == FirewallState.Blocked) return false;
        if (state == FirewallState.Allowed) return true;
        add(NewRule(executable, port));
        return true;
    }

    /// <summary>This executable and TCP port only, from the local subnet, on private networks.</summary>
    internal static object NewRule(string executable, int port)
    {
        dynamic rule = Create("HNetCfg.FWRule");
        rule.Name = RuleName;
        rule.Description = "Lets phones and tablets on your private network open the Delvionics dashboard.";
        rule.ApplicationName = executable;
        // Windows accepts ports only after the protocol is set.
        rule.Protocol = Tcp;
        rule.LocalPorts = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        rule.RemoteAddresses = "LocalSubnet";
        rule.Direction = Inbound;
        rule.Profiles = PrivateProfile;
        rule.Action = AllowAction;
        rule.Enabled = true;
        return rule;
    }

    /// <summary>Decide from the rules alone. A matching block rule wins, as it does in Windows.</summary>
    internal static FirewallState Evaluate(IEnumerable<FirewallRule> rules, string executable, int port)
    {
        FirewallRule[] matching = rules.Where(rule => Applies(rule, executable, port)).ToArray();
        return matching.Any(rule => !rule.Allow) ? FirewallState.Blocked
            : matching.Length > 0 ? FirewallState.Allowed : FirewallState.NotAllowed;
    }

    internal static FirewallRule Describe(dynamic rule) => new((bool)rule.Enabled, (int)rule.Direction == Inbound, (int)rule.Action != Block,
        (int)rule.Protocol, (string?)rule.LocalPorts, (string?)rule.ApplicationName, (int)rule.Profiles);

    private static List<FirewallRule> Rules(dynamic policy)
    {
        List<FirewallRule> rules = [];
        foreach (dynamic rule in policy.Rules) rules.Add(Describe(rule));
        return rules;
    }

    private static bool Applies(FirewallRule rule, string executable, int port) =>
        rule.Enabled && rule.Inbound && (rule.Profiles & PrivateProfile) != 0 && (rule.Protocol is Tcp or AnyProtocol) &&
        rule.Application is not null &&
        string.Equals(Environment.ExpandEnvironmentVariables(rule.Application), executable, StringComparison.OrdinalIgnoreCase) &&
        Covers(rule.Ports, port);

    private static bool Covers(string? ports, int port) =>
        string.IsNullOrWhiteSpace(ports) || ports.Split(',', StringSplitOptions.TrimEntries).Any(part =>
        {
            if (part == "*") return true;
            string[] ends = part.Split('-');
            return int.TryParse(ends[0], out int low) && int.TryParse(ends[^1], out int high) && port >= low && port <= high;
        });

    private static object Create(string id) => Activator.CreateInstance(Type.GetTypeFromProgID(id, throwOnError: true)!)!;

    private static bool IsExpected(Exception error) =>
        error is COMException or UnauthorizedAccessException or FileNotFoundException or ArgumentException or InvalidCastException or RuntimeBinderException;
}
