using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;

static partial class PhonePlacementHarness
{
    internal readonly record struct Vector2(float x, float y);
    internal readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 operator *(Vector3 v, float scale) => new(v.x * scale, v.y * scale, v.z * scale);
    }
    internal readonly record struct Rect(float x, float y, float width, float height)
    {
        internal Vector2 center => new(x + width / 2, y + height / 2);
    }
    internal sealed class Transform
    {
        internal Vector3 position, localScale = new(1, 1, 1);
        internal Vector3 lossyScale = new(1, 1, 1);
        internal Transform parent;
        internal readonly GameObject gameObject;
        internal PopupRoot Popup;
        internal Transform() => gameObject = new GameObject { Node = this };
        internal T GetComponentInParent<T>() where T : class
        {
            for (Transform node = this; node != null; node = node.parent)
                if (node.Popup is T component) return component;
            return null;
        }
        internal Quaternion LocalRotation = Quaternion.Identity;
        internal Quaternion rotation
        {
            get => (parent?.rotation ?? Quaternion.Identity) * LocalRotation;
            set => LocalRotation = Quaternion.Inverse(parent?.rotation ?? Quaternion.Identity) * value;
        }
        internal Matrix4x4 localToWorldMatrix => Matrix4x4.CreateTranslation(position.x, position.y, position.z);
    }
    internal sealed class Camera
    {
        internal readonly Transform transform = new();
        internal Rect pixelRect = new(0, 0, 1280, 720);
        internal Matrix4x4 worldToCameraMatrix => Matrix4x4.Identity;
        internal Matrix4x4 projectionMatrix = Matrix4x4.Identity;
    }
    internal class Component { internal readonly Transform transform = new(); }
    internal class MonoBehaviour { }
    internal sealed class PopupRoot : Component { }
    internal sealed class OverlayUI : Component
    {
        internal static OverlayUI Instance;
        internal static OverlayUI Get() => Instance;
        internal bool HasObject(GameObject target)
        {
            for (Transform node = target.Node; node != null; node = node.parent)
                if (node == transform) return true;
            return false;
        }
    }
    internal sealed class GameObject
    {
        internal Transform Node;
        internal MonoBehaviour Saved;
        internal T AddComponent<T>() where T : MonoBehaviour, new() => (T)(Saved = new T());
    }
    internal sealed class UIBButton : Component
    {
        internal readonly GameObject gameObject = new();
        internal readonly Component Label = new();
        internal bool HasBounds;
        internal int Measurements;
        internal T GetComponent<T>() where T : MonoBehaviour => gameObject.Saved as T;
    }
    private static class Screen { internal static int width, height; }
    private static class Mathf { internal static float Min(float a, float b) => Math.Min(a, b); }
    private static class NativeUiTree
    {
        internal static object PhoneRenderPassOf(GameObject _) => null;
        internal static bool PopupMatrices(Camera camera, object pass, out Matrix4x4 view, out Matrix4x4 projection)
        { view = projection = default; return false; }
        internal static Vector3 ProjectPoint(Vector3 world, Camera camera, object pass) => world;
        internal static Vector3 UnprojectPoint(Vector3 screen, Camera camera, object pass) => screen;
        internal static void MoveOnScreen(Transform node, Camera camera, object pass, Vector2 from, Vector2 to) =>
            node.position = new Vector3(node.position.x + to.x - from.x, node.position.y + to.y - from.y, node.position.z);
    }
    private static Component LabelOf(UIBButton button) => button.Label;
    // Stub Unity's camera axes and projection. Test the production label-relative rotation and placement code.
    private static void FaceCamera(UIBButton button, Camera camera) => FaceLabel(button, camera.transform.rotation);
    private static Rect PlankBounds(UIBButton button, Camera camera, object pass)
    {
        button.Measurements++;
        if (!button.HasBounds) return default;
        var position = button.transform.position;
        var scale = button.transform.localScale;
        return new Rect(position.x - 100 * scale.x, position.y - 20 * scale.y, 200 * scale.x, 40 * scale.y);
    }

    internal static void Run(Action<bool, string> check)
    {
        CheckUniformParent(check);
        Screen.width = 1280; Screen.height = 720;
        var button = new UIBButton();
        var camera = new Camera();
        camera.transform.rotation = Quaternion.CreateFromYawPitchRoll(.17f, -.37f, .11f);
        var anchor = new Transform { position = new Vector3(1000, 200, 8) };
        button.Label.transform.parent = button.transform;
        button.Label.transform.LocalRotation = Quaternion.CreateFromYawPitchRoll(0, MathF.PI / 2, 0);
        var slot = new DeckRect(926, 220, 180, 43);
        check(!PlacePhonePlank(button, camera, anchor, slot, "Guide"), "unknown button bounds wait for another frame");
        button.HasBounds = true;
        check(PlacePhonePlank(button, camera, anchor, slot, "Guide"), "Phone plank retries when the plate gains bounds");
        check(Math.Abs(Quaternion.Dot(button.Label.transform.rotation, camera.transform.rotation)) > .99999f,
            "the tilted UberText label faces the camera after rotating the whole plank");

        var pose = button.transform;
        var placed = (pose.position, pose.rotation, pose.localScale, button.Measurements);
        check(Enumerable.Range(0, 1000).All(_ => PlacePhonePlank(button, camera, anchor, slot, "Guide")) &&
            placed == (pose.position, pose.rotation, pose.localScale, button.Measurements), "still Phone layout leaves the plank untouched");

        anchor.position = anchor.position with { z = 9 };
        check(PlacePhonePlank(button, camera, anchor, slot, "Guide") && pose.position.z == 9 && button.Measurements == placed.Measurements + 3,
            "changed native anchor triggers a new fit at its depth");
        Screen.width = 2560;
        check(PlacePhonePlank(button, camera, anchor, slot, "Guide") && button.Measurements == placed.Measurements + 6,
            "changed screen dimensions invalidate placement even with the same slot");
        camera.projectionMatrix = Matrix4x4.CreateScale(2);
        check(PlacePhonePlank(button, camera, anchor, slot, "Guide") && button.Measurements == placed.Measurements + 9,
            "changed projection invalidates placement");
        slot = new DeckRect(946, 215, 180, 43);
        check(PlacePhonePlank(button, camera, anchor, slot, "Guide") && pose.position.x == 1036 && button.Measurements == placed.Measurements + 12,
            "changed slot repositions the plank");
        check(PlacePhonePlank(button, camera, anchor, slot, "REMATCH") && pose.localScale == placed.localScale &&
            button.Measurements == placed.Measurements + 15, "changed label remeasures and refits from the original uniform scale");
    }

    private static void CheckUniformParent(Action<bool, string> check)
    {
        var world = new Transform();
        var bar = new Transform { parent = world, lossyScale = new Vector3(-1, 1.05f, 1) };
        var stretched = new Transform { parent = bar, lossyScale = new Vector3(53.45f, 1, 1) };
        var gear = new Transform { parent = stretched };
        check(UniformParent(gear) == bar, "Phone gear skips its stretched parent and accepts the nearest uniform scale within 5%");
        bar.lossyScale = new Vector3(1, 1.051f, 1);
        check(UniformParent(gear) == world, "parent just outside the 5% tolerance is skipped");
        bar.lossyScale = new Vector3(0, 0, 0);
        check(UniformParent(gear) == world, "zero scale is skipped");

        var popup = new PopupRoot();
        popup.transform.Popup = popup;
        popup.transform.parent = world;
        stretched.parent = popup.transform;
        check(UniformParent(gear) == popup.transform, "Phone popup keeps its own render pass");
        popup.transform.lossyScale = new Vector3(2, 1, 1);
        check(UniformParent(gear) == null, "Phone popup search stops at its root");

        var overlay = new OverlayUI();
        OverlayUI.Instance = overlay;
        overlay.transform.parent = world;
        overlay.transform.lossyScale = new Vector3(2, 1, 1);
        stretched.parent = overlay.transform;
        check(UniformParent(gear) == overlay.transform, "Phone overlay falls back to its own root when all parents are stretched");
        stretched.parent = null;
        check(UniformParent(gear) == null, "Phone control outside the overlay falls back to the scene root");
        OverlayUI.Instance = null;
    }
}
