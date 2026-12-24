using System.Collections.Generic;
using System.Linq;

#if !SOLOSTONE_RELEASE
#if ENGINE_SOURCE
// The RESET_GAME snapshot block an in-match sandbox re-stage sends (NativeMatch.SandboxStage, test-control `sandbox-stage`;
// lab builds only). Exactly the shape a rewind restore emits (RewindRules: block start, reset payload with SourceIsRewind,
// one FULL_ENTITY per entity in id order, block end), so the client transport converts it through the same
// AppendRewindReset path: the old timeline's actors are retired, every transport cache is rebuilt from the snapshot and
// reused entity ids get correcting tag changes. Pure engine types only: the client-free suites compile this file and pin
// the block's shape against a real rewind reset.
internal static class SandboxStageBlock
{
    public static List<SabberStoneCore.Kettle.IPowerHistoryEntry> Build(SabberStoneCore.Model.Game game)
    {
        var block = new List<SabberStoneCore.Kettle.IPowerHistoryEntry> {
            SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(SabberStoneCore.Enums.BlockType.GAME_RESET, game.Id, "", -1, 0),
            SabberStoneCore.Kettle.PowerHistoryBuilder.ResetGame(game) };
        foreach (var entity in game.IdEntityDic.Values.OrderBy(entity => entity.Id))
            block.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(entity, reset: true));
        block.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
        return block;
    }
}
#endif
#endif
