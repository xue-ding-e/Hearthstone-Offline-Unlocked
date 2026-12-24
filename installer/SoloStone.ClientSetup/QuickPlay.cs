#if QUICK_PLAY
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone.ClientSetup;

internal sealed class QuickPlay : Form
{
    private static readonly string Offline = Path.Combine(ClientSetup.AppData, "SoloStoneClients", "Practice");
    private static readonly string Players = Path.Combine(ClientSetup.AppData, "SoloStoneClients", "Player");
    private static readonly string? TestSite = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(m => m.Key == "TestSite")?.Value;
    private readonly TextBox address = new() { Width = 248, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label note = new() { AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Color.FromArgb(67, 89, 107) };
    private readonly ProgressBar meter = new() { Width = 504, Height = 8 };
    private readonly CheckBox shortcuts = new() { Checked = true, Text = "创建桌面和开始菜单快捷方式", AutoSize = true };
    private readonly FlowLayoutPanel actions = new() { WrapContents = false, AutoSize = true };
    private readonly CancellationTokenSource cancel = new();
    private bool busy, preparing;
    private readonly Label updateState = new() { AutoSize = true, MaximumSize = new Size(504, 0), ForeColor = Color.FromArgb(0, 90, 80) };

    private static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
        ?? throw new InvalidDataException("缺少启动资源，请重新下载完整包。");

    private static string Player(string root, Action<int> progress, CancellationToken token)
    {
        using var data = Resource(QuickProfile.PlayerResource);
        return BundleInstall.Install(data, root, false, progress, token);
    }

    private static string Practice(string root, Action<int> progress, CancellationToken token)
    {
        using var data = Resource(QuickProfile.PlayerResource);
        using var local = Resource(QuickProfile.PracticeResource);
        return BundleInstall.Install(data, root, false, progress, token, local);
    }

    private static int Test(IPEndPoint endpoint)
    {
        var temp = Path.Combine(Path.GetTempPath(), "solostone-play-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var player = Player(Path.Combine(temp, "p"), _ => { }, default);
            var sandbox = ClientSetup.Extract(Path.Combine(temp, "s"), _ => { }, default);
            var drill = Practice(Path.Combine(temp, "d"), _ => { }, default);
            return File.Exists(player) && File.Exists(sandbox) && File.Exists(drill) &&
                Practice(Path.Combine(temp, "d"), _ => { }, default) == drill &&
                Player(Path.Combine(temp, "p"), _ => { }, default) == player &&
                ClientSetup.Extract(Path.Combine(temp, "s"), _ => { }, default) == sandbox &&
                QuickProfile.Arguments("--connect", endpoint).EndsWith(" " + endpoint.Port) &&
                PlayerArgs("--linked", endpoint) == (TestSite == null ? QuickProfile.Arguments("--linked", endpoint)
                    : "--linked --secure-site " + TestSite) ? 0 : 1;
        }
        finally { Directory.Delete(temp, true); }
    }

    internal static int Run(string[] args)
    {
        bool test = args.Length == 1 && args[0] == "--self-test";
        try
        {
            using var source = Resource(QuickProfile.EndpointResource);
            var endpoint = QuickProfile.Read(source);
            if (test) return Test(endpoint);
            if (args.Length > 1 || args.Length == 1 && args[0] != "--connect" && args[0] != "--create" &&
                args[0] != "--pair" && args[0] != "--practice" && args[0] != "--unlocked" && args[0] != "--linked" && args[0] != "--companion" && args[0] != "--solo") return 64;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var form = new QuickPlay(endpoint);
            if (args.Length == 1) form.Shown += async (_, _) => await form.Launch(args[0]);
            Application.Run(form);
            return 0;
        }
        catch (Exception error)
        {
            if (!test) MessageBox.Show(error.Message, "SoloStone 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    internal QuickPlay(IPEndPoint endpoint)
    {
        Text = "炉石传说离线畅玩版 · 社区项目";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.White;
        ForeColor = Color.FromArgb(27, 45, 62);
        Font = new Font("Microsoft YaHei UI", 10);
        Padding = new Padding(26, 20, 26, 20);
        var panel = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, FlowDirection = FlowDirection.TopDown, MaximumSize = new Size(558, 0) };
        void Add(Control item) { item.Margin = new Padding(0, 0, 0, 14); panel.Controls.Add(item); }
        Add(new Label { AutoSize = true, Text = "炉石传说离线畅玩版", Font = new Font(Font.FontFamily, 21, FontStyle.Bold) });
        Add(new Label { AutoSize = true, Text = "Hearthstone Offline Unlocked   /   基于 SoloStone 的非官方社区项目" });
        var local = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var unlocked = Key("直接开玩 · 全解锁", "--unlocked", true);
        local.Controls.Add(unlocked);
        local.Controls.Add(Key("原版进度模式", "--solo"));
        local.Controls.Add(Key("桌面离线练习", "--practice"));
        Add(local);
        Add(new Label { AutoSize = true, MaximumSize = new Size(508, 0),
            Text = "畅玩模式无需选档，自动保留套牌和偏好。主界面按 F7 可调整全卡、外观、金色优先、金币和粉尘。原版进度独立保存。" });
        Add(new Label { AutoSize = true, Text = "联机对战", Font = new Font(Font.FontFamily, 12, FontStyle.Bold) });
        address.Text = TestSite ?? endpoint.ToString();
        address.ReadOnly = TestSite != null;
        var row = new FlowLayoutPanel { WrapContents = false, AutoSize = true };
        row.Controls.Add(new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = "对战区" });
        row.Controls.Add(address);
        row.Controls.Add(new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = TestSite == null ? "已预填，可修改" : "加密测试服" });
        Add(row);
        Button Key(string text, string mode, bool primary = false)
        {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(158, 45),
                BackColor = primary ? Color.FromArgb(0, 102, 99) : Color.FromArgb(231, 242, 244),
                ForeColor = primary ? Color.White : ForeColor, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 0, 14, 0) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += async (_, _) => await Launch(mode);
            return button;
        }
        var join = Key("进入大厅", "--connect", true);
        actions.Controls.Add(join);
        actions.Controls.Add(Key("创建房间", "--create"));
        actions.Controls.Add(Key("同机双窗口", "--pair"));
        Add(actions);
        var linked = Key("游戏内联机 · 好友约战", "--linked", true);
        linked.Dock = DockStyle.Fill;
        Add(linked);
        Add(new Label { AutoSize = true, MaximumSize = new Size(510, 0), Text = "游戏内联机会同时打开畅玩版和桌面玩家端，身份上线后可在主页按 F6 约战、F9 操作。普通桌面联机无需游戏本体。" });
        Add(new Label { AutoSize = true, MaximumSize = new Size(510, 0),
            Text = "离线练习无需本体，电脑断网也可自由组牌对战。原版界面的增强模式需要自己的游戏目录或个人版本备份。" });
        Add(shortcuts);
        ConfigureUpdates(Add);
        Add(meter);
        note.Text = "无需解压。首次运行会将程序放入当前用户目录。";
        Add(note);
        Controls.Add(panel);
        AcceptButton = unlocked;
        actions.EnabledChanged += (_, _) => linked.Enabled = local.Enabled = actions.Enabled;
        FormClosing += (_, e) =>
        {
            if (!busy) return;
            e.Cancel = true;
            if (!preparing) { cancel.Cancel(); note.Text = "正在取消…"; }
            else note.Text = "请等待副本准备完成或在准备窗口取消。";
        };
        FormClosed += (_, _) => cancel.Dispose();
    }

