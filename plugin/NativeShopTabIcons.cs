using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Owner 2026-10-25: each local shop category shows its own icon. The native tab widget only knows the icons in its
// ShopMainTabs atlas (NativeShopTabs.Icon), so a category can borrow any sprite, texture or client material the player's
// client already has installed; nothing is downloaded or shipped. Material icons (mat:<ref>) are composited inside a
// clean copy of the native round ShopMainTabs medallion frame so hover/selected rims stay authentic. Applied every few
// frames while the shop is open (the tab's SpriteSwitcher re-applies its own sprite on every rebind). A missing asset
// leaves the native framed atlas glyph.
internal static class NativeShopTabIcons
{
    // tab id -> "res:<embeddedPng>[@fill]", "mat:<assetRef>", "sprite:<name>" or "tex:<name>[@x,y,w,h]".
    // The [Shop] TabIcons cfg overrides these; "none" disables all overrides, "list" logs loaded sprites/textures/materials.
    internal static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [NativeShopTabs.Standard] = "res:SoloStone.Shop.Icons.standard.png@0.84",
        [NativeShopTabs.Wild] = "res:SoloStone.Shop.Icons.wild.png@0.88",
        [NativeShopTabs.Classic] = "res:SoloStone.Shop.Icons.classic.png@0.78",
    };
    private static readonly string[] IconRenderers = { "BaseIcon", "HighlightedIcon", "SelectedIcon" };
    private static Dictionary<string, string> wanted;
    private static readonly Dictionary<string, Sprite> resolved = new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);
    private static readonly HashSet<string> missing = new HashSet<string>(StringComparer.Ordinal);
    private static Action<string> log;
    private static bool failed, listing, listed;

    internal static void Configure(string setting, Action<string> logger)
    {
        log = logger;
        resolved.Clear(); missing.Clear(); failed = false;
        wanted = new Dictionary<string, string>(Defaults, StringComparer.Ordinal);
        listing = string.Equals((setting ?? "").Trim(), "list", StringComparison.OrdinalIgnoreCase); listed = false;
        if (listing) return;
        if (string.Equals((setting ?? "").Trim(), "none", StringComparison.OrdinalIgnoreCase)) { wanted.Clear(); return; }
        foreach (var pair in (setting ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int split = pair.IndexOf('=');
            if (split <= 0) continue;
            string id = pair.Substring(0, split).Trim(), value = pair.Substring(split + 1).Trim();
            if (value.Length == 0) wanted.Remove(id); else wanted[id] = value;
            if (Array.IndexOf(NativeShopTabs.Ids, id) < 0) log?.Invoke("[NativeShop] TabIcons: no category '" + id + "' (" + string.Join(", ", NativeShopTabs.Ids) + "); ignored");
        }
    }

    internal static void Tick(Component shop)
    {
        // Every few frames: a native rebind re-applies the atlas sprite at most a few frames before this swaps it back.
        if (listing && !listed && shop != null) { listed = true; List(shop); }
        if (failed || wanted == null || wanted.Count == 0 || shop == null || Time.frameCount % 4 != 0) return;
        try
        {
            foreach (var tab in shop.GetComponentsInChildren<ShopTab>(true))
            {
                string id = tab.CurrentData?.Id;
                if (id == null || !wanted.TryGetValue(id, out string asset)) continue;
                foreach (var renderer in tab.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (Array.IndexOf(IconRenderers, renderer.gameObject.name) < 0 || renderer.sprite == null) continue;
                    var sprite = Resolve(asset, renderer.sprite, renderer.gameObject.name);
                    if (sprite != null && renderer.sprite != sprite) renderer.sprite = sprite;
                }
            }
        }
        catch (Exception error) { failed = true; log?.Invoke("[NativeShop] inert: tab icons: " + error.Message); }
    }

    // Diagnostic: every loaded sprite (with its texture) and texture, so a cfg value can name one.
    private static void List(Component shop)
    {
        try
        {
            foreach (var tab in shop.GetComponentsInChildren<ShopTab>(true))
            {
                log?.Invoke("[NativeShop] tab: id=" + (tab.CurrentData?.Id ?? "") + " icon=" + (tab.CurrentData?.Icon ?? ""));
                foreach (var r in tab.GetComponentsInChildren<SpriteRenderer>(true))
                    log?.Invoke("[NativeShop]   sr: " + r.gameObject.name + " parent=" + (r.transform.parent?.name ?? "") + " active=" + r.gameObject.activeInHierarchy
                        + " sprite=" + (r.sprite == null ? "" : r.sprite.name + " rect=" + r.sprite.rect + " tex=" + (r.sprite.texture?.name ?? "")));
            }
            foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>().Where(s => s != null).OrderBy(s => s.name))
                log?.Invoke("[NativeShop] loaded sprite: " + sprite.name + " rect=" + sprite.rect + " texture=" + (sprite.texture == null ? "" : sprite.texture.name));
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => t != null).OrderBy(t => t.name))
                log?.Invoke("[NativeShop] loaded texture: " + texture.name + " " + texture.width + "x" + texture.height);
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>().Where(m => m != null && m.mainTexture != null).OrderBy(m => m.name))
                log?.Invoke("[NativeShop] loaded material: " + material.name + " tex=" + material.mainTexture.name + " off=" + material.mainTextureOffset + " scale=" + material.mainTextureScale);
        }
        catch (Exception error) { log?.Invoke("[NativeShop] loaded asset list failed: " + error.Message); }
    }

    private static byte[] LoadEmbeddedRgba(string resourceName, out int size)
    {
        size = 0;
        try
        {
            using (var stream = typeof(NativeShopTabIcons).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null) return null;
                var png = new byte[stream.Length];
                int read = 0;
                while (read < png.Length)
                {
                    int n = stream.Read(png, read, png.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                var rgba = NativeShopArtMath.DecodePngRgba(png, out int w, out int h);
                if (rgba == null || w != h) return null;
                size = w;
                return rgba;
            }
        }
        catch (Exception error) when (!(error is OutOfMemoryException))
        {
            log?.Invoke("[NativeShop] tab icon resource load failed (" + resourceName + "): " + error.Message);
            return null;
        }
    }

    private static Material LoadMaterial(string reference)
    {
        if (materials.TryGetValue(reference, out var cached)) return cached;
        Material loaded = null;
        try
        {
            object loader = NativeUIProbe.RewardAssetLoader;
            if (loader != null)
            {
                var load = loader.GetType().GetMethods().Single(m => m.Name == "LoadMaterial" && m.GetParameters().Length == 2);
                loaded = load.Invoke(loader, new[] { NativeRewardUI.AssetReference(load.GetParameters()[0].ParameterType, reference), false }) as Material;
            }
        }
        catch (Exception error) when (!(error is OutOfMemoryException))
        {
            log?.Invoke("[NativeShop] tab icon material load failed (" + reference + "): " + (error.InnerException ?? error).Message);
        }
        materials[reference] = loaded;
        return loaded;
    }

    // ShopMainTabs*_Featured has an unbroken 360-degree circular metallic rim (no protruding emblem tips), making it the
    // cleanest frame template for BaseIcon, HighlightedIcon and SelectedIcon.
    private static Sprite FrameSprite(string rendererName, Sprite fallback)
    {
        var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
        Sprite Find(string name) => sprites.FirstOrDefault(s => s != null && s.name == name);
        if (rendererName == "HighlightedIcon") return Find("ShopMainTabsHighlighted_Featured") ?? fallback;
        if (rendererName == "SelectedIcon") return Find("ShopMainTabsSelected_Featured") ?? Find("ShopMainTabsHighlighted_Featured") ?? fallback;
        return Find("ShopMainTabs_Featured") ?? fallback;
    }

    private static byte[] BlitRgba(Texture texture, Vector2 scale, Vector2 offset, int size)
    {
        var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.clear);
            Graphics.Blit(texture, target, scale, offset);
            var copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                var raw = copy.GetRawTextureData<byte>().ToArray();
                return raw;
            }
            finally { UnityEngine.Object.Destroy(copy); }
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); }
    }

    // GPU textures are not CPU-readable: blit the sub-rect into a temporary render target, read it back and clear the
    // pixels outside the inscribed circle (soft one-pixel edge).
    private static Texture2D RoundCopy(Texture2D texture, float[] box)
    {
        const int size = 128;
        var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        try
        {
            Graphics.Blit(texture, target, new Vector2(box[2], box[3]), new Vector2(box[0], box[1]));
            RenderTexture.active = target;
            var copy = new Texture2D(size, size, TextureFormat.ARGB32, false);
            copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            var pixels = copy.GetPixels32();
            float centre = (size - 1) / 2f, radius = size / 2f - 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                    var pixel = pixels[y * size + x];
                    pixel.a = (byte)(pixel.a * Mathf.Clamp01(radius - distance + 0.5f));
                    pixels[y * size + x] = pixel;
                }
            copy.SetPixels32(pixels);
            copy.Apply(false, true);
            copy.name = texture.name + "_SoloStoneTabIcon";
            return copy;
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); }
    }

    // Same on-screen size as the native icon it replaces.
    private static Sprite Resolve(string asset, Sprite native, string rendererName)
    {
        string key = asset + "|" + rendererName + "@" + native.bounds.size.x.ToString("R");
        if (resolved.TryGetValue(key, out var cached) && cached != null) return cached;
        if (missing.Contains(key)) return null;
        Sprite sprite = null;
        if (asset.StartsWith("res:", StringComparison.Ordinal))
        {
            string[] parts = asset.Substring(4).Split('@');
            float fill = parts.Length == 2 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) ? parsed : 0.84f;
            var frame = FrameSprite(rendererName, native);
            byte[] iconBytes = LoadEmbeddedRgba(parts[0], out int iconSize);
            if (iconBytes != null && iconSize >= 16 && frame != null && frame.texture != null && frame.texture.width > 0 && frame.texture.height > 0 && native.bounds.size.x > 0)
            {
                var rect = frame.rect;
                var frameScale = new Vector2(rect.width / frame.texture.width, rect.height / frame.texture.height);
                var frameOffset = new Vector2(rect.x / frame.texture.width, rect.y / frame.texture.height);
                var frameBytes = BlitRgba(frame.texture, frameScale, frameOffset, iconSize);
                var composed = NativeShopArtMath.ComposeMedallionIcon(frameBytes, iconBytes, iconSize, rendererName != "BaseIcon", fill);
                if (composed != null)
                {
                    var texture = new Texture2D(iconSize, iconSize, TextureFormat.RGBA32, false);
                    texture.LoadRawTextureData(composed);
                    texture.Apply(false, true);
                    texture.name = parts[0] + "_" + rendererName + "_SoloStoneTabIcon";
                    sprite = Sprite.Create(texture, new Rect(0, 0, iconSize, iconSize), new Vector2(0.5f, 0.5f), iconSize / native.bounds.size.x);
                }
            }
        }
        else if (asset.StartsWith("mat:", StringComparison.Ordinal))
        {
            var material = LoadMaterial(asset.Substring(4));
            var iconTex = material == null ? null : material.mainTexture;
            var frame = FrameSprite(rendererName, native);
            if (iconTex != null && frame != null && frame.texture != null && frame.texture.width > 0 && frame.texture.height > 0 && native.bounds.size.x > 0)
            {
                const int size = 128;
                var rect = frame.rect;
                var frameScale = new Vector2(rect.width / frame.texture.width, rect.height / frame.texture.height);
                var frameOffset = new Vector2(rect.x / frame.texture.width, rect.y / frame.texture.height);
                var frameBytes = BlitRgba(frame.texture, frameScale, frameOffset, size);
                var iconBytes = BlitRgba(iconTex, material.mainTextureScale, material.mainTextureOffset, size);
                var composed = NativeShopArtMath.ComposeMedallionIcon(frameBytes, iconBytes, size, rendererName != "BaseIcon");
                if (composed != null)
                {
                    var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                    texture.LoadRawTextureData(composed);
                    texture.Apply(false, true);
                    texture.name = iconTex.name + "_" + rendererName + "_SoloStoneTabIcon";
                    sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / native.bounds.size.x);
                }
            }
        }
        else if (asset.StartsWith("sprite:", StringComparison.Ordinal))
        {
            var source = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s.name == asset.Substring(7));
            if (source != null && native.bounds.size.x > 0)
                sprite = Sprite.Create(source.texture, source.rect, new Vector2(0.5f, 0.5f), source.rect.width / native.bounds.size.x);
        }
        else if (asset.StartsWith("tex:", StringComparison.Ordinal))
        {
            // tex:<name> or tex:<name>@x,y,w,h with a normalized sub-rect of a texture sheet.
            string[] parts = asset.Substring(4).Split('@');
            var texture = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t.name == parts[0]);
            var box = parts.Length == 2 ? parts[1].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
                : new[] { 0f, 0f, 1f, 1f };
            if (texture != null && native.bounds.size.x > 0 && box.Length == 4)
            {
                // Round like the native tab icons: the texture's own corners (e.g. the hub Store coin's white backing) are cut.
                var round = RoundCopy(texture, box);
                sprite = Sprite.Create(round, new Rect(0, 0, round.width, round.height), new Vector2(0.5f, 0.5f), round.width / native.bounds.size.x);
            }
        }
        if (sprite == null) { missing.Add(key); log?.Invoke("[NativeShop] tab icon asset not loaded: " + asset); return null; }
        resolved[key] = sprite;
        return sprite;
    }
}
