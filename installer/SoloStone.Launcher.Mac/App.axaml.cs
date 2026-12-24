using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SoloStone
{
    public sealed class App : Application
    {
        public static MacLauncherBackend Backend { get; set; }
        public static bool ForceWizard { get; set; }

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var backend = Backend ?? new MacLauncherBackend();
                // On failure the launcher repeats the leased check and displays the reason.
                bool recovered = false;
                try { backend.Recover(); recovered = true; }
                catch (System.Exception ex) { System.Console.Error.WriteLine(ex.Message); }
                if (recovered && (ForceWizard || !backend.IsInstalled))
                    desktop.MainWindow = new WizardWindow(backend);
                else
                    desktop.MainWindow = new LauncherWindow(backend);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
