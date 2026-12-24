using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm
{
    private readonly Button linkBoard = Button("原生棋盘 F10");
    private bool boardRequested;
    private MatchClient? attachedPeer;

    private async Task BeginBoard()
    {
        if (client == null || session == null || boardRequested || !linkBoard.Enabled) return;
        var peer = client;
        using var prompt = new Form
        {
            Text = "实验功能 · 核对平台公钥", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(660, 260), MinimumSize = new Size(530, 260), Font = Font,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
        };
        var entry = new TextBox { Dock = DockStyle.Fill, MaxLength = 360, Multiline = true, WordWrap = true };
        var accept = Button("验证并关联", true);
        accept.DialogResult = DialogResult.OK;
        var cancel = Button("取消");
        cancel.DialogResult = DialogResult.Cancel;
        var content = Column(Label("向运营人员单独索取本次启动的棋盘公钥。请勿填写管理密钥。", true),
            Label("接入后请在增强副本主页按 F10。断线时可回到桌面窗口继续。"), entry, Row(accept, cancel));
        prompt.Controls.Add(content);
        prompt.AcceptButton = accept;
        prompt.CancelButton = cancel;
        if (prompt.ShowDialog(this) != DialogResult.OK || peer != client || session == null || !linkBoard.Enabled) return;
        try
        {
            byte[] key = Convert.FromBase64String(entry.Text.Trim());
            linkGame.Checked = true;
            if (link == null) return;
            boardRequested = true;
            RefreshButtons();
            await peer.AttachBoardAsync(key, session.Token);
            attachedPeer = peer;
        }
        catch (Exception e) when (NetworkFailure(e) || e is FormatException or InvalidOperationException)
        {
            EndBoard();
            Note("棋盘关联失败，请确认公钥和换牌阶段。可使用桌面窗口继续。");
            RefreshButtons();
        }
    }

    private void DeliverBoard(MatchClient peer, BoardFrameDto frame)
    {
        try
        {
            link!.Board.Enqueue(frame, peer.Room!.Mode);
            if (frame.Sequence == 1) Note("棋盘公钥已核对。请在增强副本主页按 F10 进入，F8 查看牌序。");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            EndBoard();
            Note("本机棋盘通道不可用。可在此窗口继续对战。");
        }
    }

    private void EndBoard()
    {
        boardRequested = false;
        linkGame.Checked = false;
    }
}
