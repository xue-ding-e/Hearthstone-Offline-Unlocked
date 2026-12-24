using System.Collections.Generic;

// What makes a match other than an ordinary ladder or casual one: a run mode's boss fight (Dungeon Run first), or a debug
// scenario's npcHero / npcDeck / missionId. Every field left at its default keeps the ordinary match. NativeMatch builds the
// game from it; the setup fields (Health, mana, Coin, loadout) reach the engine in ENGINE_SOURCE builds only.
public sealed class EncounterSpec
{
    // The player's side. Null hero or deck keeps the player's own deck; a run passes its run deck (any size, no deck rules).
    public string PlayerHero;
    // A hero skin the client shows for the encounter's hero (presentation only; the engine plays PlayerHero / NpcHero).
    public string PlayerHeroSkin, NpcHeroSkin;
    public IReadOnlyList<string> PlayerDeck;
    public bool PlayerHasNoDeck;
    public string PlayerHeroPower, NpcHeroPower;
    public int PlayerRunLastSlot;
    public IReadOnlyList<int> PlayerDeckSlotIds, PlayerPassiveSlotIds;
    public IReadOnlyList<IReadOnlyList<string>> PlayerDeckEnchantments;
    public int PlayerStartingMana, PlayerExtraDraws;
    public bool? PlayerTimer;
    public bool SkipMulligan, PreserveBossVoice, ForceFirstPlayer;
    public int BossPhase;
    public IReadOnlyList<int> BossPhaseThresholds;
#if ENGINE_SOURCE
    public System.Action<SabberStoneCore.Model.Game> PreOpeningSetup, OpeningChoice;
#endif
    public int PlayerStartingHealth;
    public IReadOnlyList<string> PlayerLoadout;
    // Cards the player gets in hand after the mulligans (a run boss's rule).
    public IReadOnlyList<string> PlayerHand;
    // Minions the player has in play from the start (e.g. Darius Crowley's Cannon).
    public IReadOnlyList<string> PlayerBoard;
    // Bosses the player's run has defeated before this fight (its run-scaled treasures).
    public int PlayerBossesDefeated;

    // The NPC's side: a boss hero (its own Hero Power comes with it) and deck replace the ladder opponent's.
    public string NpcHero;
    public IReadOnlyList<string> NpcDeck;
    // The boss has no deck at all (Dungeon Run's Treasure Vault): an empty NpcDeck then replaces the opponent's deck.
    public bool NpcHasNoDeck;
    public string NpcName;
    // Minions the NPC has in play from the start (a run boss's starting board).
    public IReadOnlyList<string> NpcBoard;
    // Weapon equipped on the NPC hero at start of game (e.g. Captain Shivers' Kingsbane).
    public string NpcStartingWeapon;
    public int NpcStartingHealth, NpcStartingMana;
    public bool NpcCoin = true;

    // 1: the player goes first, 2: the NPC; null keeps the match's own seat rule.
    public int? FirstPlayer;

    // The client's mission (scenario) id: the client then runs that mission's own game entity (Dungeon Run: 2663, the boss's
    // portrait, voice lines and music). Board: the board the mission is played on; 0 keeps the player's cosmetic.
    // NpcCardBack: the boss's card back id (Dungeon Run: 119 Candle King); 0 keeps the default.
    public int MissionId, BoardId, NpcCardBack;

    // A co-op boss game (Nefarian Rises!): both players are one team against a boss minion and share one result (engine
    // GameConfig.Coop). HotSeat: Player 2 is a second person at this client, not the NPC (NativeMatch hands the client the seat
    // whose turn it is).
    public bool Coop, HotSeat;

    public bool ReplacesPlayerDeck => PlayerDeck != null && (PlayerDeck.Count > 0 || PlayerHasNoDeck);
    public bool ReplacesNpcDeck => NpcDeck != null && (NpcDeck.Count > 0 || NpcHasNoDeck);
    public bool IsMission => MissionId != 0;
}
