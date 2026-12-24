using System;
using System.Collections.Generic;
using System.Linq;
using EngineGame = SabberStoneCore.Model.Game;
using EngineController = SabberStoneCore.Model.Entities.Controller;

namespace SoloStone.DeckProofs;

internal static class EngineDeckOrder
{
    // SabberStone removes Count-1 first. Distinguish two physical copies of the same card.
    public static DeckOrder Read(EngineGame game)
    {
        IReadOnlyList<DeckCard> ReadSide(EngineController side) =>
            Array.AsReadOnly(side.DeckZone.Reverse().Select(p => new DeckCard(p.Id, p.Card.Id)).ToArray());
        return new DeckOrder(ReadSide(game.Player1), ReadSide(game.Player2));
    }
    public static DeckOrder Start(EngineGame game)
    {
        DeckOrder shuffled = null!;
        game.BeforeOpeningDraw = match => shuffled = Read(match);
        try { game.StartGame(); }
        finally { game.BeforeOpeningDraw = null; }
        return shuffled;
    }
}