    private static bool Preference(string root, string file)
    {
        try
        {
            BundleInstall.RequireOrdinaryPath(root);
            var setting = new FileInfo(file);
            return setting.Exists && (setting.Attributes & FileAttributes.ReparsePoint) == 0 && setting.Length == 0;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or InvalidDataException) { return false; }
    }

    private void ConfigureUpdates(Action<Control> add)
    {
        var tag = ReleaseNotice.Current;
        if (ReleaseNotice.Parse(tag) == null) return;
        if (TestSite != null)
        {
            _ = QuickProfile.TargetArguments("--connect", new IPEndPoint(IPAddress.Loopback, 17890), TestSite);
            var url = new UriBuilder(Uri.UriSchemeHttps, TestSite) { Path = "/hs/" }.Uri.AbsoluteUri;
            var site = new LinkLabel { AutoSize = true, Text = tag + "  ·  从测试服下载更新" };
            site.LinkClicked += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception) { note.Text = url; }
            };
            add(site);
            return;
        }
        var parent = Path.Combine(ClientSetup.AppData, "SoloStoneClients");
        var setting = Path.Combine(parent, "github-version-check.opt-in");
        var auto = new CheckBox { AutoSize = true, Text = "打开时检查 GitHub 更新", Checked = Preference(parent, setting) };
        var check = new Button { AutoSize = true, Text = "检查更新" };
        var page = new LinkLabel { AutoSize = true, Text = "查看发行版", Anchor = AnchorStyles.Left };
        page.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(ReleaseNotice.Page) { UseShellExecute = true }); }
            catch (Exception) { updateState.Text = ReleaseNotice.Page; }
        };
        async Task Query()
        {
            if (!check.Enabled || busy || IsDisposed) return;
            check.Enabled = false;
            updateState.Text = "正在查询此社区版的发行记录…";
            try
            {
                string? found = await ReleaseNotice.CheckAsync(cancel.Token);
                if (!IsDisposed) updateState.Text = found == null ? "已是当前通道的最新版本。" :
                    "发现 " + found + "。请在发行页核对版本与摘要后更新。";
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            { if (!IsDisposed) updateState.Text = "暂时无法检查版本，不影响离线启动。"; }
            finally { if (!IsDisposed) check.Enabled = true; }
        }
        auto.Click += async (_, _) =>
        {
            try
            {
                BundleInstall.RequireOrdinaryPath(parent);
                Directory.CreateDirectory(parent);
                if (File.Exists(setting) && (File.GetAttributes(setting) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();
                if (auto.Checked)
                {
                    if (!File.Exists(setting)) File.Open(setting, FileMode.CreateNew, FileAccess.Write).Dispose();
                    if (!Preference(parent, setting)) throw new InvalidDataException();
                    await Query();
                }
                else if (File.Exists(setting) && new FileInfo(setting).Length == 0) File.Delete(setting);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { auto.Checked = Preference(parent, setting); updateState.Text = "无法保存更新偏好。"; }
        };
        check.Click += async (_, _) => await Query();
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row.Controls.AddRange(new Control[] { auto, check, page });
        add(row);
        updateState.Text = tag + "  ·  仅提示版本，不会自动下载安装。";
        add(updateState);
        if (auto.Checked && Environment.GetCommandLineArgs().Length == 1) Shown += async (_, _) => await Query();
    }

    private IPEndPoint MatchAddress() => TestSite == null ? QuickProfile.Parse(address.Text) : new IPEndPoint(IPAddress.Loopback, 17890);
    private static string PlayerArgs(string mode, IPEndPoint endpoint) => QuickProfile.TargetArguments(mode, endpoint, TestSite);

    private async Task Link(IPEndPoint endpoint, IProgress<int> progress)
    {
        note.Text = "正在连接游戏内联机助手…";
        var exe = await Task.Run(() => Player(Players, progress.Report, cancel.Token));
        Process.Start(new ProcessStartInfo(exe, PlayerArgs("--linked", endpoint))
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
    }

    private async Task Launch(string mode)
    {
        if (busy) return;
        busy = true;
        actions.Enabled = address.Enabled = shortcuts.Enabled = false;
        bool close = false;
        try
        {
            IProgress<int> progress = new Progress<int>(value => { if (!IsDisposed) meter.Value = value; });
            if (mode == "--practice")
            {
                note.Text = "正在准备本机陪练…";
                string exe = await Task.Run(() => Practice(Offline, progress.Report, cancel.Token));
                if (shortcuts.Checked) ClientSetup.Shortcuts(exe, "SoloStone 离线练习", "", Offline);
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
            }
            else if (mode == "--solo" || mode == "--unlocked" || mode == "--linked")
            {
                bool full = mode != "--solo";
                var server = mode == "--linked" ? MatchAddress() : null;
                if (!ClientSetup.AlreadyPrepared)
                {
                    string? suggested = null;
                    try { suggested = QuickProfile.Nearby(Path.GetDirectoryName(Application.ExecutablePath)!); }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
                    using var setup = new InstallForm(suggested, full);
                    setup.ShowDialog(this);
                    if (setup.Launched && server != null) await Link(server, progress);
                    close = setup.Launched;
                    note.Text = ClientSetup.AlreadyPrepared ? "副本已准备。以后可直接从桌面启动单机。" : "尚未准备单机副本，仍可直接联机。";
                    return;
                }
                note.Text = "正在校验单机程序…";
                string exe = await Task.Run(() => ClientSetup.Extract(ClientSetup.Root, progress.Report, cancel.Token));
                if (ClientSetup.NeedsRefresh(exe))
                {
                    if (MessageBox.Show(this, "当前增强程序版本不同。是否保留原始游戏和存档，备份并更新自研插件和规则引擎？",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    { note.Text = "没有改动已安装的增强副本。"; return; }
                    preparing = true;
                    await Task.Run(() => ClientSetup.PrepareOffline(exe, ""));
                }
                if (shortcuts.Checked) ClientSetup.Shortcuts(exe, full);
                ClientSetup.Start(exe, full);
                if (server != null) await Link(server, progress);
            }
            else if (mode == "--companion") await Link(MatchAddress(), progress);
            else
            {
                var endpoint = MatchAddress();
                string args = PlayerArgs(mode, endpoint);
                note.Text = "正在校验并准备桌面玩家…";
                string exe = await Task.Run(() => Player(Players, progress.Report, cancel.Token));
                if (shortcuts.Checked)
                {
                    ClientSetup.Shortcuts(exe, TestSite == null ? "SoloStone 进入大厅" : "炉石测试服 进入大厅", PlayerArgs("--connect", endpoint), Players);
                    ClientSetup.Shortcuts(exe, TestSite == null ? "SoloStone 创建房间" : "炉石测试服 创建房间", PlayerArgs("--create", endpoint), Players);
                }
                Process.Start(new ProcessStartInfo(exe, args)
                { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
            }
            close = true;
        }
        catch (OperationCanceledException) { close = true; }
        catch (Exception error) { note.Text = error.Message + "  可以取消快捷方式后重试。"; }
        finally
        {
            busy = preparing = false;
            actions.Enabled = address.Enabled = shortcuts.Enabled = true;
            if (close) Close();
        }
    }
}
#endif
