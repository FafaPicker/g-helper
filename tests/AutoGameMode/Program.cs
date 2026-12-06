using GHelper.AutoGameMode;
using System.Diagnostics;

if (args.Length == 1 && args[0] == "--process-lifetime-probe")
{
    Thread.Sleep(Timeout.Infinite);
    return;
}

var now = DateTimeOffset.UtcNow;
var state = new GameModeState();
var silent = GamePerformanceMode.Silent;
var turbo = GamePerformanceMode.Turbo;

if (state.Evaluate(silent, turbo, now, immediate: true) != silent)
    throw new Exception("Enabling auto mode without games must select silent immediately.");
if (state.Evaluate(turbo, silent, now) != turbo || state.SwitchAt != null)
    throw new Exception("A running game must select turbo immediately.");
if (state.Evaluate(silent, turbo, now) != null || state.Evaluate(silent, turbo, now.AddSeconds(4), cpuLoadPercent: 5) != null)
    throw new Exception("The last game exiting must preserve turbo for five seconds regardless of low CPU load.");
if (state.Evaluate(silent, turbo, now.AddSeconds(5), cpuLoadPercent: 45) != null)
    throw new Exception("High CPU load after cooldown must defer downgrade.");
if (state.Evaluate(silent, turbo, now.AddSeconds(6), cpuLoadPercent: 12) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(7), cpuLoadPercent: 15) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(8), cpuLoadPercent: 30) != null)
    throw new Exception("Transient low CPU load interrupted by a spike must not downgrade.");
if (state.Evaluate(silent, turbo, now.AddSeconds(9), cpuLoadPercent: 10) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(11), cpuLoadPercent: 10) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(12), cpuLoadPercent: 10) != silent)
    throw new Exception("Sustained low CPU load for three seconds after cooldown must downgrade to silent.");

state.Reset();
state.Evaluate(silent, turbo, now);
if (state.Evaluate(silent, turbo, now.AddSeconds(5), cpuLoadPercent: null) != null)
    throw new Exception("Missing CPU load sample must keep waiting rather than downgrading early.");
if (state.Evaluate(silent, turbo, now.AddSeconds(45), cpuLoadPercent: null) != silent)
    throw new Exception("Missing CPU load samples must still fall back to silent after the maximum wait.");

state.Reset();
state.Evaluate(silent, turbo, now);
if (state.Evaluate(silent, turbo, now.AddSeconds(44), cpuLoadPercent: 80) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(45), cpuLoadPercent: 80) != silent)
    throw new Exception("Persistent high CPU load must fall back to silent after the maximum wait.");

state.Reset();
state.Evaluate(silent, turbo, now);
if (state.Evaluate(turbo, turbo, now.AddSeconds(2)) != turbo || state.SwitchAt != null)
    throw new Exception("Another running game must cancel the pending silent transition.");
state.Evaluate(silent, turbo, now.AddSeconds(3));
if (state.Evaluate(silent, turbo, now.AddSeconds(7), cpuLoadPercent: 5) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(8), cpuLoadPercent: 5) != null ||
    state.Evaluate(silent, turbo, now.AddSeconds(11), cpuLoadPercent: 5) != silent)
    throw new Exception("A later exit must receive a new cooldown and low-load hold period.");

state.Reset();
if (state.SwitchAt != null || state.Evaluate(turbo, silent, now, immediate: true) != turbo)
    throw new Exception("Re-enabling must discard pending work and inspect current games.");

foreach (string launcher in new[] { "WeGame.exe", "LeagueClient.exe", "LeagueClientUx.exe", "steam.exe" })
    if (!GameEntry.IsLauncher(launcher)) throw new Exception("Launcher must not trigger turbo: " + launcher);
if (GameEntry.IsLauncher("League of Legends.exe"))
    throw new Exception("The actual LOL game must remain selectable.");

Console.WriteLine("PASS: initial check, immediate turbo, delayed silent, cancellation, re-enable and launcher exclusions.");

var cpuMonitor = new SystemCpuLoadMonitor();
if (cpuMonitor.Sample() != null)
    throw new Exception("First CPU load sample must establish a baseline and return null.");
Thread.Sleep(50);
double? firstReading = cpuMonitor.Sample();
if (firstReading == null || firstReading < 0 || firstReading > 100)
    throw new Exception("Second CPU load sample must return a valid percentage in [0, 100].");
cpuMonitor.Reset();
if (cpuMonitor.Sample() != null)
    throw new Exception("CPU load monitor must return null again after Reset.");
Console.WriteLine($"PASS: SystemCpuLoadMonitor real sampling ({firstReading:F1}% CPU).");

using var processTracker = new GameProcessTracker();
using var exitNotification = new AutoResetEvent(false);
processTracker.ProcessExited += () => exitNotification.Set();
var probeIds = new List<int>();
try
{
    for (int index = 0; index < 2; index++)
    {
        var probe = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--process-lifetime-probe")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        probeIds.Add(probe.Id);
        if (!processTracker.Track(probe)) throw new Exception("A new process must be tracked.");
    }
    foreach (int processId in probeIds)
    {
        using var probe = Process.GetProcessById(processId);
        probe.Kill();
        if (!exitNotification.WaitOne(5000))
            throw new Exception("Real process exit must trigger a notification without WMI stop events.");
    }
    Console.WriteLine("PASS: real process exit notifications for two tracked processes.");
}
finally
{
    foreach (int processId in probeIds)
    {
        try
        {
            using var probe = Process.GetProcessById(processId);
            if (!probe.HasExited) probe.Kill();
        }
        catch (ArgumentException) { }
    }
}
