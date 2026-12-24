using Corner = BoardCornerLists.Corner;
using Node = BoardCornerLists.Node;

internal static class BoardCornerListsTests
{
    internal static void Run()
    {
        Tokens();
        Kobolds();
        ScopedClickables(26, "PlantA_Leaf", "TopLeft", "TopRight", "BottomLeft", "BottomRight");
        ScopedClickables(54, "Braizer", "TL", "TR", "BL", "BR");
        Stormwind();
        Blackrock();
        Darkmoon();
        Cataclysm();
        DuplicateClaimPreservesSingleCornerParent();
        AmbientFxDoesNotSplitCorner();
        UnclassifiedAmbientKeepsBoardCompatible();
        DeadZoneInteractiveStaysCovered();
        SingleForeignPropInUnscopedContainer();
        ToggleTrackerPreservesInactiveAndSharedSuppression();
        CrossCornerWrapperWithClaimedChild();
        Console.WriteLine("PASS board corner lists (7 boards, tokens, edge cases, toggle tracker, all-corner shutdown, idempotency, nulls and duplicates)");
    }

    private static void Tokens()
    {
        foreach (var (name, expected) in new (string, Corner?)[] {
            ("tl", Corner.TopLeft), ("LOOT-TR Candle", Corner.TopRight), ("Ground_Top_Left", Corner.TopLeft),
            ("Group-Top-Right-Fog", Corner.TopRight), ("UNG_BottomLeft", Corner.BottomLeft),
            ("Border Bottom_Right", Corner.BottomRight), ("DMF_BL_Eyedude", Corner.BottomLeft), ("Fx-Bottom-Right", Corner.BottomRight),
            ("BL(Clone)", Corner.BottomLeft), ("TR (Clone)", Corner.TopRight), ("Clickables_TL(Clone)(Clone)", Corner.TopLeft),
            ("Bottle", null), ("TRain", null), ("Bright", null), ("TopLeftGround", null), ("Fx.BL", null), ("TL_FX_BR", null)
        })
            Require(BoardCornerLists.Token(name) == expected, "corner token " + name);
    }

    private static void Kobolds()
    {
        var tl = Group(1, "TL", Prop(11, "Candle", Corner.TopLeft), Prop(12, "Coin_Flipper", Corner.TopLeft));
        var tr = Group(2, "TR", Prop(21, "Chest", Corner.TopRight), Prop(22, "Coin_Flipper", Corner.TopRight));
        var bl = Group(3, "BL", Prop(31, "Coin_Flipper", Corner.BottomLeft), Prop(32, "Shroom_Large", Corner.BottomLeft));
        var br = Group(4, "BR", Prop(41, "Hammer", Corner.BottomRight), Prop(42, "Coin_Flipper", Corner.BottomRight));
        var helper = new Node(5, "Shared Controller");
        var shared = Group(6, "Clickables", tl, tr, bl, br, helper);
        var tlMist = new Node(7, "GameObject");
        var trMist = new Node(8, "ICC_TR_UnderWisp");
        var mist = Group(9, "BackMist", tlMist, trMist);
        var ambient = new Node(10, "AmbientRock", spatialCorner: Corner.BottomRight, ownGeometry: true);

        var result = Normalize(61, Lists(new[] { ambient, shared, tlMist, null, tlMist }, new[] { trMist, shared },
            new[] { shared, mist }, new[] { shared }), Lists(new[] { ambient, tl, tlMist }, new[] { trMist, tr }, new[] { bl }, new[] { br }));
        Require(result.Expanded == 2 && result.Moved == 0, "board 61 expansion summary");
        Require(bl.Children.All(node => Hidden(result, node, Corner.BottomLeft)), "Arfus hides original BL props");
        Require(tl.Children.Concat(tr.Children).Concat(br.Children).All(node => !Hidden(result, node, Corner.BottomLeft)), "Arfus leaves TL/TR/BR playable");
        Require(tr.Children.All(node => Hidden(result, node, Corner.TopRight)), "Q'onzu hides original TR props");
        Require(bl.Children.All(node => !Hidden(result, node, Corner.TopRight)), "Q'onzu leaves BL playable");
        foreach (var prop in new[] { tl, tr, bl, br }.SelectMany(node => node.Children))
            Require(BoardCornerLists.Corners.Any(corner => Hidden(result, prop, corner)), "all corners hide " + prop.Name);
    }

