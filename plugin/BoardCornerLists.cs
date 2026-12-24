using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal static class BoardCornerLists
{
    internal enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
    internal static readonly Corner[] Corners = (Corner[])Enum.GetValues(typeof(Corner));

    internal sealed class Node
    {
        internal readonly int Id;
        internal readonly string Name;
        internal readonly Corner? AncestorCorner, SpatialCorner, FallbackCorner;
        internal readonly Corner? ExplicitCorner, DirectCorner;
        internal readonly bool OwnInteractive, Interactive, OwnGeometry;
        internal readonly IReadOnlyList<Node> Children;
        internal bool IsUnscopedWrapper => !ExplicitCorner.HasValue && !OwnInteractive && !OwnGeometry && Children.Count != 0;

        internal Node(int id, string name, Corner? ancestorCorner = null, Corner? spatialCorner = null,
            bool interactive = false, bool ownGeometry = false, params Node[] children)
            : this(id, name, ancestorCorner, spatialCorner, spatialCorner, interactive, interactive, ownGeometry, children) { }

        internal Node(int id, string name, Corner? ancestorCorner, Corner? spatialCorner, Corner? fallbackCorner,
            bool ownInteractive, bool interactive, bool ownGeometry, params Node[] children)
        {
            Id = id;
            Name = name;
            AncestorCorner = ancestorCorner;
            SpatialCorner = spatialCorner;
            FallbackCorner = fallbackCorner ?? spatialCorner;
            OwnInteractive = ownInteractive;
            Interactive = ownInteractive || interactive || children.Any(child => child.Interactive);
            OwnGeometry = ownGeometry;
            Children = children;
            // An enclosing named corner group (e.g. Board_CATA/TR/BaseClickables_TR) overrides a copy-pasted child prefix (BL_Barrel).
            ExplicitCorner = ancestorCorner ?? Token(name);
            DirectCorner = ExplicitCorner ?? (Interactive ? spatialCorner : null);
        }
    }

    internal sealed class Result
    {
        internal readonly IReadOnlyList<Node>[] Lists;
        internal readonly bool Changed;
        internal readonly int Expanded, Moved;

        internal Result(IReadOnlyList<Node>[] lists, bool changed, int expanded, int moved)
        { Lists = lists; Changed = changed; Expanded = expanded; Moved = moved; }
    }

    private static readonly Regex CornerTokens = new Regex(
        @"(?:^|(?<=[_ -]))(TL|TR|BL|BR|Top[_ -]?Left|Top[_ -]?Right|Bottom[_ -]?Left|Bottom[_ -]?Right)(?=$|[_ -])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CloneSuffix = new Regex(@"(?:\s*\(Clone\))+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Corner? Token(string name)
    {
        string cleaned = CloneSuffix.Replace(name ?? "", "");
        Corner? corner = null;
        foreach (Match match in CornerTokens.Matches(cleaned))
        {
            Corner found;
            switch (match.Value.Replace("_", "").Replace("-", "").Replace(" ", "").ToUpperInvariant())
            {
                case "TL": case "TOPLEFT": found = Corner.TopLeft; break;
                case "TR": case "TOPRIGHT": found = Corner.TopRight; break;
                case "BL": case "BOTTOMLEFT": found = Corner.BottomLeft; break;
                default: found = Corner.BottomRight; break;
            }
            if (corner.HasValue && corner.Value != found) return null;
            corner = found;
        }
        return corner;
    }

    private static int Bit(Corner corner) => 1 << (int)corner;
    private static int Mask(Corner? corner) => corner.HasValue ? Bit(corner.Value) : 0;
    private static bool Multiple(int mask) => (mask & (mask - 1)) != 0;

    internal static Result Normalize(IReadOnlyList<Node>[] lists)
    {
        var expanded = new HashSet<int>();
        var current = lists;
        int moved = 0;
        // A transfer can expose a newly cross-corner ancestor. Each expansion replaces a node with descendants.
        while (true)
        {
            var next = NormalizePass(current, expanded, ref moved);
            if (ReferenceEquals(next, current))
            {
                // The client uses nonempty corner lists to decide whether the board supports corner replacements.
                if (current.All(list => list.Count == 0) && lists.Any(list => list.Count != 0))
                    return new Result(lists, false, 0, 0);
                return new Result(current, !ReferenceEquals(current, lists), expanded.Count, moved);
            }
            current = next;
        }
    }

    private static IReadOnlyList<Node>[] NormalizePass(IReadOnlyList<Node>[] lists, HashSet<int> expanded, ref int moved)
    {
        var claims = new Dictionary<int, int>();
        foreach (var corner in Corners)
            foreach (var node in lists[(int)corner])
                if (node != null) claims[node.Id] = Claims(node) | Bit(corner);

        var parents = new Dictionary<int, Node>();
        var branches = new Dictionary<int, (int Claims, int Classified)>();
        foreach (var corner in Corners)
            foreach (var node in lists[(int)corner])
                if (node != null) Inspect(node);

        // Step 1: Relocate direct cross-corner entries (including duplicate-claimed single-corner parents) before expanding
        // ancestors, so a misassigned entry never forces its true corner mesh/container to split.
        var relocated = Corners.Select(_ => new List<Node>()).ToArray();
        var relocatedRetained = Corners.Select(_ => new HashSet<int>()).ToArray();
        var relocatedTransfers = Corners.Select(_ => new List<Node>()).ToArray();
        bool anyMoved = false;

        foreach (var corner in Corners)
        {
            var seen = new HashSet<int>();
            foreach (var node in lists[(int)corner])
            {
                if (node == null || !seen.Add(node.Id)) continue;
                var branch = branches[node.Id];
                bool relocateDirect = !node.IsUnscopedWrapper && node.DirectCorner is Corner target && target != corner
                    && (node.OwnInteractive || ((branch.Claims & ~Bit(target)) == 0
                        && (node.ExplicitCorner.HasValue || (branch.Classified & ~Bit(target)) == 0)));
                if (relocateDirect)
                {
                    Corner destination = node.DirectCorner.Value;
                    moved++;
                    anyMoved = true;
                    relocatedTransfers[(int)destination].Add(node);
                }
                else
                {
                    relocatedRetained[(int)corner].Add(node.Id);
                    relocated[(int)corner].Add(node);
                }
            }
        }

        if (anyMoved)
            return FinalizePass(lists, relocated, relocatedRetained, relocatedTransfers, parents);

        // Step 2: Expand shared/multi-corner containers once direct misassignments have settled.
        var output = Corners.Select(_ => new List<Node>()).ToArray();
        var retained = Corners.Select(_ => new HashSet<int>()).ToArray();
        var transfers = Corners.Select(_ => new List<Node>()).ToArray();

        foreach (var corner in Corners)
        {
            var seen = new HashSet<int>();
            foreach (var node in lists[(int)corner])
            {
                if (node == null || !seen.Add(node.Id)) continue;
                if (MustExpand(node, corner)) Expand(node, corner);
                else
                {
                    retained[(int)corner].Add(node.Id);
                    output[(int)corner].Add(node);
                }
            }
        }

        return FinalizePass(lists, output, retained, transfers, parents);

        int Claims(Node node) => claims.TryGetValue(node.Id, out int mask) ? mask : 0;

        Corner? Resolve(Node node, bool allowFallback)
        {
            if (node.DirectCorner is Corner direct) return direct;
            int mask = Claims(node);
            foreach (var corner in Corners)
                if (mask == Bit(corner)) return corner;
            return allowFallback && node.Interactive ? node.FallbackCorner : null;
        }

        (int Claims, int Classified) Inspect(Node node)
        {
            if (branches.TryGetValue(node.Id, out var branch)) return branch;
            foreach (var child in node.Children)
            {
                parents[child.Id] = node;
                var below = Inspect(child);
                branch.Claims |= below.Claims | Claims(child);
                // Only explicit corner hints, exclusive claims, and interactive spatial props classify a container;
                // unlabeled non-interactive ambient FX never splits an otherwise intact corner. Pure unscoped wrappers
                // propagate descendant classifications so ambient geometry cannot mask a foreign interactive child.
                int classified = child.IsUnscopedWrapper && below.Classified != 0
                    ? below.Classified : Mask(Resolve(child, allowFallback: false));
                if (classified == 0 || !child.OwnGeometry && !child.ExplicitCorner.HasValue && Multiple(below.Classified))
                    classified |= below.Classified;
                branch.Classified |= classified;
            }
            branches.Add(node.Id, branch);
            return branch;
        }

        bool MustExpand(Node node, Corner corner)
        {
            var branch = branches[node.Id];
            // Replacing an interactive owner with only its children would lose the owner's collider or FSM.
            if (node.Children.Count == 0 || node.OwnInteractive) return false;
            if (Multiple(Claims(node)) || (branch.Claims & ~Bit(corner)) != 0) return true;
            if (node.DirectCorner is Corner target && target != corner) return true;
            // Already corner-scoped subtrees (e.g. Board_CATA/TR) are not split by child bounds or copy-pasted leaf names.
            return node.IsUnscopedWrapper && (branch.Classified & ~Bit(corner)) != 0;
        }

        void Expand(Node node, Corner source)
        {
            expanded.Add(node.Id);
            foreach (var child in node.Children)
            {
                Corner? owner = Resolve(child, allowFallback: true);
                bool nestedForeignWrapper = child.IsUnscopedWrapper && ((branches[child.Id].Classified & ~Bit(source)) != 0
                    || owner.HasValue && owner.Value != source && (Claims(child) & Bit(owner.Value)) == 0);
                if (MustExpand(child, owner ?? source) || nestedForeignWrapper || !owner.HasValue && !child.OwnInteractive && branches[child.Id].Classified != 0)
                    Expand(child, source);
                else if (owner.HasValue)
                {
                    Corner target = owner.Value;
                    if ((Claims(child) & Bit(target)) != 0) continue;
                    // A shared container can own props for a corner that never listed it.
                    if (target == source) output[(int)target].Add(child);
                    else transfers[(int)target].Add(child);
                }
                else if (child.Interactive)
                {
                    // Preserve toggle coverage for an unresolved interactive node (e.g. exact dead-center collider),
                    // keeping any parent that owns its own Collider/PlayMakerFSM instead of descending past it.
                    if (!child.OwnInteractive && child.Children.Any(grandchild => grandchild.Interactive)) Expand(child, source);
                    else if ((Claims(child) & Bit(source)) == 0) output[(int)source].Add(child);
                }
                else if (child.SpatialCorner == source && (Claims(child) & Bit(source)) == 0)
                {
                    // Keep unlabeled decorative FX that belongs to the source corner when an unscoped wrapper expands.
                    output[(int)source].Add(child);
                }
            }
        }
    }

    private static IReadOnlyList<Node>[] FinalizePass(IReadOnlyList<Node>[] lists, List<Node>[] output,
        HashSet<int>[] retained, List<Node>[] transfers, Dictionary<int, Node> parents)
    {
        bool Covered(Node node, HashSet<int> present)
        {
            while (parents.TryGetValue(node.Id, out node))
                if (present.Contains(node.Id)) return true;
            return false;
        }

        foreach (var corner in Corners)
        {
            var entries = output[(int)corner];
            var present = new HashSet<int>(entries.Select(node => node.Id));
            var arriving = transfers[(int)corner];
            present.UnionWith(arriving.Select(node => node.Id));
            entries.AddRange(arriving);
            var seen = new HashSet<int>();
            entries.RemoveAll(node => (!retained[(int)corner].Contains(node.Id) && Covered(node, present)) || !seen.Add(node.Id));
        }

        var result = new IReadOnlyList<Node>[Corners.Length];
        bool changed = false;
        foreach (var corner in Corners)
        {
            int i = (int)corner;
            bool same = lists[i].Select(node => (int?)node?.Id).SequenceEqual(output[i].Select(node => (int?)node.Id));
            result[i] = same ? lists[i] : output[i];
            changed |= !same;
        }
        return changed ? result : lists;
    }

    internal sealed class ToggleTracker<T> where T : class
    {
        private readonly bool[] disabled = new bool[Corners.Length];
        private readonly HashSet<T> managed = new HashSet<T>();
        private readonly Dictionary<T, bool> wasActive = new Dictionary<T, bool>();
        private readonly Dictionary<T, int> suppressedBy = new Dictionary<T, int>();

        internal bool HasManaged => managed.Count != 0;
        internal void Track(T item) { if (item != null) managed.Add(item); }

        internal void OnDisable(Corner corner, IReadOnlyList<T> list, Func<T, bool?> activeState)
        {
            int i = (int)corner;
            if (disabled[i]) return;
            disabled[i] = true;
            if (list == null || managed.Count == 0) return;
            int bit = Bit(corner);
            for (int j = 0; j < list.Count; j++)
            {
                var item = list[j];
                if (item == null || !managed.Contains(item)) continue;
                bool? active = activeState(item);
                if (!active.HasValue) continue;
                int held = suppressedBy.TryGetValue(item, out int mask) ? mask : 0;
                if (held == 0) wasActive[item] = active.Value;
                suppressedBy[item] = held | bit;
            }
        }

        // Returns null when every entry in list may run native SetActive(true), or a filtered list omitting
        // managed entries that are still suppressed by another disabled corner or were inactive before disable.
        internal List<T> FilterEnable(Corner corner, IReadOnlyList<T> list, Func<T, bool?> activeState)
        {
            int i = (int)corner;
            bool wasDisabled = disabled[i];
            disabled[i] = false;
            if (list == null || managed.Count == 0) return null;
            int bit = Bit(corner);
            List<T> filtered = null;
            for (int j = 0; j < list.Count; j++)
            {
                var item = list[j];
                bool holdInactive = false;
                if (item != null && managed.Contains(item))
                {
                    bool? active = activeState(item);
                    if (!active.HasValue)
                    {
                        suppressedBy.Remove(item);
                        wasActive.Remove(item);
                    }
                    else
                    {
                        int held = suppressedBy.TryGetValue(item, out int mask) ? mask : 0;
                        int remaining = wasDisabled ? (held & ~bit) : held;
                        if (remaining != 0)
                        {
                            suppressedBy[item] = remaining;
                            holdInactive = true;
                        }
                        else
                        {
                            if (held != 0) suppressedBy.Remove(item);
                            bool savedActive = wasActive.TryGetValue(item, out bool saved) && saved;
                            wasActive.Remove(item);
                            holdInactive = !active.Value && !savedActive;
                        }
                    }
                }
                if (holdInactive)
                {
                    if (filtered == null) filtered = list.Take(j).ToList();
                }
                else if (filtered != null)
                {
                    filtered.Add(item);
                }
            }
            return filtered;
        }
    }
}
