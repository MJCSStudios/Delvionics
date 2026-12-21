using MJCS.Delvionics.Companion.Compatibility;

namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>
/// One companion per Windows session. A second launch asks the running copy to show its window and exits,
/// so two processes never compete for port 7443, the device registry or the TLS identity.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Session-local name. Other users on the same PC run their own companion.</summary>
    public const string DefaultName = @"Local\MJCS.Delvionics.Companion";

    private readonly Mutex mutex;
    private SingleInstance? compatibilityInstance;
    private readonly EventWaitHandle activation;
    private readonly EventWaitHandle quit;
    private RegisteredWaitHandle? registration;
    private RegisteredWaitHandle? quitRegistration;

    private SingleInstance(Mutex mutex, EventWaitHandle activation, EventWaitHandle quit)
    {
        this.mutex = mutex;
        this.activation = activation;
        this.quit = quit;
    }

    /// <summary>Claim the instance, or return null when another process already owns it.</summary>
    /// <param name="name">Kernel object name. Tests use a unique name.</param>
    public static SingleInstance? TryAcquire(string name = DefaultName) =>
        TryAcquire(name, name == DefaultName ? LegacyBranding.InstanceName : null);

    /// <summary>Claim a current name and an optional historical alias to prevent old and new builds running together.</summary>
    internal static SingleInstance? TryAcquire(string name, string? compatibilityName)
    {
        Mutex mutex = new(initiallyOwned: true, name, out bool created);
        if (!created)
        {
            bool owned;
            try
            {
                owned = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                // The previous owner crashed. Ownership passes to this process.
                owned = true;
            }
            if (!owned)
            {
                mutex.Dispose();
                return null;
            }
        }
        EventWaitHandle activation = new(false, EventResetMode.AutoReset, name + ".Show");
        EventWaitHandle quit = new(false, EventResetMode.AutoReset, name + ".Quit");
        SingleInstance instance = new(mutex, activation, quit);
        if (compatibilityName is not null)
        {
            instance.compatibilityInstance = TryAcquire(compatibilityName);
            if (instance.compatibilityInstance is null)
            {
                instance.Dispose();
                return null;
            }
        }
        return instance;
    }

    /// <summary>Ask the running instance to show its window. Returns false if none is listening.</summary>
    public static bool SignalExisting(string name = DefaultName)
    {
        if (!EventWaitHandle.TryOpenExisting(name + ".Show", out EventWaitHandle? existing))
            return name == DefaultName && SignalExisting(LegacyBranding.InstanceName);
        // Let the running copy take focus. Windows otherwise blocks background processes from activating a window.
        if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1);
        using (existing) return existing.Set();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>Ask the running instance to quit cleanly, as <c>--quit</c> does. Returns false if none is running.</summary>
    public static bool SignalQuit(string name = DefaultName)
    {
        if (!EventWaitHandle.TryOpenExisting(name + ".Quit", out EventWaitHandle? existing))
            return name == DefaultName && SignalQuit(LegacyBranding.InstanceName);
        using (existing) return existing.Set();
    }

    /// <summary>Invoke <paramref name="callback"/> on a thread-pool thread when a <c>--quit</c> launch signals.</summary>
    public void OnQuit(Action callback)
    {
        compatibilityInstance?.OnQuit(callback);
        quitRegistration?.Unregister(null);
        quitRegistration = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Invoke <paramref name="callback"/> on a thread-pool thread whenever another launch signals.</summary>
    public void OnActivation(Action callback)
    {
        compatibilityInstance?.OnActivation(callback);
        registration?.Unregister(null);
        registration = ThreadPool.RegisterWaitForSingleObject(activation, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Stop listening and release the instance for the next launch.</summary>
    public void Dispose()
    {
        compatibilityInstance?.Dispose();
        registration?.Unregister(null);
        quitRegistration?.Unregister(null);
        activation.Dispose();
        quit.Dispose();
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Released from a different thread. Closing the handle still frees it.
        }
        mutex.Dispose();
    }
}