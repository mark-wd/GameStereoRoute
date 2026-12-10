// SPDX-License-Identifier: MPL-2.0
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("GameStereoRoute")]
[assembly: System.Reflection.AssemblyProduct("GameStereoRoute")]
[assembly: System.Reflection.AssemblyDescription("Separate game audio from Windows voice chat")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
// Without a declared target, .NET Framework applies 4.0 compatibility, which rejects the PNG frames in GameStereoRoute.ico.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace GameStereoRoute
{
    // The exit code of the guard process. The window reads it to explain why routing ended.
    internal enum GuardExit
    {
        Ok = 0,
        AnotherSession = 1,
        DeviceUnavailable = 2,
        ApplyFailed = 3,
        RestorePending = 4,
        Failed = 5
    }

    // Routing runs in a second process, the guard, so the previous defaults come back even if the window crashes or is killed.
    // The window owns a "lifetime" mutex named after the session id. The guard applies the routing and then waits for that mutex.
    // It gets the mutex when the window releases it to stop routing, or when the window dies, and then restores the defaults.
    internal static class Session
    {
        // Held by whichever process is changing or restoring the defaults, so two of them never overlap.
        const string RoutingLockName = @"Local\GameStereoRoute.Routing";

        internal static string LifetimeName(Guid id) { return @"Local\GameStereoRoute.Session." + id.ToString("N"); }

        internal static Process StartGuard(Guid id)
        {
            return Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--guard " + id.ToString("N"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
            });
        }

        // Windows abandons a mutex when its owning thread dies, including on a forced UI exit.
        // The waiting thread still becomes the owner, so an abandoned mutex counts as acquired.
        internal static bool Acquired(Mutex mutex, int wait)
        {
            try { return mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { return true; }
        }

        // Called by the window to finish a restore that an earlier session could not complete.
        internal static bool Recover()
        {
            using (var routingLock = new Mutex(false, RoutingLockName))
            {
                if (!Acquired(routingLock, 3000)) throw new InvalidOperationException("The previous session is still closing. Try again in a moment.");
                try { return Routing.Restore(); }
                finally { routingLock.ReleaseMutex(); }
            }
        }

        internal static GuardExit RunGuard(Guid id)
        {
            using (var lifetime = Mutex.OpenExisting(LifetimeName(id)))
            using (var routingLock = new Mutex(false, RoutingLockName))
            {
                if (!Acquired(routingLock, 0)) return GuardExit.AnotherSession;
                try
                {
                    if (File.Exists(Storage.RecoveryFile)) return GuardExit.RestorePending;
                    // The window stopped or died before routing began, so there is nothing to do.
                    if (Acquired(lifetime, 0)) return GuardExit.Ok;
                    Choices choices = Choices.Load();
                    if (!new Devices().Valid(choices)) return GuardExit.DeviceUnavailable;

                    var result = GuardExit.Ok;
                    try
                    {
                        if (new Routing(choices).Apply())
                        {
                            // Blocks for as long as the window keeps routing active.
                            Acquired(lifetime, Timeout.Infinite);
                        }
                        else result = GuardExit.ApplyFailed;
                    }
                    catch (Exception) { result = GuardExit.ApplyFailed; }
                    finally { if (!Routing.Restore()) result = GuardExit.RestorePending; }
                    return result;
                }
                finally { routingLock.ReleaseMutex(); }
            }
        }

        internal static string Describe(GuardExit exit)
        {
            switch (exit)
            {
                case GuardExit.AnotherSession: return "Another session is running. Close it before starting a new one.";
                case GuardExit.DeviceUnavailable: return "A selected device is unavailable. Refresh the list and check your choices.";
                case GuardExit.ApplyFailed: return "Windows could not apply the requested defaults. Check your sound devices and retry.";
                case GuardExit.RestorePending: return "Reconnect the original devices and click Refresh to retry restoring the previous defaults.";
                default: return "The routing process stopped. Click Refresh to check for settings that need to be restored.";
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length != 0)
            {
                Guid id;
                if (args.Length != 2 || args[0] != "--guard" || !Guid.TryParseExact(args[1], "N", out id)) return (int)GuardExit.Failed;
                try { return (int)Session.RunGuard(id); }
                catch (Exception) { return (int)GuardExit.Failed; }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var instance = new Mutex(false, @"Local\GameStereoRoute.Window"))
            {
                if (!Session.Acquired(instance, 0))
                {
                    MessageBox.Show("GameStereoRoute is already open. Check the taskbar for its window.", "GameStereoRoute");
                    return 1;
                }
                try { using (var window = new MainWindow()) Application.Run(window); }
                finally { instance.ReleaseMutex(); }
            }
            return 0;
        }
    }
}
