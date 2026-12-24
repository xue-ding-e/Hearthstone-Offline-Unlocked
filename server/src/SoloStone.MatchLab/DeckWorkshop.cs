using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

internal sealed partial class DeckWorkshop : Form
{
    private readonly RulesetCatalog catalog;
    private readonly RoomRulesDto policy;
    private readonly MatchMode mode;
    private readonly string ruleset;
    private readonly LocalDeckLibrary storage;
    private readonly string? lockedHero;
    private readonly ComboBox saved = Combo(250);
    private readonly ComboBox hero = Combo(130);
    private readonly ComboBox mana = Combo(92);
    private readonly ComboBox target = Combo(234);
    private readonly TextBox name = new() { Width = 204, MaxLength = 48, Anchor = AnchorStyles.Left };
    private readonly TextBox search = new() { Width = 253, PlaceholderText = "搜索名称、卡牌 ID、效果、类型或系列", Anchor = AnchorStyles.Left };
    private readonly ListBox cards = List();
    private readonly ListBox selected = List();
    private readonly Label total = Label("", true);
    private readonly Label message = Label("");
    private readonly Label found = Label("");
    private readonly Label info = Label("");
    private readonly Button save = Button("保存并使用", true);
    private readonly Button add = Button("+ 加入", true);
    private readonly Button remove = Button("移除");
    private readonly Button up = Button("上移");
    private readonly Button down = Button("下移");
    private readonly Button export = Button("复制完整套牌");
    private readonly Button exportRaw = Button("仅复制代码");
    private readonly TextBox preview = new() { ReadOnly = true, Dock = DockStyle.Top, Multiline = true,
        Font = new Font("Consolas", 9), BackColor = Ink, ForeColor = Color.White, Height = 68, BorderStyle = BorderStyle.None };
    private readonly ToolTip hint = new();
    private CardRow[] available = [];
    private DeckDraftEditor editor = null!;
    private bool refreshing;
    private bool dirty;
    private string? OwnerId => (target.SelectedItem as Destination)?.Id;
    private sealed record Destination(string? Id)
    {
        public override string ToString() => Id == null ? "主牌库" : "备选 · " + CardName(Id) + $" ({DeckbuildingRules.SlotCount(Id)})";
    }
    private sealed record HeroRow(string Id) { public override string ToString() => Hero(Id); }
    private sealed record CardRow(Card Card)
    {
        public override string ToString() => $"{Card.Cost,2}  {Card.Name ?? Card.Id}   ·   {Card.Id}";
        public string Description => $"{Card.Name}    {Card.Cost} 费    {Card.Type}    {Card.Rarity}    {Card.Set}    {Card.Id}    " +
            System.Text.RegularExpressions.Regex.Replace(Card.Text ?? "", "<[^>]*>", "").Replace("[x]", "").Replace("\n", " ");
        public bool Matches(string query) => query.Length == 0 ||
            Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            Card.AssetId.ToString() == query;
    }

