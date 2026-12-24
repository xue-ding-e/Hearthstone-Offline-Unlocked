namespace SoloStone.Server.Protocol;

public static class ProtocolMessageTypes
{
    public const string Hello = "hello";
    public const string HelloAck = "hello_ack";
    public const string IdentityNonce = "identity_nonce";
    public const string IdentifyPlayer = "identify_player";
    public const string PlayerRoster = "player_roster";
    public const string LeaveRoster = "leave_roster";
    public const string SendChallenge = "send_challenge";
    public const string ChallengeNotice = "challenge_notice";
    public const string AnswerChallenge = "answer_challenge";
    public const string ChallengeEnded = "challenge_ended";
    public const string CreateMatch = "create_match";
    public const string JoinMatch = "join_match";
    public const string ResumeMatch = "resume_match";
    public const string GetSnapshot = "get_snapshot";
    public const string PeerStatus = "peer_status";
    public const string RoomInfo = "room_info";
    public const string LockDeck = "lock_deck";
    public const string DraftMove = "draft_move";
    public const string DraftState = "draft_state";
    public const string Lobby = "lobby";
    public const string Decks = "decks";
    public const string Action = "action";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string AttachBoard = "attach_board";
    public const string BoardInput = "board_input";
    public const string BoardFrame = "board_frame";
    public const string MatchReady = "match_ready";
    public const string StateSnapshot = "state_snapshot";
    public const string EventBatch = "event_batch";
    public const string Error = "error";
}
