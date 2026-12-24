using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Corner = BoardCornerLists.Corner;
using Node = BoardCornerLists.Node;
#if !SOLOSTONE_RELEASE
using MiniJSON;
#endif

internal static class NativeBoardCorners
{
    private sealed class Summary
    {
        internal bool Normalized, Changed;
        internal int Expanded, Moved;
        internal readonly BoardCornerLists.ToggleTracker<GameObject> Tracker = new BoardCornerLists.ToggleTracker<GameObject>();
    }

    private static readonly ConditionalWeakTable<Board, Summary> Boards = new ConditionalWeakTable<Board, Summary>();
    private static ManualLogSource log;

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(Board), "SetCornerEnabled", new[] { typeof(CornerReplacementPosition), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(NativeBoardCorners), nameof(BeforeSetCornerEnabled)),
            postfix: new HarmonyMethod(typeof(NativeBoardCorners), nameof(AfterSetCornerEnabled)));
    }

    private static void BeforeSetCornerEnabled(Board __instance, CornerReplacementPosition __0, bool __1, ref List<GameObject> __state)
    {
        try
        {
            if (__instance == null) return;
            if (!Boards.TryGetValue(__instance, out var summary))
            {
                summary = NormalizeBoard(__instance, out string message);
                Boards.Add(__instance, summary);
                if (message != null)
                {
                    try { log?.LogInfo(message); }
                    catch { }
                }
            }
            if (!(ToCorner(__0) is Corner corner)) return;
            var list = ReadLists(__instance)[(int)corner];
            if (!__1)
            {
                summary.Tracker.OnDisable(corner, list, obj => obj == null ? (bool?)null : obj.activeSelf);
                return;
            }
            // Temporarily omit originally-inactive or still-suppressed managed objects so native enable never wakes them.
            var filtered = summary.Tracker.FilterEnable(corner, list, obj => obj == null ? (bool?)null : obj.activeSelf);
            if (filtered != null)
            {
                __state = list;
                WriteList(__instance, corner, filtered);
            }
        }
        catch (Exception error) { log?.LogWarning("boards: corner normalization failed: " + error.GetBaseException().Message); }
    }

    private static void AfterSetCornerEnabled(Board __instance, CornerReplacementPosition __0, List<GameObject> __state)
    {
        if (__instance == null || __state == null) return;
        try
        {
            if (ToCorner(__0) is Corner corner) WriteList(__instance, corner, __state);
        }
        catch (Exception error) { log?.LogWarning("boards: corner restore failed: " + error.GetBaseException().Message); }
    }

    private static Summary NormalizeBoard(Board board, out string logMessage)
    {
        logMessage = null;
        var scene = new BoardScene(board);
        var lists = ReadLists(board);
        var originalSets = lists.Select(list => new HashSet<GameObject>(list ?? Enumerable.Empty<GameObject>())).ToArray();
        var nodes = lists.Select(list => (IReadOnlyList<Node>)(list == null ? Array.Empty<Node>() : list.Select(scene.Describe).ToArray())).ToArray();
        var result = BoardCornerLists.Normalize(nodes);
        var summary = new Summary { Normalized = true, Changed = result.Changed, Expanded = result.Expanded, Moved = result.Moved };
        if (result.Changed)
        {
            var next = result.Lists.Select((list, i) => ReferenceEquals(list, nodes[i]) ? lists[i]
                : list.Select(node => scene.Objects[node.Id]).ToList()).ToArray();
            for (int i = 0; i < next.Length; i++)
            {
                if (next[i] == null) continue;
                foreach (var obj in next[i])
                    if (obj != null && !originalSets[i].Contains(obj))
                        summary.Tracker.Track(obj);
            }
            board.m_TopLeftBoardAssets = next[(int)Corner.TopLeft];
            board.m_TopRightBoardAssets = next[(int)Corner.TopRight];
            board.m_BottomLeftBoardAssets = next[(int)Corner.BottomLeft];
            board.m_BottomRightBoardAssets = next[(int)Corner.BottomRight];
            logMessage = $"boards: normalized corners board={BoardId()} expanded={result.Expanded} moved={result.Moved}"
                + $" counts={string.Join(",", ReadLists(board).Select(list => list?.Count ?? 0))}";
        }
        // Also track any object still shared across multiple final corner lists so early re-enables respect other disabled corners.
        var seen = new HashSet<GameObject>();
        foreach (var list in ReadLists(board))
        {
            if (list == null) continue;
            var inCorner = new HashSet<GameObject>();
            foreach (var obj in list)
                if (obj != null && inCorner.Add(obj) && !seen.Add(obj))
                    summary.Tracker.Track(obj);
        }
        return summary;
    }

    private static void WriteList(Board board, Corner corner, List<GameObject> list)
    {
        switch (corner)
        {
            case Corner.TopLeft: board.m_TopLeftBoardAssets = list; break;
            case Corner.TopRight: board.m_TopRightBoardAssets = list; break;
            case Corner.BottomLeft: board.m_BottomLeftBoardAssets = list; break;
            case Corner.BottomRight: board.m_BottomRightBoardAssets = list; break;
        }
    }

    private static Corner? ToCorner(CornerReplacementPosition position)
    {
        switch (position)
        {
            case CornerReplacementPosition.TOP_LEFT: return Corner.TopLeft;
            case CornerReplacementPosition.TOP_RIGHT: return Corner.TopRight;
            case CornerReplacementPosition.BOTTOM_LEFT: return Corner.BottomLeft;
            case CornerReplacementPosition.BOTTOM_RIGHT: return Corner.BottomRight;
            default: return null;
        }
    }

    private static int BoardId() => GameMgr.Get()?.GetGameSetup()?.Board ?? 0;

    private static List<GameObject>[] ReadLists(Board board) => new[] {
        board.m_TopLeftBoardAssets, board.m_TopRightBoardAssets, board.m_BottomLeftBoardAssets, board.m_BottomRightBoardAssets
    };

    private sealed class BoardScene
    {
        private readonly Board board;
        private readonly Transform root;
        private bool originResolved;
        private Vector3 origin;
        internal readonly Camera Camera;
        internal readonly Dictionary<int, GameObject> Objects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, (Node Node, Geometry Geometry)> nodes = new Dictionary<int, (Node, Geometry)>();

        internal BoardScene(Board board)
        {
            this.board = board;
            root = board.transform;
            Camera = Camera.main;
        }

        internal Node Describe(GameObject obj)
        {
            if (obj == null) return null;
            int id = obj.GetInstanceID();
            if (nodes.TryGetValue(id, out var saved)) return saved.Node;

            bool ownInteractive = false, ownGeometry = false;
            var geometry = new Geometry();
            foreach (var component in obj.GetComponents<Component>())
            {
                switch (component)
                {
                    case Collider collider:
                        ownInteractive = ownGeometry = true;
                        if (collider.enabled) Include(ref geometry.Colliders, collider.bounds);
                        break;
                    case Renderer renderer:
                        ownGeometry |= renderer is MeshRenderer || renderer is SkinnedMeshRenderer;
                        var renderBounds = renderer.bounds;
                        Include(ref geometry.Renderers, renderBounds);
                        if (renderer.enabled && renderer.GetType().Name != "ParticleSystemRenderer")
                            Include(ref geometry.EnabledRenderers, renderBounds);
                        break;
                    default:
                        ownInteractive |= IsFsm(component);
                        break;
                }
            }

            var ownBounds = geometry;
            bool interactive = ownInteractive;
            var transform = obj.transform;
            var children = new Node[transform.childCount];
            for (int i = 0; i < children.Length; i++)
            {
                var child = Describe(transform.GetChild(i).gameObject);
                children[i] = child;
                interactive |= child.Interactive;
                var childGeometry = nodes[child.Id].Geometry;
                Include(ref geometry.Colliders, childGeometry.Colliders);
                Include(ref geometry.EnabledRenderers, childGeometry.EnabledRenderers);
                Include(ref geometry.Renderers, childGeometry.Renderers);
            }

            // A child handle must not pull a parent with its own interaction into another corner.
            var classificationGeometry = ownInteractive ? ownBounds : geometry;
            var extent = classificationGeometry.Colliders ?? classificationGeometry.EnabledRenderers ?? classificationGeometry.Renderers;
            var center = extent?.center ?? transform.position;
            bool hasPosition = extent.HasValue || (center - root.position).sqrMagnitude > 0.000001f;
            Corner? spatial = hasPosition ? Quadrant(center, 0.04f) : null;
            Corner? fallback = hasPosition ? (spatial ?? Quadrant(center, 0f)) : null;
            var result = new Node(id, obj.name, AncestorCorner(transform), spatial, fallback, ownInteractive, interactive, ownGeometry, children);
            Objects.Add(id, obj);
            nodes.Add(id, (result, geometry));
            return result;
        }

        private struct Geometry
        {
            internal Bounds? Colliders, EnabledRenderers, Renderers;
        }

        private static void Include(ref Bounds? aggregate, Bounds? next)
        {
            if (!next.HasValue || next.Value.size.sqrMagnitude == 0) return;
            if (!aggregate.HasValue) { aggregate = next; return; }
            var bounds = aggregate.Value;
            bounds.Encapsulate(next.Value);
            aggregate = bounds;
        }

        internal Corner? Quadrant(Vector3 center, float viewportDeadzone = 0.04f)
        {
            if (Camera != null)
            {
                var viewport = Camera.WorldToViewportPoint(center);
                if (viewport.z > 0) return Quadrant(viewport.x - 0.5f, viewport.y - 0.5f, viewportDeadzone);
            }
            Vector3 local = root.InverseTransformPoint(center) - LocalOrigin();
            return Quadrant(local.x, local.z, viewportDeadzone > 0f ? 0.001f : 0f);
        }

        private Vector3 LocalOrigin()
        {
            if (originResolved) return origin;
            originResolved = true;
            try
            {
                var plane = board.FindCollider("DragPlane");
                if (plane != null && plane.bounds.size.sqrMagnitude > 0)
                {
                    origin = root.InverseTransformPoint(plane.bounds.center);
                    return origin;
                }
            }
            catch { }
            origin = Vector3.zero;
            return origin;
        }

        private static Corner? Quadrant(float x, float y, float deadzone)
        {
            if (deadzone > 0f ? (Math.Abs(x) < deadzone || Math.Abs(y) < deadzone) : (x == 0f || y == 0f)) return null;
            if (x < 0) return y > 0 ? Corner.TopLeft : Corner.BottomLeft;
            return y > 0 ? Corner.TopRight : Corner.BottomRight;
        }

        internal Corner? AncestorCorner(Transform transform)
        {
            Corner? outermost = null;
            for (var parent = transform.parent; parent != null && parent != root; parent = parent.parent)
                if (BoardCornerLists.Token(parent.name) is Corner hint) outermost = hint;
            return outermost;
        }
    }

    private static bool IsFsm(Component component) => component != null && component.GetType().Name == "PlayMakerFSM";

