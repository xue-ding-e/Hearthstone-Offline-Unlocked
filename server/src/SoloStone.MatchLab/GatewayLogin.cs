using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

// The test credential lives only in the player process. No command-line code, local profile or game hook.
internal sealed class GatewayLogin
{
    private readonly string host;
    private string ticket = "";
    internal string Host => host;
    internal bool Rejected { get; private set; }

    public GatewayLogin(string host) => this.host = WebSocketMatchTransport.Site(host).Host;

    public bool Prompt(IWin32Window? owner = null)
    {
        using var window = new Form
        {
            Text = "加入联机测试", BackColor = Paper, Font = new Font("Microsoft YaHei UI", 10),
            StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(440, 245)
        };
        var input = new TextBox { Width = 395, UseSystemPasswordChar = true, MaxLength = 64 };
        var help = Label(Rejected ? "测试码未通过，请重新粘贴。" : "粘贴测试码，无需输入战网账号或密码。");
        var join = Button("连接测试服", true);
        var cancel = Button("取消");
        cancel.DialogResult = DialogResult.Cancel;
        join.Click += (_, _) =>
        {
            string code = input.Text.Trim();
            if (!WebSocketMatchTransport.ValidTicket(code))
            {
                help.Text = "请输入完整的 24 位测试码。";
                input.SelectAll();
                input.Focus();
                return;
            }
            ticket = code;
            Rejected = false;
            window.DialogResult = DialogResult.OK;
        };
        window.Controls.Add(Column(Label("测试服   " + host, true), help, Row(input), Row(join, cancel)));
        window.AcceptButton = join;
        window.CancelButton = cancel;
        window.Shown += (_, _) => input.Focus();
        return window.ShowDialog(owner) == DialogResult.OK;
    }

    internal async Task<MatchClient> ConnectAsync(IReadOnlyList<string> rulesets, CancellationToken token)
    {
        try { return await WebSocketMatchTransport.ConnectAsync(host, ticket, rulesets, token, PlayerIdentity.AssignmentClient); }
        catch (InvalidDataException)
        {
            Rejected = true;
            ticket = "";
            throw;
        }
    }
}
