using System.Net;
using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

internal sealed class EndpointForm : Form
{
    public IPEndPoint Endpoint { get; private set; } = new(IPAddress.Loopback, 17890);
    public bool Joining { get; private set; }
    public bool Pair { get; private set; }
    public EndpointForm()
    {
        Text = "SoloStone  ·  连接对战平台";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Paper;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(568, 282);
        var address = new TextBox { Text = "127.0.0.1", Width = 206, Anchor = AnchorStyles.Left };
        var port = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 17890, Width = 106, Anchor = AnchorStyles.Left };
        var create = Button("创建房间", true);
        var join = Button("浏览与加入");
        var pair = Button("同机双窗口");
        var status = Label("填写平台的对战端口。管理页面的端口仅供运营人员使用。");
        status.MaximumSize = new Size(490, 60);
        Controls.Add(Column(Label("连接对战区", true), Label("服务器地址和端口由平台提供。"),
            Row(Label("地址"), address, Label("端口"), port), Row(create, join, pair), status));
        void SelectRole(bool joining, bool two)
        {
            if (!IPAddress.TryParse(address.Text.Trim(), out var host) || !NetworkScope.IsPrivate(host))
            { status.Text = "请使用回环地址或可信局域网的具体 IP。"; return; }
            Endpoint = new IPEndPoint(host, (int)port.Value);
            Joining = joining;
            Pair = two;
            DialogResult = DialogResult.OK;
        }
        create.Click += (_, _) => SelectRole(false, false);
        join.Click += (_, _) => SelectRole(true, false);
        pair.Click += (_, _) => SelectRole(false, true);
    }
}
