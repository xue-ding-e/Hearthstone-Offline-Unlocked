using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone.ClientSetup;

internal sealed class Bootstrap : Form
{
    private readonly VerifiedDownload plan;
    private readonly Label hint = new() { AutoSize = true, MaximumSize = new Size(430, 0), Text = "正在检查已有文件…" };
    private readonly ProgressBar meter = new() { Width = 422, Maximum = 1000 };
    private readonly Button retry = new() { AutoSize = true, Text = "重试", Visible = false };
    private readonly CancellationTokenSource stop = new();
    private bool running;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SoloStone.Download.txt")
                ?? throw new InvalidDataException("没有版本信息。");
            using var reader = new StreamReader(stream);
            var plan = new VerifiedDownload(reader.ReadToEnd());
            if (args.Length == 1 && args[0] == "--self-test") return 0;
            if (args.Length == 1 && args[0] == "--download-only")
            {
                using var net = VerifiedDownload.Network();
                plan.Fetch(net, Folder(), _ => { }, CancellationToken.None).GetAwaiter().GetResult();
                return 0;
            }
            if (args.Length != 0) return 64;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var form = new Bootstrap(plan);
            Application.Run(form);
            return 0;
        }
        catch (Exception error)
        {
            if (args.Length == 0) MessageBox.Show(error.Message, "SoloStone", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static string Folder() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoloStoneClients", "Downloads");

    private Bootstrap(VerifiedDownload plan)
    {
        this.plan = plan;
        Text = "SoloStone · 自动下载";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.White;
        ForeColor = Color.FromArgb(19, 53, 68);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(25) };
        panel.Controls.Add(new Label { AutoSize = true, Text = "SoloStone", Font = new Font(Font.FontFamily, 20, FontStyle.Bold) });
        panel.Controls.Add(new Label { AutoSize = true, Text = plan.Version, Padding = new Padding(0, 2, 0, 9) });
        panel.Controls.Add(meter);
        panel.Controls.Add(hint);
        panel.Controls.Add(retry);
        Controls.Add(panel);
        Shown += async (_, _) => await Run();
        retry.Click += async (_, _) => await Run();
        FormClosing += (_, e) => { if (running) { stop.Cancel(); e.Cancel = true; hint.Text = "正在保存进度…"; } };
        FormClosed += (_, _) => stop.Dispose();
    }

    private async Task Run()
    {
        if (running) return;
        running = true;
        retry.Visible = false;
        bool done = false;
        try
        {
            using var net = VerifiedDownload.Network();
            IProgress<long> progress = new Progress<long>(count =>
            {
                if (IsDisposed || !running) return;
                meter.Value = (int)(count * 1000 / plan.Length);
                hint.Text = count == plan.Length ? "正在核对文件并启动…" :
                    $"正在下载   {count / 1048576.0:0.0} / {plan.Length / 1048576.0:0.0} MiB";
            });
            hint.Text = "正在检查本地版本…";
            string path = await Task.Run(() => plan.Fetch(net, Folder(), progress.Report, stop.Token));
            using var verify = File.OpenRead(path);
            if (BundleInstall.Hash(verify) != plan.Digest) throw new InvalidDataException("启动前文件已改变。");
            if (!stop.IsCancellationRequested)
                Process.Start(new ProcessStartInfo(path, VerifiedDownload.Mode(Application.ExecutablePath))
                { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! });
            done = true;
        }
        catch (Exception e)
        {
            hint.Text = "未能启动。关闭后重新打开可以续传。" + Environment.NewLine + e.Message;
            retry.Visible = true;
        }
        finally { running = false; }
        if (done || stop.IsCancellationRequested) Close();
    }
}
