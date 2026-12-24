using Corner = BoardCornerLists.Corner;
using Node = BoardCornerLists.Node;
using UnityEngine;

internal static partial class BoardSceneTests
{
    internal static void Run()
    {
        CenteredParentKeepsItsCorner(new Collider { bounds = new Bounds(default, Vector3.one) });
        CenteredParentKeepsItsCorner(new PlayMakerFSM());
        PositionedParentKeepsItsCorner();
        OutermostCornerPrecedesNestedName();
        Console.WriteLine("PASS board scene interaction bounds");
    }

    private static void CenteredParentKeepsItsCorner(Component interaction)
    {
        var root = new GameObject(1, "Board", default);
        var parent = root.Add(new GameObject(2, "Center", default, interaction));
        var handlePosition = new Vector3(3, 0, 3);
        var handle = parent.Add(new GameObject(3, "Handle", handlePosition,
            new Collider { bounds = new Bounds(handlePosition, Vector3.one) }));
        var scene = new BoardScene(new Board(root.transform));
        Node described = scene.Describe(parent);
        Node describedHandle = scene.Describe(handle);
        Require(described.OwnInteractive && described.SpatialCorner == null && described.FallbackCorner == null,
            "centered parent keeps its own position despite an off-center child");
        Require(describedHandle.SpatialCorner == Corner.TopRight, "child handle still classifies as top-right");
        var lists = new IReadOnlyList<Node>[] { Array.Empty<Node>(), new[] { describedHandle }, new[] { described }, Array.Empty<Node>() };
        var result = BoardCornerLists.Normalize(lists);
        Require(!result.Changed && result.Lists[(int)Corner.BottomLeft].Single() == described,
            "the bottom-left list still toggles the centered parent");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void PositionedParentKeepsItsCorner()
    {
        var root = new GameObject(1, "Board", default);
        var parentPosition = new Vector3(-2, 0, -2);
        var parent = root.Add(new GameObject(2, "Parent", parentPosition,
            new Collider { bounds = new Bounds(parentPosition, Vector3.one) }));
        var handlePosition = new Vector3(3, 0, 3);
        var handle = parent.Add(new GameObject(3, "Handle", handlePosition,
            new Collider { bounds = new Bounds(handlePosition, Vector3.one) }));
        var scene = new BoardScene(new Board(root.transform));
        Node described = scene.Describe(parent);
        Node describedHandle = scene.Describe(handle);
        Require(described.SpatialCorner == Corner.BottomLeft && describedHandle.SpatialCorner == Corner.TopRight,
            "parent and child geometry classify in opposite corners");

        var empty = Array.Empty<Node>();
        var ownList = new IReadOnlyList<Node>[] { empty, new[] { describedHandle }, new[] { described }, empty };
        Require(!BoardCornerLists.Normalize(ownList).Changed, "foreign child claim does not remove a positioned parent");

        var wrongList = new IReadOnlyList<Node>[] { empty, new[] { described, describedHandle }, empty, empty };
        var moved = BoardCornerLists.Normalize(wrongList);
        Require(moved.Moved == 1 && moved.Expanded == 0 && moved.Lists[(int)Corner.BottomLeft].Single() == described
            && moved.Lists[(int)Corner.TopRight].Single() == describedHandle, "positioned parent moves to its own corner intact");
        Require(!BoardCornerLists.Normalize(moved.Lists).Changed, "positioned parent stays in its own corner");
    }

    private static void OutermostCornerPrecedesNestedName()
    {
        var root = new GameObject(1, "Board", default);
        var topRight = root.Add(new GameObject(2, "TR", default));
        var copied = topRight.Add(new GameObject(3, "BL_Prefab", default));
        var collider = copied.Add(new GameObject(4, "Collider", default, new Collider()));
        Require(new BoardScene(new Board(root.transform)).Describe(collider).ExplicitCorner == Corner.TopRight,
            "outer corner scope takes precedence over a copied inner prefab name");
    }

    // BoardScene reads world-space bounds. The fixture uses an unrotated board with no camera or drag plane.
    private sealed class Board(Transform root)
    {
        internal Transform transform => root;
        internal Collider FindCollider(string name) => null;
    }

    private sealed class Camera
    {
        internal static Camera main => null;
        internal Vector3 WorldToViewportPoint(Vector3 world) => throw new NotSupportedException();
    }

    private sealed class GameObject(int id, string name, Vector3 position, params Component[] components)
    {
        internal string name { get; } = name;
        internal readonly Transform transform = new(position);
        internal int GetInstanceID() => id;
        internal T[] GetComponents<T>() => components.OfType<T>().ToArray();

        internal GameObject Add(GameObject child)
        {
            child.transform.parent = transform;
            child.transform.gameObject = child;
            transform.Children.Add(child.transform);
            return child;
        }
    }

    private sealed class Transform(Vector3 worldPosition)
    {
        internal GameObject gameObject;
        internal Transform parent;
        internal readonly List<Transform> Children = new();
        internal Vector3 position => worldPosition;
        internal string name => gameObject.name;
        internal int childCount => Children.Count;
        internal Transform GetChild(int index) => Children[index];
        internal Vector3 InverseTransformPoint(Vector3 world) => world - position;
    }

    private struct Bounds(Vector3 center, Vector3 size)
    {
        private Vector3 min = center - size * 0.5f;
        private Vector3 max = center + size * 0.5f;
        internal readonly Vector3 center => (min + max) * 0.5f;
        internal readonly Vector3 size => max - min;

        internal void Encapsulate(Bounds other)
        {
            min = new Vector3(Math.Min(min.x, other.min.x), Math.Min(min.y, other.min.y), Math.Min(min.z, other.min.z));
            max = new Vector3(Math.Max(max.x, other.max.x), Math.Max(max.y, other.max.y), Math.Max(max.z, other.max.z));
        }
    }

    private class Component;
    private sealed class PlayMakerFSM : Component;
    private sealed class Collider : Component
    {
        internal bool enabled => true;
        internal Bounds bounds;
    }

    private class Renderer : Component
    {
        internal bool enabled => true;
        internal Bounds bounds => default;
    }
    private sealed class MeshRenderer : Renderer;
    private sealed class SkinnedMeshRenderer : Renderer;
}
