using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tests;

/// <summary>Run desktop assertions on an STA thread with a real, bounded WinForms message loop.</summary>
internal static class WinFormsTest
{
    internal static void Run(Action body) => Run(() => { body(); return Task.CompletedTask; });

    internal static void Run(Func<Task> body)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            using ApplicationContext loop = new();
            using System.Windows.Forms.Timer timeout = new() { Interval = 30000 };
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            timeout.Tick += (_, _) =>
            {
                failure = ExceptionDispatchInfo.Capture(new TimeoutException("Desktop test exceeded 30 seconds."));
                loop.ExitThread();
            };
            SynchronizationContext.Current!.Post(async _ =>
            {
                try { await body(); }
                catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
                finally { loop.ExitThread(); }
            }, null);
            timeout.Start();
            Application.Run(loop);
            SynchronizationContext.SetSynchronizationContext(null);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(40)), "Desktop test thread did not exit.");
        failure?.Throw();
    }

    internal static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));

    internal static void Show(Form form)
    {
        form.ShowInTaskbar = false;
        form.Opacity = 0;
        form.Show();
    }

    internal static async Task WaitFor(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }
}