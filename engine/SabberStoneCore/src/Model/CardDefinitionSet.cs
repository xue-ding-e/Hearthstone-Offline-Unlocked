using System.Collections.Generic;

namespace SabberStoneCore.Model
{
    /// <summary>Definition registrations follow the exact printing, including cloned Cards.</summary>
    internal sealed class CardDefinitionSet
    {
        private readonly HashSet<int> _assetIds = new HashSet<int>();

        internal bool IsEmpty => _assetIds.Count == 0;
        internal void Add(Card definition) => _assetIds.Add(definition.AssetId);
        internal bool Includes(Card definition) => definition != null && _assetIds.Contains(definition.AssetId);
    }
}