#if !SOLOSTONE_RELEASE
    internal static JsonNode ReadSummary(Board board)
    {
        Summary summary = null;
        if (board != null) Boards.TryGetValue(board, out summary);
        return new JsonNode {
            { "boardId", board == null ? 0 : BoardId() }, { "normalized", summary?.Normalized ?? false },
            { "changed", summary?.Changed ?? false }, { "expanded", summary?.Expanded ?? 0 }, { "moved", summary?.Moved ?? 0 }
        };
    }

    internal static JsonNode ReadProps(Board board)
    {
        var result = ReadSummary(board);
        var counts = new JsonNode();
        var assets = new JsonNode();
        var props = new JsonList();
        result.Add("cornerCounts", counts);
        result.Add("cornerAssets", assets);
        result.Add("props", props);
        if (board == null) return result;

        var lists = ReadLists(board);
        foreach (var corner in BoardCornerLists.Corners)
        {
            var list = lists[(int)corner];
            counts.Add(corner.ToString(), list?.Count ?? 0);
            assets.Add(corner.ToString(), list == null ? new JsonList() : TestControlProtocol.List(list.Select(obj => obj == null ? null : Path(obj.transform))));
        }

        var scene = new BoardScene(board);
        foreach (var transform in board.GetComponentsInChildren<Transform>(true))
        {
            var colliders = transform.GetComponents<Collider>();
            var fsms = transform.GetComponents<Behaviour>().Where(IsFsm).ToArray();
            foreach (var collider in colliders) props.Add(Prop(scene, transform, collider, fsms));
            if (colliders.Length == 0 && fsms.Length != 0) props.Add(Prop(scene, transform, null, fsms));
        }
        return result;
    }

    private static JsonNode Prop(BoardScene scene, Transform transform, Collider collider, Behaviour[] fsms)
    {
        var bounds = collider == null ? default : collider.bounds;
        var center = bounds.size.sqrMagnitude > 0 ? bounds.center : transform.position;
        var corner = scene.AncestorCorner(transform) ?? BoardCornerLists.Token(transform.name) ?? scene.Quadrant(center);
        int? x = null, y = null;
        Collider hitTop = null;
        var camera = scene.Camera;
        if (camera != null && Screen.width > 0 && Screen.height > 0)
        {
            var screen = camera.WorldToScreenPoint(center);
            if (screen.z > 0)
            {
                x = Mathf.RoundToInt(screen.x * 1280f / Screen.width);
                y = Mathf.RoundToInt((1f - screen.y / Screen.height) * 720f);
                var pixel = new Vector3(x.Value * Screen.width / 1280f, (720 - y.Value) * Screen.height / 720f, 0);
                if (Physics.Raycast(camera.ScreenPointToRay(pixel), out var hit, camera.farClipPlane, camera.eventMask & camera.cullingMask))
                    hitTop = hit.collider;
            }
        }
        return new JsonNode {
            { "path", Path(transform) }, { "quadrant", corner?.ToString() }, { "x", x }, { "y", y },
            { "active", transform.gameObject.activeInHierarchy }, { "enabled", collider == null ? fsms.Any(fsm => fsm.enabled) : collider.enabled },
            { "hitTop", hitTop == null ? null : Path(hitTop.transform) }, { "hitsThis", collider != null && hitTop == collider },
            { "fsmCount", fsms.Length }, { "activeFsms", fsms.Count(fsm => fsm.isActiveAndEnabled) }
        };
    }

    private static string Path(Transform transform)
    {
        var names = new Stack<string>();
        for (var at = transform; at != null; at = at.parent) names.Push(at.name);
        return string.Join("/", names);
    }
#endif
}