    private static void ScopedClickables(int board, string name, params string[] labels)
    {
        var corners = labels.Select((label, i) => Group(i + 1, label, Prop(i + 5, i == 2 ? name : "Prop", (Corner)i))).ToArray();
        var nested = Group(9, "Container", corners[2], corners[3]);
        var shared = Group(10, "Clickables", corners[0], corners[1], nested);
        var result = Normalize(board, Lists(new[] { shared }, new[] { shared }, new[] { shared }, new[] { shared }),
            corners.Select(node => (IReadOnlyList<Node>)new[] { node }).ToArray());
        Require(result.Expanded == 2 && !Hidden(result, corners[2].Children[0], Corner.TopRight), $"board {board} keeps {name} active");
    }

    private static void Stormwind()
    {
        var lamp = Prop(1, "Lamp_Clickable", Corner.TopLeft);
        var inn = Prop(2, "STW_InnDoor", Corner.TopRight);
        var well = Prop(3, "WellBucket_Clickable", Corner.BottomLeft);
        var barrel = Prop(4, "Barrel_N_Box", Corner.BottomRight);
        var hay = Prop(5, "HayPile_Clickable", Corner.BottomRight);
        var gryphon = Prop(6, "STW_Gryphon_Clickable", Corner.BottomRight);
        var gryphon2 = new Node(7, "STW_Gryphon_Clickable 2", spatialCorner: Corner.BottomRight, interactive: true);
        var shared = Group(8, "Clickables", lamp, inn, well, barrel, hay);
        var fx = new Node(9, "FX_LightBugs_new", spatialCorner: Corner.BottomLeft, ownGeometry: true);

        var result = Normalize(1, Lists(new[] { fx, gryphon, gryphon2 }, new[] { shared, inn, gryphon, gryphon2 },
            new[] { well, gryphon, gryphon2 }, new[] { barrel, gryphon, gryphon2 }),
            Lists(new[] { fx, lamp }, new[] { inn }, new[] { well }, new[] { barrel, gryphon, gryphon2, hay }));
        Require(result.Moved == 6 && result.Expanded == 1, "Stormwind moved both Gryphon objects and expanded Clickables");
    }

    private static void Blackrock()
    {
        var chain = Prop(1, "Chain", Corner.TopRight);
        var bucket = Prop(2, "Anvil_Bucket", Corner.BottomLeft);
        var shared = Group(3, "Clickables", chain, bucket);
        Normalize(7, Lists(right: new[] { shared }), Lists(right: new[] { chain }, bottomLeft: new[] { bucket }));
    }

    private static void Darkmoon()
    {
        var eyeball = new Node(1, "Eyeball", ancestorCorner: Corner.BottomLeft, spatialCorner: Corner.TopRight, interactive: true, ownGeometry: true);
        var light = new Node(2, "Light8", ancestorCorner: Corner.BottomLeft, interactive: true, ownGeometry: true);
        var left = Group(3, "BL", light);
        var right = Group(4, "TR", Prop(5, "Light9", Corner.TopRight));
        var shared = Group(6, "Clickables", left, right);
        var cover = Group(7, "DMF_BL_Eyedude", eyeball);
        var result = Normalize(89, Lists(right: new[] { shared, eyeball }, bottomLeft: new[] { cover }),
            Lists(right: new[] { right }, bottomLeft: new[] { cover, left }));
        Require(result.Moved == 1 && result.Expanded == 1, "Darkmoon keeps true corner ancestor intact while expanding Clickables");

        var moving = new Node(8, "Eyeball", spatialCorner: Corner.BottomLeft, interactive: true, ownGeometry: true);
        var destination = new Node(9, "Mesh", ownGeometry: true, children: new[] { moving });
        var split = Normalize(89, Lists(right: new[] { moving }, bottomLeft: new[] { destination }),
            Lists(bottomLeft: new[] { destination }));
        Require(split.Moved == 1 && split.Expanded == 0, "Darkmoon destination mesh stays intact when misassigned child relocates into it");
    }

