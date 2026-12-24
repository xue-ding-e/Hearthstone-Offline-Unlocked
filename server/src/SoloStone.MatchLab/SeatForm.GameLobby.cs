using SoloStone.MatchLink;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm
{
    private bool lobbyBusy;
    private string linkNotice = "";

    private async Task SendLobbyView(SeatLink companion)
    {
        if (lobbyBusy) return;
        if (!HasSocial || !connected || saved != null || self == null || Mode == null)
        {
            companion.PollLobby(null, null);
            return;
        }
        var available = players.Where(p => !p.Busy)
            .OrderByDescending(p => identity.Favorites.ContainsKey(p.Id)).ThenBy(p => p.Id).ToArray();
        var labels = available.Select(p => (identity.Favorites.ContainsKey(p.Id) ? "★  " : "") +
            p.Name + "    " + p.Id).ToArray();
        var selected = (deck.SelectedItem as DeckItem)?.Deck;
        string title = Drafting ? "进房后禁选" : selected?.Name ?? "请选择套牌";
        string prompt = invitation == null ? "" : Receiving
            ? "收到  " + invitation.From.Name + "  ·  " + invitation.From.Id
            : "已邀请  " + invitation.To.Name + "  ·  " + invitation.To.Id;
        bool ready = pending == null && !composing && Mode.Id == loaded && (selected != null || Drafting || invitation != null)
            && RoomId == null && !practice.Checked;
        bool useDeck = !Drafting && (invitation == null || Receiving) && CanEdit();
        var view = new LobbyFrame(Guid.NewGuid(), self.Name + "  ·  " + self.Id, Mode.Name,
            linkNotice.Length == 0 ? title : linkNotice + "   /   " + title, labels, prompt, Receiving, ready, useDeck);
        var context = string.Join("|", self.Id, Mode.Id, invitation?.Id, selected?.Id, policy.Text);
        var cmd = companion.PollLobby(view, context);
        if (cmd == null) return;
        lobbyBusy = true;
        linkNotice = "";
        try
        {
            switch (cmd.Intent)
            {
                case LobbyIntent.Invite:
                    await InviteSelected(available[cmd.Index].Id);
                    break;
                case LobbyIntent.Refresh:
                    await RequestPeople();
                    break;
                case LobbyIntent.Accept:
                    await AnswerInvitation(true);
                    break;
                case LobbyIntent.Decline:
                    await AnswerInvitation(false);
                    break;
                case LobbyIntent.UseDeck:
                    var candidate = DeckCodes.Decode(Mode.Value, cmd.Code);
                    var participant = DeckDraftEditor.Player(candidate);
                    editorCatalog.ValidateDeck(Mode.Value, participant);
                    var rules = invitation?.Rules ?? (joining ? currentList!.PlatformRules ?? client!.Hello.PlatformRules
                        : RoomPolicy.Normalize(editor.Read(), currentList!.PlatformRules ?? client!.Hello.PlatformRules));
                    editorCatalog.CheckBans(Mode.Value, rules, participant);
                    // A transient selection is not a write to either the user's deck library or the game save.
                    var item = new DeckItem(candidate with { Id = "linked", Name = "游戏收藏 · " + LabStyle.Hero(candidate.HeroId) });
                    var previous = deck.Items.Cast<DeckItem>().FirstOrDefault(d => d.Deck.Id == "linked");
                    if (previous != null) deck.Items.Remove(previous);
                    deck.Items.Insert(0, item);
                    deck.SelectedItem = item;
                    linkNotice = "已选";
                    Note("游戏内套牌已通过当前房规检查，仅用于本次选择。");
                    break;
            }
        }
        catch (MatchException e)
        {
            linkNotice = ErrorText(e.Code);
            Note(linkNotice);
        }
        finally { lobbyBusy = false; }
    }
}
