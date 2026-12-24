using System.Net;
using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(new Font("Microsoft YaHei UI", 10f));
        try
        {
            SoloStone.Server.Rules.RulesetCatalog.UseLocalClassicCache();
            IPEndPoint endpoint;
            bool pair, joining;
            GatewayLogin? gateway = null;
            if (args is [var role, "--secure-site", var hostname])
            {
                if (role is not ("--connect" or "--create" or "--linked" or "--pair"))
                    throw new ArgumentException("联机入口无效。");
                gateway = new GatewayLogin(hostname);
                if (!gateway.Prompt()) return 0;
                args = [role];
            }
            if (args.Length == 0)
            {
                using var choose = new EndpointForm();
                if (choose.ShowDialog() != DialogResult.OK) return 0;
                endpoint = choose.Endpoint;
                pair = choose.Pair;
                joining = choose.Joining;
            }
            else
            {
                pair = args[0] == "--pair";
                joining = args[0] == "--connect";
                if (!pair && !joining && args[0] != "--create" && args[0] != "--linked" || args.Length is not (1 or 3))
                    throw new ArgumentException("请使用 --create、--connect 或 --pair，可追加平台 IP 和对战端口。");
                endpoint = args.Length == 1 ? new IPEndPoint(IPAddress.Loopback, 17890)
                    : new IPEndPoint(IPAddress.Parse(args[1]), int.Parse(args[2]));
                if (endpoint.Port == 0 || !NetworkScope.IsPrivate(endpoint.Address))
                    throw new ArgumentException("请使用本机或可信局域网对战区地址。");
            }
            using var windows = new LabWindows(endpoint, pair, joining, args.Length > 0 && args[0] == "--linked", gateway);
            Application.Run(windows);
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "SoloStone 联调启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private sealed class LabWindows : ApplicationContext
    {
        private int live;
        public LabWindows(IPEndPoint endpoint, bool pair, bool remote, bool link, GatewayLogin? gateway)
        {
            var area = Screen.PrimaryScreen!.WorkingArea;
            var a = new SeatForm(endpoint, remote, pair, gateway: gateway);
            if (link) a.LinkFromLauncher();
            var b = pair ? new SeatForm(endpoint, true, true, gateway: gateway) : null;
            if (b != null)
            {
                a.Invite += (room, mode) => { if (!b.IsDisposed) b.AcceptInvite(room, mode); };
                a.ModeSelected += mode => { if (!b.IsDisposed) b.UseMode(mode); };
            }
            void Open(SeatForm form, int offset)
            {
                live++;
                form.FormClosed += (_, _) => { if (--live == 0) ExitThread(); };
                form.StartPosition = FormStartPosition.Manual;
                int columns = pair && area.Width >= 1350 ? 2 : 1;
                int width = Math.Min(area.Width / columns, (int)(1040 * form.DeviceDpi / 96.0));
                int height = Math.Min(area.Height, (int)(980 * form.DeviceDpi / 96.0));
                int left = area.Left + (area.Width - columns * width) / 2 + offset * (columns == 2 ? width : 22);
                form.Bounds = new Rectangle(left, area.Top + (area.Height - height) / 2, width, height);
                form.Show();
            }
            if (b != null) Open(b, 1);
            Open(a, 0);
        }
    }
}