    private static void Cataclysm()
    {
        var offset = new Node(1, "Offset", ancestorCorner: Corner.TopLeft, ownGeometry: true);
        // Live board 143 puts copy-pasted BL_-prefixed props inside Board_CATA/TR/TR_CataclysmEvent_Controller/BaseClickables_TR.
        var trCollider = new Node(13, "Collider", ancestorCorner: Corner.TopRight, spatialCorner: Corner.TopRight, interactive: true, ownGeometry: true);
        var trBarrel = new Node(10, "BL_Barrel_Clickable", ancestorCorner: Corner.TopRight, spatialCorner: Corner.TopRight, interactive: true, ownGeometry: true, children: new[] { trCollider });
        var trHorn = new Node(11, "BL_Horn_Clickable", ancestorCorner: Corner.TopRight, spatialCorner: Corner.TopRight, interactive: true, ownGeometry: true);
        var trBase = new Node(12, "BaseClickables_TR", ancestorCorner: Corner.TopRight, interactive: true, ownGeometry: false, children: new[] { trBarrel, trHorn });
        var controller = new Node(2, "TR_CataclysmEvent_Controller", ancestorCorner: Corner.TopRight, interactive: true, ownGeometry: false, children: new[] { trBase });
        var drum = new Node(3, "BL_Drum_Clickable", ancestorCorner: Corner.BottomLeft, spatialCorner: Corner.TopLeft, interactive: true, ownGeometry: true);
        var sets = Lists(new[] { offset, Group(4, "Clickables_TL") }, new[] { controller, Group(5, "TR", controller), trCollider },
            new[] { Group(6, "BL_CataclysmEvent_Controller", drum) }, new[] { Group(7, "BR_CATA_Prefab") });
        var result = Normalize(143, sets, sets, changed: false);
        Require(ReferenceEquals(sets, result.Lists), "already-scoped Cataclysm lists retain identity even with BL_-named children and nested colliders under TR");
    }

    private static void DuplicateClaimPreservesSingleCornerParent()
    {
        var child = new Node(1, "Prop", ancestorCorner: Corner.BottomLeft, spatialCorner: Corner.BottomLeft, interactive: true, ownGeometry: true);
        var parent = new Node(2, "BL_MeshParent", spatialCorner: Corner.BottomLeft, interactive: true, ownGeometry: true, children: new[] { child });
        var result = Normalize(99, Lists(right: new[] { parent }, bottomLeft: new[] { parent }),
            Lists(bottomLeft: new[] { parent }));
        Require(result.Moved == 1 && result.Expanded == 0, "duplicate-claimed BL parent stays intact in BL without stripping parent mesh");
    }

    private static void AmbientFxDoesNotSplitCorner()
    {
        var clickable = Prop(1, "Torch", Corner.TopLeft);
        var ambientFx = new Node(2, "FloatingMote", spatialCorner: Corner.BottomRight, interactive: false, ownGeometry: false);
        var group = new Node(3, "CornerProps", null, null, null, false, true, false, clickable, ambientFx);
        var input = Lists(left: new[] { group });
        var result = Normalize(98, input, input, changed: false);
        Require(ReferenceEquals(input, result.Lists), "unlabeled non-interactive ambient FX does not split a TL corner container");
    }

