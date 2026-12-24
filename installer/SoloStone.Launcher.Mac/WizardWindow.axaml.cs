using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SoloStone
{
    public partial class WizardWindow : Window
    {
        readonly MacLauncherBackend backend;
        int page = 1;
        int sourceGen, targetGen;
        Verdict sourceVerdict;
        TargetResult targetResult;
        bool sourceChecking, targetChecking, running, done;
        CancellationTokenSource runCts;

        static readonly string[] RowLabels =
        {
            "Check your Hearthstone folder",
            "Check the copy location",
            "Copy Hearthstone and verify files",
            "Add SoloStone offline files and sign copy",
            "Verify macOS offline sandbox"
        };

        public WizardWindow() : this(new MacLauncherBackend()) { }

        public WizardWindow(MacLauncherBackend backend)
        {
            this.backend = backend;
            InitializeComponent();
            TargetBox.Text = backend.DefaultClientTarget;
            string detected = backend.FindClients().FirstOrDefault();
            if (!string.IsNullOrEmpty(detected))
                SourceBox.Text = detected;
            UpdatePage();
        }

        void UpdatePage()
        {
            Page1.IsVisible = page == 1;
            Page2.IsVisible = page == 2;
            Page3.IsVisible = page == 3;
            Page4.IsVisible = page == 4;
            Page5.IsVisible = page == 5;

            StepBadge.Text = "Step " + page + " of 5";
            PageTitle.Text = page switch
            {
                1 => "How SoloStone works",
                2 => "Your Hearthstone folder",
                3 => "Where to put the offline copy",
                4 => "What will happen",
                _ => done ? "SoloStone is ready" : "Setting up SoloStone"
            };

            BackButton.IsVisible = page > 1 && !(page == 5 && (running || done));
            CancelButton.IsVisible = !(page == 5 && done);
            CancelButton.Content = running ? "Cancel" : "Close";

            if (page == 2 && sourceVerdict == null && !sourceChecking)
                StartSourceCheck();
            if (page == 3 && targetResult == null && !targetChecking)
                StartTargetCheck();
            if (page == 4)
            {
                ReviewSource.Text = "• Source: " + MacHost.NormalizeClientFolder(SourceBox.Text);
                ReviewTarget.Text = "• Offline copy: " + (targetResult?.Target ?? TargetBox.Text);
            }

            UpdateButtons();
        }

        void UpdateButtons()
        {
            if (page == 1)
            {
                NextButton.Content = "Next";
                NextButton.IsEnabled = true;
            }
            else if (page == 2)
            {
                NextButton.Content = "Next";
                bool ok = !sourceChecking && sourceVerdict != null
                    && (sourceVerdict.Kind == VerdictKind.Allow
                        || (sourceVerdict.Kind == VerdictKind.Warning && WarningCheck.IsChecked == true));
                NextButton.IsEnabled = ok;
            }
            else if (page == 3)
            {
                NextButton.Content = "Next";
                NextButton.IsEnabled = !targetChecking && targetResult != null && targetResult.Problem == null;
            }
            else if (page == 4)
            {
                NextButton.Content = "Install";
                NextButton.IsEnabled = true;
            }
            else
            {
                NextButton.Content = done ? "Open SoloStone" : "Try again";
                NextButton.IsEnabled = !running;
                BackButton.IsEnabled = !running;
            }
        }

        void OnSourceChanged(object sender, TextChangedEventArgs e)
        {
            if (page == 2) StartSourceCheck();
            else sourceVerdict = null;
        }

        void OnRecheckSource(object sender, RoutedEventArgs e) => StartSourceCheck();

        void OnWarningChanged(object sender, RoutedEventArgs e) => UpdateButtons();

        void StartSourceCheck()
        {
            int gen = ++sourceGen;
            string text = (SourceBox.Text ?? "").Trim();
            sourceVerdict = null;
            WarningCheck.IsVisible = false;
            WarningCheck.IsChecked = false;
            targetResult = null;

            if (text.Length == 0)
            {
                sourceChecking = false;
                SourceHeadline.Text = Texts.FolderNone;
                SourceHeadline.Foreground = Brushes.Gray;
                SourceDetail.Text = "";
                SourceTested.Text = "";
                SourceFound.Text = "";
                UpdateButtons();
                return;
            }

            sourceChecking = true;
            SourceHeadline.Text = Texts.FolderChecking;
            SourceHeadline.ClearValue(TextBlock.ForegroundProperty);
            SourceDetail.Text = "";
            UpdateButtons();

            Task.Run(() =>
            {
                Verdict verdict;
                try { verdict = backend.CheckSourceClient(text); }
                catch (Exception ex) { verdict = ClientPolicy.Blocked(ex.Message); }

                Dispatcher.UIThread.Post(() =>
                {
                    if (gen != sourceGen) return;
                    sourceChecking = false;
                    sourceVerdict = verdict;
                    SourceHeadline.Text = Texts.Headline(verdict);
                    SourceDetail.Text = Texts.Detail(verdict);
                    SourceTested.Text = Texts.TestedLine(Texts.Version(verdict.TestedVersion, verdict.TestedBuild));
                    SourceFound.Text = Texts.YourLine(Texts.Version(verdict.FoundVersion, verdict.FoundBuild));
                    SourceHeadline.Foreground = verdict.Kind == VerdictKind.Allow
                        ? SolidColorBrush.Parse("#34C759")
                        : verdict.Kind == VerdictKind.Warning
                            ? SolidColorBrush.Parse("#E5A00D")
                            : SolidColorBrush.Parse("#FF453A");
                    WarningCheck.IsVisible = verdict.Kind == VerdictKind.Warning;
                    UpdateButtons();
                });
            });
        }

        void OnTargetChanged(object sender, TextChangedEventArgs e)
        {
            if (page == 3) StartTargetCheck();
            else targetResult = null;
        }

        void StartTargetCheck()
        {
            int gen = ++targetGen;
            string target = (TargetBox.Text ?? "").Trim();
            string source = (SourceBox.Text ?? "").Trim();
            targetChecking = true;
            targetResult = null;
            TargetStatus.Text = "Checking folder…";
            TargetStatus.ClearValue(TextBlock.ForegroundProperty);
            TargetSpace.Text = "";
            UpdateButtons();

            Task.Run(() =>
            {
                var result = backend.CheckTarget(target, source);
                Dispatcher.UIThread.Post(() =>
                {
                    if (gen != targetGen) return;
                    targetChecking = false;
                    targetResult = result;
                    if (result.Problem == null)
                    {
                        TargetStatus.Text = "This folder is ready for the offline copy.";
                        TargetStatus.Foreground = SolidColorBrush.Parse("#34C759");
                    }
                    else
                    {
                        TargetStatus.Text = result.Problem;
                        TargetStatus.Foreground = SolidColorBrush.Parse("#FF453A");
                    }
                    TargetSpace.Text = result.Required > 0 ? Texts.SpaceLine(result.Required, result.Free) : "";
                    UpdateButtons();
                });
            });
        }

        async void OnBrowseSource(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select your Hearthstone folder",
                AllowMultiple = false
            });
            var folder = picked.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(folder))
            {
                SourceBox.Text = MacHost.NormalizeClientFolder(folder);
                StartSourceCheck();
            }
        }

        async void OnBrowseTarget(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose where to put the offline copy",
                AllowMultiple = false
            });
            var folder = picked.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(folder))
            {
                string chosen = folder;
                if (Directory.Exists(chosen) && Directory.GetFileSystemEntries(chosen).Length > 0
                    && !string.Equals(Path.GetFileName(chosen), "SoloStone", StringComparison.OrdinalIgnoreCase))
                    chosen = Path.Combine(chosen, "SoloStone");
                TargetBox.Text = chosen;
                StartTargetCheck();
            }
        }

        void OnBack(object sender, RoutedEventArgs e)
        {
            if (page > 1 && !running)
            {
                page--;
                UpdatePage();
            }
        }

        void OnNext(object sender, RoutedEventArgs e)
        {
            if (page < 4)
            {
                page++;
                UpdatePage();
            }
            else if (page == 4)
            {
                page = 5;
                UpdatePage();
                RunSetup();
            }
            else if (done)
            {
                var launcher = new LauncherWindow(backend);
                launcher.Show();
                Close();
            }
            else
            {
                RunSetup();
            }
        }

        void OnCancel(object sender, RoutedEventArgs e)
        {
            if (running) runCts?.Cancel();
            else Close();
        }

        void SetRowState(int activeStep, bool failed = false, bool allDone = false)
        {
            TextBlock[] rows = { Row0, Row1, Row2, Row3, Row4 };
            for (int i = 0; i < rows.Length; i++)
            {
                string icon = allDone || i < activeStep ? "✓"
                    : i == activeStep ? (failed ? "✕" : "●")
                    : "○";
                rows[i].Text = icon + "  " + RowLabels[i];
                rows[i].Opacity = i > activeStep && !allDone ? 0.45 : 1.0;
                if (allDone || i < activeStep) rows[i].Foreground = SolidColorBrush.Parse("#34C759");
                else if (i == activeStep && failed) rows[i].Foreground = SolidColorBrush.Parse("#FF453A");
                else rows[i].ClearValue(TextBlock.ForegroundProperty);
            }
        }

        void RunSetup()
        {
            running = true;
            done = false;
            runCts = new CancellationTokenSource();
            SetupProgressBar.Value = 0;
            SetupProgressBar.IsIndeterminate = true;
            RunMessage.Text = "Starting setup…";
            SetRowState(0);
            UpdatePage();

            string source = MacHost.NormalizeClientFolder(SourceBox.Text);
            string target = targetResult?.Target ?? TargetBox.Text;
            bool accepted = WarningCheck.IsChecked == true;
            int currentStep = 0;

            Task.Run(() =>
            {
                try
                {
                    backend.Setup(source, target, accepted, (step, msg, doneBytes, totalBytes) =>
                    {
                        currentStep = step;
                        Dispatcher.UIThread.Post(() =>
                        {
                            SetRowState(step);
                            RunMessage.Text = msg;
                            if (totalBytes > 1)
                            {
                                SetupProgressBar.IsIndeterminate = false;
                                SetupProgressBar.Value = Math.Clamp((double)doneBytes / totalBytes * 100.0, 0, 100);
                            }
                            else
                            {
                                SetupProgressBar.IsIndeterminate = true;
                            }
                        });
                    }, runCts.Token);

                    Dispatcher.UIThread.Post(() =>
                    {
                        running = false;
                        done = true;
                        SetupProgressBar.IsIndeterminate = false;
                        SetupProgressBar.Value = 100;
                        SetRowState(5, allDone: true);
                        RunMessage.Text = "Setup complete. Your offline copy is ready to play.";
                        UpdatePage();
                    });
                }
                catch (OperationCanceledException)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        running = false;
                        SetupProgressBar.IsIndeterminate = false;
                        SetRowState(currentStep, failed: true);
                        RunMessage.Text = "Setup was cancelled.";
                        UpdatePage();
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        running = false;
                        SetupProgressBar.IsIndeterminate = false;
                        SetRowState(currentStep, failed: true);
                        RunMessage.Text = ex.Message;
                        UpdatePage();
                    });
                }
            });
        }
    }
}
