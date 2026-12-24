using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone.ClientSetup;

internal static class ClientSetup
{
#if SANDBOX_SETUP
    internal static readonly bool Sandbox = true;
    internal const string Title = "SoloStone 单机增强版";
#else
    internal static readonly bool Sandbox = false;
    internal const string Title = "SoloStone 对战平台";
#endif
    internal static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string Root => Path.Combine(AppData, "SoloStoneClients", Sandbox ? "Sandbox" : "Player");
    internal static string Mods => Path.Combine(AppData, "SoloStoneMods");
    private static string Args => Sandbox ? "launch --modded" : "";

    [STAThread]
    private static int Main(string[] args)
    {
#if QUICK_PLAY
        return QuickPlay.Run(args);
#else
        if (args.Length > 0)
        {
            try
            {
#if SANDBOX_SETUP
                if (args.Length == 2 && args[0] == "--verify-archive")
                {
                    ClientArchive.Open(args[1], null, _ => { }, default);
                    return 0;
                }
#endif
                if (args.Length == 1 && args[0] == "--self-test")
                {
                    // Exercise exactly the embedded package without launching a game or touching user settings.
                    string check = Path.Combine(Path.GetTempPath(), "solostone-install-test-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(check);
                    try
                    {
                        string first = Extract(check, _ => { }, default);
                        string again = Extract(check, _ => { }, default);
                        if (!File.Exists(first) || first != again) return 2;
                        return 0;
                    }
                    finally { if (Directory.Exists(check)) Directory.Delete(check, true); }
                }
                if (!Sandbox && args.Length == 1 && args[0] == "--install-only")
                {
                    string target = Extract(Root, _ => { }, default);
                    Shortcuts(target);
                    return 0;
                }
                return 64;
            }
            catch { return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallForm());
        return 0;
#endif
    }

    internal static string Extract(string root, Action<int> progress, CancellationToken token)
    {
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("SoloStone.Client.zip")
            ?? throw new InvalidDataException("安装资源不存在，请重新下载。");
        return BundleInstall.Install(source, root, Sandbox, progress, token);
    }

    [DataContract]
    private sealed class Release
    {
        [DataMember(Name = "version")] public string Version { get; set; } = "";
        [DataMember(Name = "releaseVersion")] public string Installed { get; set; } = "";
    }

    private static Release ReadRelease(string path)
    {
        using var file = File.OpenRead(path);
        return (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(file)!;
    }

    internal static bool AlreadyPrepared => File.Exists(Path.Combine(Mods, "install.json"));

    internal static string DetectGame()
    {
        string[] roots = { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Path.GetDirectoryName(Application.ExecutablePath)! };
        var search = roots.Concat(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .SelectMany(d => new[] { Path.Combine(d.RootDirectory.FullName, "Program Files (x86)"),
                Path.Combine(d.RootDirectory.FullName, "Games"), d.RootDirectory.FullName }));
        return search.Select(root => Path.Combine(root, "Hearthstone"))
            .FirstOrDefault(dir => File.Exists(Path.Combine(dir, "Hearthstone.exe"))) ?? "";
    }

    internal static void PrepareOffline(string exe, string source)
    {
        if (AlreadyPrepared)
        {
            string current = ReadRelease(Path.Combine(Mods, "install.json")).Installed;
            string desired = ReadRelease(Path.Combine(Path.GetDirectoryName(exe)!, "release.json")).Version;
            if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(desired))
                throw new InvalidOperationException("无法确认增强副本版本，请保留存档并检查安装记录。");
            if (current == desired) return;
            using var refresh = Process.Start(new ProcessStartInfo(exe, "refresh-sandbox --modded --quiet")
            { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false, CreateNoWindow = true });
            if (refresh == null) throw new InvalidOperationException("无法启动增强版更新。");
            refresh.WaitForExit();
            if (refresh.ExitCode != 0 || ReadRelease(Path.Combine(Mods, "install.json")).Installed != desired)
                throw new InvalidOperationException("更新未完成。请关闭游戏和启动器再运行本安装包。若加载器或本体版本不同，请按版本手册另行准备。");
            return;
        }
        source = Path.GetFullPath(source);
        if (!File.Exists(Path.Combine(source, "Hearthstone.exe"))) throw new InvalidDataException("请选择包含游戏主程序的原始目录。");
        using var process = Process.Start(new ProcessStartInfo(exe, "setup --modded --source \"" + source.TrimEnd('\\') + "\"")
        { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false });
        if (process == null) throw new InvalidOperationException("无法启动单机安装程序。");
        process.WaitForExit();
        if (process.ExitCode != 0 || !AlreadyPrepared)
            throw new InvalidOperationException("未完成增强副本准备。请核对版本、可用空间，确认战网和游戏已退出。");
    }

    internal static bool NeedsRefresh(string exe) => AlreadyPrepared &&
        ReadRelease(Path.Combine(Mods, "install.json")).Installed !=
        ReadRelease(Path.Combine(Path.GetDirectoryName(exe)!, "release.json")).Version;

    private static string LaunchArgs(bool unlocked) => unlocked && Sandbox ? Args + " --unlocked" : Args;
    internal static void Start(string exe, bool unlocked = false) => Process.Start(new ProcessStartInfo(exe, LaunchArgs(unlocked))
    {
        UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)!
    });

    internal static void Shortcuts(string exe, bool unlocked = false) =>
        Shortcuts(exe, unlocked && Sandbox ? "炉石传说 · 离线畅玩（全解锁）" : Title, LaunchArgs(unlocked), Root);

    internal static void Shortcuts(string exe, string title, string arguments, string owner)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("无法创建快捷方式。");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            foreach (var special in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
            {
                string parent = Environment.GetFolderPath(special);
                if (string.IsNullOrEmpty(parent)) continue;
                Directory.CreateDirectory(parent);
                string name = Path.Combine(parent, title + ".lnk");
                dynamic link = shell.CreateShortcut(name);
                try
                {
                    if (File.Exists(name) && !((string)link.TargetPath).StartsWith(owner + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                        throw new IOException("同名快捷方式属于其他程序，已保留。");
                    link.TargetPath = exe;
                    link.Arguments = arguments;
                    link.WorkingDirectory = Path.GetDirectoryName(exe);
                    link.IconLocation = exe + ",0";
                    link.Description = title;
                    link.Save();
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}

internal sealed class InstallForm : Form
{
    private readonly CheckBox desktop = new CheckBox { Text = "创建桌面和开始菜单快捷方式", Checked = true, AutoSize = true };
    private readonly CheckBox launch = new CheckBox { Text = "完成后立即打开", Checked = true, AutoSize = true };
    private readonly TextBox source = new TextBox { Width = 408, Anchor = AnchorStyles.Left };
    private readonly Button browse = new Button { Text = "选择目录", AutoSize = true };
    private readonly ProgressBar meter = new ProgressBar { Height = 8, Width = 510, Style = ProgressBarStyle.Continuous };
    private readonly Label note = new Label { AutoSize = true, MaximumSize = new Size(510, 0), ForeColor = Color.FromArgb(71, 91, 107) };
    private readonly Button action = new Button { Text = "一键安装", AutoSize = true, BackColor = Color.FromArgb(0, 102, 99),
        ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(26, 6, 26, 6) };
    private readonly CancellationTokenSource cancel = new CancellationTokenSource();
    private bool busy, preparing;
    private string? installed;

    internal bool Launched { get; private set; }
    private readonly bool unlocked;
    internal InstallForm(string? suggestedSource = null, bool unlocked = false)
    {
        this.unlocked = unlocked;
        Text = ClientSetup.Title + " · 安装";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.White;
        ForeColor = Color.FromArgb(25, 43, 61);
        Font = new Font("Microsoft YaHei UI", 10);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(26, 20, 26, 20);
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(560, 0), Padding = new Padding(2) };
        void Add(Control value) { value.Margin = new Padding(0, 0, 0, 13); stack.Controls.Add(value); }
        Add(new Label { Text = ClientSetup.Title, AutoSize = true, Font = new Font(Font.FontFamily, 19, FontStyle.Bold) });
        bool offline = ClientSetup.Sandbox, ready = offline && ClientSetup.AlreadyPrepared;
        Add(new Label { AutoSize = true, MaximumSize = new Size(510, 0), Text = offline
            ? ready ? "已检测到本机增强副本。安装器将核对版本并保留原有存档。"
                : "选择本机已有的游戏或已还原的历史版本。先退出战网和游戏，准备独立副本约需 13 GB 空间。"
            : "安装桌面玩家即可连接对战区、自由组牌和联机。无需安装游戏、战网或单独配置 .NET 运行时。" });
        if (offline && !ready)
        {
            try { source.Text = suggestedSource ?? ClientSetup.DetectGame(); } catch { source.Text = ""; }
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.Add(source); row.Controls.Add(browse); Add(row);
            browse.Click += (_, _) =>
            {
                using var picker = new FolderBrowserDialog { Description = "请选择包含 Hearthstone.exe 的目录", ShowNewFolderButton = false };
                if (picker.ShowDialog(this) == DialogResult.OK) source.Text = picker.SelectedPath;
            };
        }
#if SANDBOX_SETUP
        if (!ready)
        {
            var restore = new Button { Text = "从个人版本备份导入…", AutoSize = true };
            restore.Click += (_, _) =>
            {
                if (busy) return;
                using var picker = new OpenFileDialog { Title = "选择自己保存的原始客户端备份", Filter = "独立客户端版本 (*.ssclient)|*.ssclient" };
                if (picker.ShowDialog(this) == DialogResult.OK) source.Text = picker.FileName;
            };
            Add(restore);
        }
        var capture = new Button { Text = "备份现有游戏版本…", AutoSize = true };
        capture.Click += async (_, _) => await Backup();
        Add(capture);
#endif
        Add(desktop); Add(launch); Add(meter);
        note.Text = "仅为当前用户安装。重复安装会先校验文件。";
        Add(note); Add(action);
        Controls.Add(stack);
        AcceptButton = action;
        action.Click += async (_, _) => await Install();
        FormClosing += (_, e) =>
        {
            if (!busy) return;
            e.Cancel = true;
            if (!preparing) { cancel.Cancel(); note.Text = "正在取消…"; }
            else note.Text = "请先在副本准备窗口完成或取消当前操作。";
        };
        FormClosed += (_, _) => cancel.Dispose();
    }

#if SANDBOX_SETUP
    private async Task Backup()
    {
        if (busy) return;
        using var picker = new FolderBrowserDialog { Description = "选择原始游戏目录，不要选择已安装插件的副本", ShowNewFolderButton = false };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        using var save = new SaveFileDialog { Title = "选择本机私人备份位置", Filter = "独立客户端版本 (*.ssclient)|*.ssclient",
            DefaultExt = "ssclient", FileName = "Hearthstone-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".ssclient" };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        busy = true;
        action.Enabled = false;
        try
        {
            note.Text = "正在为个人使用备份运行文件。请不要启动或更新游戏…";
            string folder = picker.SelectedPath, file = save.FileName;
            IProgress<int> progress = new Progress<int>(p => meter.Value = p);
            var index = await Task.Run(() => ClientArchive.Capture(folder, file, progress.Report, cancel.Token));
            note.Text = "已备份 " + index.Client + "，请将版本文件和同名 .sha256 一起保管。";
        }
        catch (OperationCanceledException) { busy = false; Close(); }
        catch (Exception error) { note.Text = error.Message; }
        finally { busy = false; if (!IsDisposed) action.Enabled = true; }
    }
#endif

    private async Task Install()
    {
        if (busy) return;
        busy = true;
        action.Enabled = desktop.Enabled = launch.Enabled = browse.Enabled = source.Enabled = false;
        bool finish = false;
        try
        {
            if (installed == null)
            {
                bool wantsSource = ClientSetup.Sandbox && !ClientSetup.AlreadyPrepared;
                string folder = source.Text.Trim().Trim('"');
#if SANDBOX_SETUP
                if (wantsSource && folder.EndsWith(".ssclient", StringComparison.OrdinalIgnoreCase))
                {
                    if (MessageBox.Show(this, "请仅导入自己保管的可信备份。将在备份旁还原原始目录，随后创建隔离副本。两处各需一个游戏目录的空间。",
                        Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                    string restored = Path.Combine(Path.GetDirectoryName(folder)!, Path.GetFileNameWithoutExtension(folder) + "-restored");
                    IProgress<int> restoreProgress = new Progress<int>(p => meter.Value = p);
                    note.Text = "正在核对备份并还原游戏…";
                    await Task.Run(() => ClientArchive.Open(folder, restored, restoreProgress.Report, cancel.Token));
                    source.Text = folder = restored;
                }
#endif
                if (wantsSource && !File.Exists(Path.Combine(folder, "Hearthstone.exe")))
                    throw new InvalidDataException("请先选择游戏目录。");
                note.Text = "正在安装并校验文件…";
                var progress = new Progress<int>(p => meter.Value = p);
                string exe = await Task.Run(() => ClientSetup.Extract(ClientSetup.Root,
                    p => ((IProgress<int>)progress).Report(p), cancel.Token));
                if (ClientSetup.Sandbox)
                {
                    bool update = ClientSetup.NeedsRefresh(exe);
                    if (update && MessageBox.Show(this, "已找到旧版增强程序。是否保留现有游戏和存档，只备份并更新 SoloStone 的插件与规则引擎？",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    {
                        note.Text = "已保留原来的增强副本和快捷方式。";
                        return;
                    }
                    preparing = true;
                    note.Text = update ? "正在备份并更新插件与规则引擎…" : "正在准备隔离副本，请在弹出的窗口完成操作。";
                    await Task.Run(() => ClientSetup.PrepareOffline(exe, folder));
                }
                installed = exe;
                if (desktop.Checked) ClientSetup.Shortcuts(exe, unlocked);
            }
            if (launch.Checked || action.Text == "打开")
            {
                ClientSetup.Start(installed, unlocked);
                Launched = true;
                finish = true;
            }
            else { note.Text = "安装完成。程序目录  " + Path.GetDirectoryName(installed); action.Text = "打开"; }
        }
        catch (OperationCanceledException) { finish = true; }
        catch (Exception error)
        {
            note.Text = (installed == null ? "" : "程序已安装。") + error.Message;
            if (installed != null) action.Text = "打开";
        }
        finally
        {
            busy = preparing = false;
            action.Enabled = desktop.Enabled = launch.Enabled = browse.Enabled = source.Enabled = true;
        }
        if (finish) Close();
    }
}