    private static void UnclassifiedAmbientKeepsBoardCompatible()
    {
        var fx = new Node(1, "CenteredMist", ownGeometry: true);
        var shared = Group(2, "Ambient", fx);
        var input = Lists(right: new[] { shared }, bottomLeft: new[] { shared });
        var result = Normalize(98, input, input, changed: false);
        Require(ReferenceEquals(input, result.Lists) && result.Expanded == 0 && result.Moved == 0,
            "an unclassifiable ambient wrapper cannot remove a board's corner replacement eligibility");

        var missing = Lists(right: new Node[] { null });
        var missingResult = Normalize(98, missing, missing, changed: false);
        Require(ReferenceEquals(missing, missingResult.Lists),
            "a board with missing objects remains compatible under the client's raw list-count check");
    }

    private static void DeadZoneInteractiveStaysCovered()
    {
        var deadZoneFallback = new Node(1, "NearCenterProp", null, null, Corner.BottomLeft, true, true, true);
        var exactCenter = new Node(2, "ExactCenterProp", null, null, null, true, true, true);
        var meshChild = new Node(4, "VisualMesh", ownGeometry: true);
        var parentCollider = new Node(5, "ExactCenterParentCollider", null, null, null, true, true, true, meshChild);
        var namedDecor = new Node(6, "TR_Visual", ownGeometry: true);
        var parentWithNamedDecor = new Node(7, "ExactCenterParentNamedDecor", null, null, null, true, true, true, namedDecor);
        var trHandle = Prop(8, "TR_Handle", Corner.TopRight);
        var parentWithInteractiveChild = new Node(9, "ExactCenterParentInteractiveChild", null, null, null, true, true, true, trHandle);
        var shared = Group(3, "Clickables", deadZoneFallback, exactCenter, parentCollider, parentWithNamedDecor, parentWithInteractiveChild);
        var result = Normalize(97, Lists(left: new[] { shared }, right: new[] { shared }, bottomLeft: new[] { shared }, bottomRight: new[] { shared }),
            Lists(left: new[] { exactCenter, parentCollider, parentWithNamedDecor, parentWithInteractiveChild },
                right: new[] { exactCenter, parentCollider, parentWithNamedDecor, parentWithInteractiveChild },
                bottomLeft: new[] { deadZoneFallback, exactCenter, parentCollider, parentWithNamedDecor, parentWithInteractiveChild },
                bottomRight: new[] { exactCenter, parentCollider, parentWithNamedDecor, parentWithInteractiveChild }));
        Require(BoardCornerLists.Corners.Any(c => Hidden(result, deadZoneFallback, c)), "dead-zone interactive child stays covered by nearest quadrant");
        Require(BoardCornerLists.Corners.Any(c => Hidden(result, exactCenter, c)), "exact-center interactive child stays covered on all-corner shutdown");
        Require(BoardCornerLists.Corners.Any(c => Hidden(result, parentCollider, c)), "dead-center parent owning collider stays covered instead of recursing into mesh child");
        Require(BoardCornerLists.Corners.Any(c => Hidden(result, parentWithNamedDecor, c)), "dead-center parent owning collider stays covered even with named decorative child");
        Require(BoardCornerLists.Corners.Any(c => Hidden(result, parentWithInteractiveChild, c)), "dead-center parent owning collider stays covered even with interactive child");

        // Dead-center parent in BL whose child handle is explicitly claimed by TR keeps its own collider covered in BL.
        var claimedHandle = Prop(10, "CenterHandle", Corner.TopRight);
        var claimedParent = new Node(11, "DeadCenterParent", null, null, null, true, true, true, claimedHandle);
        var claimedResult = Normalize(97, Lists(right: new[] { claimedHandle }, bottomLeft: new[] { claimedParent }),
            Lists(right: new[] { claimedHandle }, bottomLeft: new[] { claimedParent }), changed: false);
        Require(Hidden(claimedResult, claimedParent, Corner.BottomLeft), "dead-center collider parent stays covered even when a child is claimed by TR");
    }

