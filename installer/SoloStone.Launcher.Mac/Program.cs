using System;
using System.Linq;
using System.Threading;
using Avalonia;

namespace SoloStone
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string root = ArgValue(args, "--root");
            string bundle = ArgValue(args, "--bundle");
            string source = ArgValue(args, "--source");
            string target = ArgValue(args, "--client");
            bool quiet = args.Contains("--quiet");
            bool acceptWarning = args.Contains("--accept-warning");
            bool allowNoRollback = args.Contains("--no-rollback");
            bool deleteSaves = args.Contains("--delete-saves");
            string command = args.FirstOrDefault(a => !a.StartsWith("-", StringComparison.Ordinal)) ?? "launch";

            var backend = new MacLauncherBackend(root, bundle);

            if (quiet)
            {
                try
                {
                    if (command == "status")
                    {
                        var status = backend.LoadStatus();
                        if (status.Record == null)
                        {
                            Console.WriteLine(status.Error != null ? "Error: " + status.Error : "Not installed.");
                            return status.Error != null ? 1 : 0;
                        }
                        Console.WriteLine("Installed: " + status.Record.ReleaseVersion + " | Client: " + status.Record.ClientVersion + " | " + status.Verdict?.KindName);
                        if (status.ClientBackup != null)
                            Console.WriteLine("Backup: " + status.ClientBackup.ClientVersion + " (" + ClientUpgrade.Gb(status.ClientBackup.Bytes) + ")");
                        return 0;
                    }
                    if (command == "check-client")
                    {
                        var v = backend.CheckSourceClient(source ?? backend.FindClients().FirstOrDefault() ?? "");
                        Console.WriteLine(v.KindName + ": " + v.Message);
                        return v.Kind == VerdictKind.Block ? 1 : 0;
                    }
                    if (command == "check-updates")
                    {
                        var u = backend.CheckUpdates(CancellationToken.None);
                        Console.WriteLine(u.State + ": " + u.Message);
                        return u.State == UpdateState.Failed ? 1 : 0;
                    }
                    if (command == "recover")
                    {
                        string note = backend.Recover();
                        Console.WriteLine(note ?? "Nothing to recover.");
                        return 0;
                    }
                    if (command == "setup")
                    {
                        string src = source ?? backend.FindClients().FirstOrDefault()
                            ?? throw new InvalidOperationException("No Hearthstone folder found. Pass --source <folder>.");
                        string dst = target ?? backend.DefaultClientTarget;
                        backend.Setup(src, dst, acceptWarning, (step, msg, _, _) => Console.WriteLine("[" + (step + 1) + "/5] " + msg), CancellationToken.None);
                        Console.WriteLine("Setup complete.");
                        return 0;
                    }
                    if (command == "upgrade-client")
                    {
                        string src = source ?? backend.FindClients().FirstOrDefault()
                            ?? throw new InvalidOperationException("No Hearthstone folder found. Pass --source <folder>.");
                        var res = backend.UpgradeClient(src, acceptWarning, allowNoRollback, Console.WriteLine, CancellationToken.None);
                        Console.WriteLine("Client updated to " + res.Record.ClientVersion + (res.BackupCreated ? " (rollback backup saved)." : "."));
                        return 0;
                    }
                    if (command == "rollback")
                    {
                        var res = backend.RollbackClient();
                        Console.WriteLine("Restored previous client copy: " + res.RestoredVersion);
                        return 0;
                    }
                    if (command == "delete-backup")
                    {
                        long freed = backend.DeleteClientBackup();
                        Console.WriteLine(freed > 0 ? "Deleted backup (" + ClientUpgrade.Gb(freed) + ")." : "No client backup present.");
                        return 0;
                    }
                    if (command == "launch")
                    {
                        return backend.Launch(acceptWarning, Console.WriteLine);
                    }
                    if (command == "uninstall")
                    {
                        backend.Uninstall(deleteSaves);
                        Console.WriteLine("Uninstalled.");
                        return 0;
                    }
                    Console.Error.WriteLine("Unknown command: " + command);
                    return 1;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }
            }

            App.Backend = backend;
            App.ForceWizard = command == "wizard";
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }

        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();

        static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }
    }
}