    internal PresetDto? Result { get; private set; }
    private static string CardName(string id) => Cards.TryFromId(id, out var card) ? card.Name ?? id : id;
    private static ListBox List() => new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };

    internal DeckWorkshop(RulesetCatalog catalog, MatchMode mode, RoomRulesDto policy, LocalDeckLibrary storage,
        PresetDto? basis = null, string? lockedHero = null)
    {
        this.catalog = catalog;
        this.mode = mode;
        ruleset = RulesetIdentity.IdFor(mode);
        this.policy = RoomPolicy.Normalize(policy);
        this.storage = storage;
        this.lockedHero = lockedHero;
        Text = "自由组牌   /   " + ruleset;
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Paper;
        ForeColor = Ink;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1060, 880);
        MinimumSize = new Size(740, 580);
        message.ForeColor = Color.FromArgb(139, 65, 27);
        message.MaximumSize = new Size(915, 54);
        info.MaximumSize = new Size(930, 60);
        info.AutoEllipsis = true;
        total.ForeColor = A;
        hero.Enabled = lockedHero == null;
        hero.Items.AddRange(RulesetCatalog.Heroes(mode).Where(id => !this.policy.BannedHeroes!.Contains(id)
            && (lockedHero == null || lockedHero == id))
            .Select(id => new HeroRow(id)).ToArray());
        if (hero.Items.Count == 0) throw new MatchException("no_available_heroes");
        mana.Items.AddRange(["全部费用", "0 费", "1 费", "2 费", "3 费", "4 费", "5 费", "6 费", "7+ 费"]);
        mana.SelectedIndex = 0;
        var start = Button("新建");
        var load = Button("打开");
        var archive = Button("归档");
        var import = Button("粘贴代码");
        var draft = Button("存为草稿");
        var duplicate = Button("另存为");
        var picker = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, MinimumSize = new(510, 210) };
        picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        picker.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        picker.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        picker.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        picker.Controls.Add(Row(search, mana), 0, 0);
        picker.Controls.Add(Row(target, total), 1, 0);
        picker.Controls.Add(cards, 0, 1);
        picker.Controls.Add(selected, 1, 1);
        picker.Controls.Add(Row(add, found), 0, 2);
        picker.Controls.Add(Row(remove, up, down), 1, 2);
        Controls.Add(Column(Row(Label("我的套牌", true), saved, load, archive, start, import),
            Row(Label("职业"), hero, Label("名称"), name, Label("双击左侧加入，双击右侧移除")), picker, info,
            Row(Label("编辑预览", true), Label("仅本机可见。进房发牌后，双方按实际座位重新计算。")),
            preview, message, Row(save, draft, duplicate, export, exportRaw)));
        cards.SelectedIndexChanged += (_, _) => Describe(cards);
        selected.SelectedIndexChanged += (_, _) => { Describe(selected); Buttons(); };
        mana.SelectedIndexChanged += (_, _) => Filter();
        search.TextChanged += (_, _) => Filter();
        target.SelectedIndexChanged += (_, _) => { if (!refreshing) RefreshDeck(true); };
        name.TextChanged += (_, _) => { if (!refreshing) dirty = true; };
        hero.SelectedIndexChanged += (_, _) =>
        {
            if (refreshing || hero.SelectedItem is not HeroRow changed) return;
            if (editor.Deck.Cards.Count == 0 || Confirm("切换职业将新建一套空白套牌。继续吗？")) New(changed.Id);
            else PickHero(editor.Deck.HeroId);
        };
        start.Click += (_, _) => { if (CanDiscard()) New(((HeroRow)hero.SelectedItem!).Id); };
        load.Click += (_, _) => { if (saved.SelectedItem is LocalDeckLibrary.Saved item && CanDiscard()) Try(() => LoadDeck(item.Deck)); };
        archive.Click += (_, _) => { if (saved.SelectedItem is LocalDeckLibrary.Saved item &&
            Confirm("将「" + item.Deck.Name + "」移入本机归档？")) Try(() =>
            {
                storage.Archive(item);
                if (editor.Deck.Id == item.Deck.Id) LoadDeck(editor.Deck with { Id = "" });
                LoadSaved();
                message.Text = "已归档，文件保留在本机。";
            }); };
        add.Click += (_, _) => AddCard();
        cards.DoubleClick += (_, _) => AddCard();
        remove.Click += (_, _) => RemoveCard();
        selected.DoubleClick += (_, _) => RemoveCard();
        up.Click += (_, _) => MoveCard(-1);
        down.Click += (_, _) => MoveCard(1);
        import.Click += (_, _) => PasteCode();
        export.Click += (_, _) => CopyCode(true);
        exportRaw.Click += (_, _) => CopyCode(false);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (name.Focused || search.Focused || preview.Focused && preview.SelectionLength != 0) return;
            if (e.KeyData == (Keys.Control | Keys.V)) PasteCode();
            else if (e.KeyData == (Keys.Control | Keys.C) && export.Enabled) CopyCode(true);
            else return;
            e.SuppressKeyPress = true;
        };
        draft.Click += (_, _) => Try(() => SaveDeck(false, false));
        duplicate.Click += (_, _) => Try(() => SaveDeck(false, true));
        save.Click += (_, _) => Try(() => SaveDeck(true, false));
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing && !CanDiscard()) e.Cancel = true; };
        LoadSaved();
        New(((HeroRow)hero.Items[0]!).Id);
        if (basis != null) Try(() => LoadDeck(basis with { Id = Guid.TryParseExact(basis.Id, "N", out _) ? basis.Id : "" }));
    }

    private void PasteCode() => Try(() =>
    {
        // Decode and validate before replacing the in-memory draft. A paste always gets a fresh identity.
        var candidate = DeckCodes.Decode(mode, Clipboard.GetText());
        if (!CanDiscard()) return;
        LoadDeck(candidate);
        dirty = true;
        if (save.Enabled) message.Text = "已导入「" + name.Text + "」，可以编辑或保存并使用。";
    });

    private void CopyCode(bool annotated) => Try(() =>
    {
        var current = editor.Deck with { Name = name.Text.Trim() };
        Clipboard.SetText(annotated ? DeckCodes.Share(mode, current) : DeckCodes.Encode(mode, current));
        message.Text = annotated ? "已复制套牌、职业、模式、卡牌列表与代码。" : "已复制套牌代码，可直接粘贴到收藏或组牌界面。";
    });

    private bool Confirm(string text) => MessageBox.Show(this, text, "自由组牌", MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    private bool CanDiscard() => !dirty || Confirm("还有未保存的修改，确定放弃这些修改吗？");
    private void LoadSaved(string? id = null)
    {
        saved.Items.Clear();
        saved.Items.AddRange(storage.Read(ruleset, s => message.Text = s)
            .Where(item => lockedHero == null || item.Deck.HeroId == lockedHero).ToArray());
        if (saved.Items.Count > 0)
            saved.SelectedItem = saved.Items.Cast<LocalDeckLibrary.Saved>().FirstOrDefault(x => x.Deck.Id == id) ?? saved.Items[0];
    }

    private void New(string heroId) => LoadDeck(new("", "我的" + Hero(heroId) + "套牌", heroId, []));
    private void PickHero(string id)
    {
        refreshing = true;
        hero.SelectedItem = hero.Items.Cast<HeroRow>().First(h => h.Id == id);
        refreshing = false;
    }

    private void LoadDeck(PresetDto deck)
    {
        if (lockedHero != null && deck.HeroId != lockedHero) throw new MatchException("unpicked_hero");
        if (!hero.Items.Cast<HeroRow>().Any(row => row.Id == deck.HeroId)) throw new MatchException("banned_hero");
        var next = new DeckDraftEditor(catalog, mode, policy, deck);
        editor?.Dispose();
        editor = next;
        PickHero(deck.HeroId);
        name.Text = deck.Name;
        search.Clear();
        mana.SelectedIndex = 0;
        dirty = false;
        RefreshDeck(true, true);
    }

    private void Describe(ListBox box)
    {
        if (box.SelectedItem is not CardRow row) return;
        info.Text = row.Description;
        hint.SetToolTip(box, row.Description);
        hint.SetToolTip(info, row.Description);
    }

    private void Filter()
    {
        int cost = mana.SelectedIndex - 1;
        string query = search.Text.Trim();
        var rows = available.Where(r => (cost < 0 || Math.Min(7, r.Card.Cost) == cost) && r.Matches(query)).ToArray();
        cards.BeginUpdate();
        cards.Items.Clear();
        cards.Items.AddRange(rows);
        if (rows.Length != 0) cards.SelectedIndex = 0;
        cards.EndUpdate();
        add.Enabled = rows.Length > 0;
        found.Text = $"共 {rows.Length} 种";
    }

    private void Buttons()
    {
        remove.Enabled = selected.SelectedIndex >= 0;
        up.Enabled = OwnerId == null && selected.SelectedIndex > 0;
        down.Enabled = OwnerId == null && selected.SelectedIndex >= 0 && selected.SelectedIndex + 1 < selected.Items.Count;
    }

    private void RefreshDeck(bool updatePool = false, bool resetOwner = false)
    {
        string? original = OwnerId;
        int before = selected.SelectedIndex;
        refreshing = true;
        target.Items.Clear();
        target.Items.Add(new Destination(null));
        foreach (var id in editor.Deck.Cards.Where(DeckbuildingRules.HasSideboard).Distinct())
            target.Items.Add(new Destination(id));
        target.SelectedItem = target.Items.Cast<Destination>().FirstOrDefault(t => !resetOwner && t.Id == original) ?? target.Items[0];
        refreshing = false;
        if (updatePool || original != OwnerId)
        {
            available = editor.Pool(OwnerId).OrderBy(c => c.Cost).ThenBy(c => c.Name).Select(c => new CardRow(c)).ToArray();
            Filter();
        }
        var ids = OwnerId == null ? editor.Deck.Cards : editor.Deck.Sideboards?.GetValueOrDefault(OwnerId) ?? [];
        int limit = OwnerId == null ? editor.Size : DeckbuildingRules.SlotCount(OwnerId);
        total.Text = $"{ids.Count} / {limit}";
        total.ForeColor = ids.Count == limit ? A : B;
        selected.BeginUpdate();
        selected.Items.Clear();
        foreach (string id in ids) selected.Items.Add(new CardRow(Cards.FromId(id)));
        if (selected.Items.Count > 0) selected.SelectedIndex = Math.Clamp(before, 0, selected.Items.Count - 1);
        selected.EndUpdate();
        Buttons();
        var p = editor.Preview;
        preview.Text = $" SHA-256  {p.Sha256}\r\n MD5      {p.Md5}\r\n Salt     {p.SaltPreview}";
        try
        {
            editor.ValidateForPlay();
            save.Enabled = exportRaw.Enabled = export.Enabled = true;
            message.Text = "可用于当前模式。保存并使用后，回到房间确认开局。";
        }
        catch (MatchException error)
        {
            save.Enabled = exportRaw.Enabled = export.Enabled = false;
            message.Text = Explain(error.Code);
        }
    }

    private void AddCard()
    {
        if (cards.SelectedItem is not CardRow entry) return;
        Try(() =>
        {
            editor.Add(entry.Card.Id, OwnerId);
            dirty = true;
            RefreshDeck();
            selected.SelectedIndex = selected.Items.Count - 1;
        });
    }

    private void RemoveCard()
    {
        if (selected.SelectedIndex < 0) return;
        Try(() => { editor.Remove(selected.SelectedIndex, OwnerId); dirty = true; RefreshDeck(); });
    }

    private void MoveCard(int delta)
    {
        int old = selected.SelectedIndex;
        int at = old + delta;
        if (OwnerId != null || old < 0 || at < 0 || at >= selected.Items.Count) return;
        Try(() => { editor.Move(old, at); dirty = true; RefreshDeck(); selected.SelectedIndex = at; });
    }

    private void Try(Action operation)
    {
        try { operation(); }
        catch (MatchException e) { message.Text = Explain(e.Code); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        { message.Text = "无法访问本机文件或剪贴板，当前编辑内容已保留。"; }
    }

    private void SaveDeck(bool play, bool copy)
    {
        bool complete = save.Enabled;
        if (play) editor.ValidateForPlay();
        var item = storage.Save(ruleset, editor.Deck with { Id = copy ? "" : editor.Deck.Id, Name = name.Text }, complete);
        dirty = false;
        if (play)
        {
            Result = item.Deck;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }
        LoadSaved(item.Deck.Id);
        LoadDeck(item.Deck);
        message.Text = complete ? "套牌已保存到本机。" : "草稿已保存到本机，可以下次继续组牌。";
    }

    private string Explain(string code) => code switch
    {
        "invalid_deck_name" => "请填写 1 到 48 个字符的套牌名称。",
        "banned_hero" => "当前房规禁用了这个职业。",
        "banned_card" => "当前房规禁用了套牌中的卡牌。",
        "banned_deck" => "当前房规禁用了这套牌，请调整卡牌构成。",
        "invalid_bundle" => "套牌中的配套牌不完整或套牌张数规则冲突。",
        "deck_full" => "套牌已满，请先移除卡牌。",
        "invalid_sideboard" => "请在右侧下拉框选择对应的备选牌栏，并按要求填满。",
        "copy_limit" => "已达到同名卡的携带上限，重印版也计入数量。",
        "rune_limit" => "符文需求超出上限。",
        "invalid_deck_code" => "剪贴板里没有可识别的套牌代码。",
        "deck_code_format" => "套牌代码与当前模式不符，请先切换模式。",
        "invalid_hero" => "无法识别套牌代码中的英雄。",
        "unpicked_hero" => "这套牌不属于你选定的职业。",
        "wrong_class" => "套牌中包含其他职业的卡。",
        "unknown_deck_code_card" or "unsupported_card" or "card_not_in_format" => "套牌中有卡不在当前可用卡池内，原套牌已保留。",
        _ when code.StartsWith("deck_must_have_") => $"主牌库需要 {editor.Size} 张，当前 {editor.Deck.Cards.Count} 张。",
        _ => "未能应用修改   " + code
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing) { editor?.Dispose(); hint.Dispose(); }
        base.Dispose(disposing);
    }
}