    private static void SingleForeignPropInUnscopedContainer()
    {
        var foreign = Prop(1, "TR_Prop", Corner.TopRight);
        var blAmbient = new Node(3, "AmbientMist", spatialCorner: Corner.BottomLeft, interactive: false, ownGeometry: true);
        // Mirrors Unity's aggregate collider bounds: the unscoped wrapper inherits spatialCorner=TopRight from TR_Prop.
        var wrapper = new Node(2, "Wrapper", null, Corner.TopRight, Corner.TopRight, false, true, false, foreign, blAmbient);
        var result = Normalize(96, Lists(bottomLeft: new[] { wrapper }), Lists(right: new[] { foreign }, bottomLeft: new[] { blAmbient }));
        Require(result.Expanded == 1 && result.Moved == 0
            && !Hidden(result, foreign, Corner.BottomLeft) && Hidden(result, foreign, Corner.TopRight)
            && !Hidden(result, blAmbient, Corner.TopRight) && Hidden(result, blAmbient, Corner.BottomLeft),
            "unscoped BL container with TR prop and BL ambient expands so TR hides only TR_Prop and BL keeps BL ambient");

        // Nested unscoped wrappers (Outer -> Inner(TR_Prop, BL_Ambient)) must also expand, even when BL ambient
        // geometry pulls the wrapper's aggregate bounds center into BL.
        var innerTr = new Node(4, "Inner", null, Corner.TopRight, Corner.TopRight, false, true, false, foreign, blAmbient);
        var outerTr = new Node(5, "Outer", null, Corner.TopRight, Corner.TopRight, false, true, false, innerTr);
        var nestedTr = Normalize(96, Lists(bottomLeft: new[] { outerTr }), Lists(right: new[] { foreign }, bottomLeft: new[] { blAmbient }));
        Require(nestedTr.Expanded == 2 && nestedTr.Moved == 0
            && !Hidden(nestedTr, blAmbient, Corner.TopRight) && Hidden(nestedTr, blAmbient, Corner.BottomLeft),
            "nested unscoped BL wrapper splits when aggregate center is TR");

        var innerBl = new Node(6, "InnerBl", null, Corner.BottomLeft, Corner.BottomLeft, false, true, false, foreign, blAmbient);
        var outerBl = new Node(7, "OuterBl", null, Corner.BottomLeft, Corner.BottomLeft, false, true, false, innerBl);
        var nestedBl = Normalize(96, Lists(bottomLeft: new[] { outerBl }), Lists(right: new[] { foreign }, bottomLeft: new[] { blAmbient }));
        Require(nestedBl.Expanded == 2 && nestedBl.Moved == 0
            && !Hidden(nestedBl, foreign, Corner.BottomLeft) && Hidden(nestedBl, foreign, Corner.TopRight)
            && !Hidden(nestedBl, blAmbient, Corner.TopRight) && Hidden(nestedBl, blAmbient, Corner.BottomLeft),
            "nested unscoped BL wrapper splits even when BL ambient pulls aggregate center into BL");
    }

