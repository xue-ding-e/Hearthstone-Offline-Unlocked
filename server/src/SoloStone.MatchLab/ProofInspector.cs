using System.Text.Json;
using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

// One independent preference file per local seat. It cannot contain a room token, a deck order or the full salt.
internal sealed record DisplaySettings(bool Visible = false, int Corner = 0, int Size = 10)
{
    internal static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStoneMatchLab");

    internal static DisplaySettings Load(string path)
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<DisplaySettings>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
}

internal sealed partial class ProofInspector : Form
{
    private readonly string path;
    private readonly ComboBox corner = Combo(106);
    private readonly NumericUpDown size = new() { Minimum = 8, Maximum = 16, Width = 63 };
    private readonly CheckBox open = new() { Text = "进局时显示", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TextBox digest = new() { ReadOnly = true, Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both,
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Ink, ForeColor = Color.White };
    private readonly Label caption = Label("等待第一份承诺", true);
    private string? lastMatch;
    private readonly List<DeckProof> seen = [];
    private readonly HashSet<long> recovered = [];
    private readonly Button previous = Button("上一份");
    private readonly Button next = Button("下一份");
    private readonly Button follow = Button("跟随最新");
    private readonly Button save = Button("导出本局");
    private int cursor;
    private bool live = true;
    internal long LastRevision => seen.Count == 0 ? -1 : seen[^1].Revision;
    private readonly string seat;
    private Font? proofFont;
    private readonly Action<string> report;

    internal ProofInspector(string seat, Action<string> report)
    {
        this.seat = seat;
        this.report = report;
        Text = "牌序校验 · " + seat;
        path = Path.Combine(DisplaySettings.Root, "layout-" + seat + ".json");
        var prefs = DisplaySettings.Load(path);
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        ShowInTaskbar = false;
        BackColor = Paper;
        MinimumSize = new Size(410, 310);
        corner.Items.AddRange(["左上", "右上", "右下", "左下"]);
        corner.SelectedIndex = Math.Clamp(prefs.Corner, 0, 3);
        size.Value = Math.Clamp(prefs.Size, 8, 16);
        open.Checked = prefs.Visible;
        var copy = Button("复制摘要");
        copy.Click += (_, _) => { try { Clipboard.SetText(digest.Text); } catch (Exception) { report("剪贴板不可用"); } };
        previous.Click += (_, _) => { live = false; cursor = Math.Max(0, cursor - 1); Render(); };
        next.Click += (_, _) => { cursor = Math.Min(seen.Count - 1, cursor + 1); live = cursor == seen.Count - 1; Render(); };
        follow.Click += (_, _) => { live = true; Render(); };
        save.Click += (_, _) => Export();
        Controls.Add(Column(caption, Row(open, corner, Label("字号"), size, copy), Row(previous, next, follow, save), digest,
            Label("A、B 为固定座位。玩家只收到每项的前一半，完整值仅平台可查。")));
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        corner.SelectedIndexChanged += (_, _) => UpdateSettings();
        size.ValueChanged += (_, _) => UpdateSettings();
        open.CheckedChanged += (_, _) => UpdateSettings();
        UpdateFont();
        ResetForLobby();
    }

    private void UpdateFont()
    {
        var old = proofFont;
        proofFont = new Font("Consolas", (float)size.Value, FontStyle.Regular);
        digest.Font = proofFont;
        old?.Dispose();
    }

    private void UpdateSettings()
    {
        UpdateFont();
        if (Owner != null) Align(Owner);
        try
        {
            Directory.CreateDirectory(DisplaySettings.Root);
            File.WriteAllText(path, JsonSerializer.Serialize(new DisplaySettings(open.Checked, corner.SelectedIndex, (int)size.Value)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { report("本次设置已生效，无法保存到本机。"); }
    }

    private void Align(Form parent)
    {
        var area = Screen.FromControl(parent).WorkingArea;
        int pos = corner.SelectedIndex;
        var measure = TextRenderer.MeasureText(new string('0', 83), proofFont);
        Width = Math.Min(area.Width, Math.Max(560, measure.Width + 70));
        Height = Math.Min(area.Height, measure.Height * 18 + 244);
        int left = pos == 0 || pos == 3 ? parent.Left + 10 : parent.Right - Width - 10;
        int top = pos < 2 ? parent.Top + 38 : parent.Bottom - Height - 12;
        Location = new Point(Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - Width)),
            Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }

    internal void Toggle(Form parent)
    {
        if (Visible) { Hide(); return; }
        Align(parent);
        Show(parent);
    }

    internal void ResetForLobby()
    {
        Hide();
        lastMatch = null;
        seen.Clear();
        recovered.Clear();
        cursor = 0;
        live = true;
        digest.Clear();
        caption.Text = "等待第一份承诺";
        previous.Enabled = next.Enabled = follow.Enabled = save.Enabled = false;
    }

    internal void Display(Form parent, StateSnapshotDto snapshot)
    {
        if (snapshot.DeckProof?.IsPlayerSafe() != true) return;
        if (lastMatch != snapshot.MatchId)
        {
            lastMatch = snapshot.MatchId;
            seen.Clear();
            recovered.Clear();
            cursor = 0;
            live = true;
            if (open.Checked && !Visible) Toggle(parent);
        }
        long before = LastRevision;
        var rows = (snapshot.RestoredProofs ?? []).Concat(snapshot.OpeningProofs ?? []).Append(snapshot.DeckProof)
            .Where(p => p.Revision > before).DistinctBy(p => p.Revision).OrderBy(p => p.Revision).ToArray();
        if (rows.Length == 0) return;
        foreach (var row in rows)
        {
            if (LastRevision + 1 != row.Revision) report("部分公开记录缺失，导出后请核对平台回放。");
            if (snapshot.RestoredProofs?.Any(p => p.Revision == row.Revision) == true) recovered.Add(row.Revision);
            seen.Add(row);
        }
        Render();
        try
        {
            string dir = Path.Combine(DisplaySettings.Root, "receipts", seat);
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, Guid.Parse(snapshot.MatchId).ToString("N") + ".jsonl");
            File.AppendAllText(file, string.Concat(rows.Select(ProtocolJson.PlayerReceiptLine)));
            if (recovered.Count > 0)
                File.WriteAllLines(Path.ChangeExtension(file, ".recovered.txt"), recovered.Select(i => i.ToString()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { report("本机未能写入公开摘要，可通过「导出本局」保存当前记录。"); }
    }

    private void Render()
    {
        if (seen.Count == 0) return;
        if (live) cursor = seen.Count - 1;
        var proof = seen[cursor];
        previous.Enabled = cursor > 0;
        next.Enabled = cursor < seen.Count - 1;
        follow.Enabled = !live;
        save.Enabled = true;
        string label = proof.Stage switch
        {
            "submitted" => "双方提交", "shuffled" => "已洗牌", "dealt" => "已发牌", "mulligan" => "已换牌", _ => "牌序变化"
        };
        caption.Text = $"牌序 #{proof.Revision}    对局版本 {proof.Version}    {label}    {cursor + 1} / {seen.Count}" +
            (recovered.Contains(proof.Revision) ? "    重连后补取" : "");
        digest.Text = string.Join(Environment.NewLine, proof.Digests.SelectMany(d => new[]
        {
            $" {d.Scope,-2}  SHA-256   {d.Sha256}", $"     MD5       {d.Md5}", $"     Salt      {d.SaltPreview}", ""
        }));
    }

    private void Export()
    {
        if (lastMatch == null) return;
        using var dialog = new SaveFileDialog { FileName = Guid.Parse(lastMatch).ToString("N") + "-" + seat + ".jsonl",
            Filter = "玩家摘要 (*.jsonl)|*.jsonl", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(dialog.FileName, string.Concat(seen.Select(ProtocolJson.PlayerReceiptLine)));
            report($"已导出 {seen.Count} 份遮掩版记录，其中 {recovered.Count} 份为重连后补取。");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { report("无法写入所选文件。"); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) proofFont?.Dispose();
        base.Dispose(disposing);
    }
}