    private static void ToggleTrackerPreservesInactiveAndSharedSuppression()
    {
        var tracker = new BoardCornerLists.ToggleTracker<FakeProp>();
        var shared = new FakeProp("shared", active: true);
        var initiallyInactive = new FakeProp("inactive", active: false);
        var initiallyActive = new FakeProp("active", active: true);
        var destroyed = new FakeProp("destroyed", active: true);
        tracker.Track(shared);
        tracker.Track(initiallyInactive);
        tracker.Track(initiallyActive);
        tracker.Track(destroyed);

        var tl = new List<FakeProp> { destroyed, shared };
        var bl = new List<FakeProp> { shared, initiallyInactive, initiallyActive };

        void Disable(Corner corner, List<FakeProp> list)
        {
            tracker.OnDisable(corner, list, p => p.Destroyed ? (bool?)null : p.Active);
            foreach (var p in list) if (!p.Destroyed) p.Active = false;
        }
        void Enable(Corner corner, List<FakeProp> list)
        {
            var run = tracker.FilterEnable(corner, list, p => p.Destroyed ? (bool?)null : p.Active) ?? list;
            foreach (var p in run) if (!p.Destroyed) { p.Active = true; p.Wakes++; }
        }

        // Disable BL, disable TL, destroy one asset, then enable TL: destroyed asset must not break shared suppression.
        Disable(Corner.BottomLeft, bl);
        Disable(Corner.TopLeft, tl);
        destroyed.Destroyed = true;
        Enable(Corner.TopLeft, tl);
        Require(!shared.Active && shared.Wakes == 0, "early TL enable with a destroyed entry still respects BL suppression");

        // Second disable on BL must not overwrite WasActive=true; subsequent enable wakes active props but not initiallyInactive.
        Disable(Corner.BottomLeft, bl);
        Enable(Corner.BottomLeft, bl);
        Require(shared.Active && initiallyActive.Active && !initiallyInactive.Active && initiallyInactive.Wakes == 0,
            "final BL enable wakes originally-active props and never wakes originally-inactive prop");

        // Redundant second enable must still never wake initiallyInactive.
        Enable(Corner.BottomLeft, bl);
        Require(!initiallyInactive.Active && initiallyInactive.Wakes == 0, "redundant second enable never wakes originally-inactive prop");
    }

    private sealed class FakeProp
    {
        internal readonly string Name;
        internal bool Active, Destroyed;
        internal int Wakes;
        internal FakeProp(string name, bool active) { Name = name; Active = active; }
    }

    private static void CrossCornerWrapperWithClaimedChild()
    {
        var child = new Node(1, "Decor", spatialCorner: Corner.BottomRight, ownGeometry: true);
        var parent = new Node(2, "Wrapper", null, Corner.TopRight, Corner.TopRight, false, true, false, child);
        var result = Normalize(1, Lists(bottomRight: new[] { child, parent }), Lists(bottomRight: new[] { child }));
        Require(result.Expanded == 1 && result.Moved == 0, "cross-corner parent with child claimed here expands cleanly");
    }

    private static Node Group(int id, string name, params Node[] children) => new Node(id, name, children: children);
    private static Node Prop(int id, string name, Corner corner) => new Node(id, name, spatialCorner: corner, interactive: true, ownGeometry: true);

    private static IReadOnlyList<Node>[] Lists(Node[] left = null, Node[] right = null, Node[] bottomLeft = null, Node[] bottomRight = null)
        => new IReadOnlyList<Node>[] { left ?? Array.Empty<Node>(), right ?? Array.Empty<Node>(), bottomLeft ?? Array.Empty<Node>(), bottomRight ?? Array.Empty<Node>() };

    private static BoardCornerLists.Result Normalize(int board, IReadOnlyList<Node>[] original, IReadOnlyList<Node>[] expected, bool changed = true)
    {
        var result = BoardCornerLists.Normalize(original);
        Require(result.Changed == changed, $"board {board} changed status");
        foreach (var corner in BoardCornerLists.Corners)
        {
            int index = (int)corner;
            var actual = result.Lists[index];
            Require(actual.SequenceEqual(expected[index]), $"board {board} {corner}: got [{string.Join(", ", actual.Select(node => node?.Name ?? "<missing>"))}]");
        }
        var repeated = BoardCornerLists.Normalize(result.Lists);
        Require(!repeated.Changed && repeated.Expanded == 0 && repeated.Moved == 0, $"board {board} repeat is a no-op");
        return result;
    }

    private static bool Hidden(BoardCornerLists.Result result, Node prop, Corner corner)
        => result.Lists[(int)corner].Any(node => Contains(node, prop));

    private static bool Contains(Node node, Node prop) => node.Id == prop.Id || node.Children.Any(child => Contains(child, prop));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
