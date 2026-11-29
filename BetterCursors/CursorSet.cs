using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using EFT.UI;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BetterCursors
{
    internal sealed class BuiltCursor
    {
        public Texture2D Texture;
        public Vector2 HotSpot;
    }

    // A point given as a fraction of the image, from the top left.
    internal struct Spot
    {
        public float X, Y;

        public Spot(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    internal static class CursorSet
    {
        private const string HotSpotFile = "hotspots.txt";
        private const string ExportFolder = "Game Export";

        private const float GameArrowHeight = 43f;

        internal static readonly Dictionary<ECursorType, string> FileNames = new Dictionary<ECursorType, string>
        {
            { ECursorType.Idle, "idle" },
            { ECursorType.Hover, "hover" },
            { ECursorType.Hand, "hand" },
            { ECursorType.SetPin, "set_pin" },
            { ECursorType.SetLock, "set_lock" },
            { ECursorType.StretchHorizontal, "stretch_horizontal" },
            { ECursorType.StretchVertical, "stretch_vertical" },
            { ECursorType.StretchCorner, "stretch_corner" },
            { ECursorType.StretchCorner2, "stretch_corner_2" }
        };

        private static readonly Dictionary<ECursorType, BuiltCursor> Cache = new Dictionary<ECursorType, BuiltCursor>();
        private static readonly List<Texture2D> Retired = new List<Texture2D>();
        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static Dictionary<string, Spot> _hotSpots;
        private static string _cacheKey;

        // Rgba32 arrays are copied straight into the game's Color32 arrays, so both must be 4 bytes
        public static void CheckLayout()
        {
            if (Unsafe.SizeOf<Color32>() != 4 || Unsafe.SizeOf<Rgba32>() != 4)
                throw new InvalidOperationException($"Color32 is {Unsafe.SizeOf<Color32>()} bytes, expected 4.");
        }

        public static void Invalidate()
        {
            foreach (var built in Cache.Values)
            {
                if (built != null)
                    Retired.Add(built.Texture);
            }

            Cache.Clear();
            _hotSpots = null;
            _cacheKey = null;
        }

        public static void DestroyRetired()
        {
            foreach (var texture in Retired)
            {
                if (texture != null)
                    Object.Destroy(texture);
            }

            Retired.Clear();
        }

        public static BuiltCursor Get(ECursorType type, CursorSwitcher.CursorData game)
        {
            bool handHover = type == ECursorType.Hover && Plugin.Hover.Value == HoverStyle.Hand;
            var tint = type == ECursorType.Hover && !handHover ? Plugin.HoverTint : Plugin.Tint;
            var key = Plugin.Set.Value + "|" + Plugin.Size.Value + "|" + Plugin.Hover.Value + "|"
                      + Hex(Plugin.Tint) + Hex(Plugin.HoverTint);
            if (_cacheKey != key)
            {
                Invalidate();
                _cacheKey = key;
            }

            if (Cache.TryGetValue(type, out var built))
            {
                // null means "use the game's"; a texture Unity has destroyed gets built again
                if (built == null || (bool)built.Texture)
                    return built;
                Cache.Remove(type);
                Plugin.Log.LogWarning($"The {type} cursor's texture was unloaded by the game, building it again.");
            }

            var shape = type == ECursorType.Hover ? handHover ? ECursorType.Hand : ECursorType.Idle : type;
            var source = game;
            var cursors = CursorSwitcher._cursors;
            if (shape != type && cursors != null && cursors.TryGetValue(shape, out var other) && other != null)
                source = other;

            try
            {
                built = Plugin.Set.Value == Plugin.Game ? FromGame(source, tint) : FromSet(shape, tint) ?? FromGame(source, tint);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Could not build the {type} cursor from {Plugin.Set.Value}, using the game's: {e}");
                built = null;
            }

            if (built != null || source?.Texture != null)
                Cache[type] = built;
            if (built != null)
                LogOnce("built " + type, $"Built the {type} cursor from {Plugin.Set.Value}: {built.Texture.width}x{built.Texture.height}, "
                                         + $"hot spot {built.HotSpot.x},{built.HotSpot.y}.");
            return built;
        }

        private static BuiltCursor FromSet(ECursorType type, Rgba32 tint)
        {
            if (!FileNames.TryGetValue(type, out var name))
                return null;

            var folder = Path.Combine(Plugin.CursorsFolder, Plugin.Set.Value);
            var path = Path.Combine(folder, name + ".png");

            if (!File.Exists(path) && (type == ECursorType.SetPin || type == ECursorType.SetLock))
            {
                name = FileNames[ECursorType.Idle];
                path = Path.Combine(folder, name + ".png");
            }

            if (!File.Exists(path))
                return null;

            var pixels = Png.Decode(File.ReadAllBytes(path), out int w, out int h, out string error);
            if (pixels == null)
            {
                Plugin.Log.LogWarning($"{path} can't be used as a cursor: {error}. Save it as a normal PNG.");
                return null;
            }

            float scale = Plugin.Size.Value / (float)Math.Max(w, h);
            return Build(name, pixels, w, h, scale, HotSpotFraction(folder, name, type), tint);
        }

        private static BuiltCursor FromGame(CursorSwitcher.CursorData game, Rgba32 tint)
        {
            var source = game?.Texture;
            if (source == null)
                return null;

            int w = source.width, h = source.height;
            var pixels = ReadPixels(source, w, h);
            var hot = game.HotSpot;
            LogOnce("game " + source.name, $"Game cursor {source.name}: {w}x{h}, hot spot {hot.x},{hot.y}, readable {source.isReadable}.");
            float scale = Plugin.Size.Value / GameArrowHeight;
            return Build(source.name, pixels, w, h, scale, new Spot(hot.x / w, hot.y / h), tint);
        }

        private static BuiltCursor Build(string name, Rgba32[] pixels, int w, int h, float scale, Spot hotSpot, Rgba32 tint)
        {
            Multiply(pixels, tint);

            int dw = Math.Max(1, (int)Math.Round(w * scale));
            int dh = Math.Max(1, (int)Math.Round(h * scale));
            var texture = ToTexture(dw == w && dh == h ? pixels : Resampler.Resize(pixels, w, h, dw, dh), dw, dh);
            texture.name = "BetterCursors_" + name;
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            // the mod's own references don't keep it alive on IL2CPP, so stop scene changes unloading it
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;

            Vector2 spot = default;
            spot.x = Math.Clamp((float)Math.Round(hotSpot.X * dw), 0, dw - 1);
            spot.y = Math.Clamp((float)Math.Round(hotSpot.Y * dh), 0, dh - 1);
            return new BuiltCursor { Texture = texture, HotSpot = spot };
        }

        private static Texture2D ToTexture(Rgba32[] pixels, int w, int h)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var colours = new Il2CppStructArray<Color32>(pixels.Length);
            MemoryMarshal.Cast<Rgba32, Color32>(pixels).CopyTo(colours.AsSpan());
            texture.SetPixels32(colours);
            texture.Apply(false, false);
            return texture;
        }

        private static Rgba32[] FromColours(Il2CppStructArray<Color32> colours)
        {
            var pixels = new Rgba32[colours.Length];
            MemoryMarshal.Cast<Color32, Rgba32>(colours.AsSpan()).CopyTo(pixels);
            return pixels;
        }

        private static void Multiply(Rgba32[] pixels, Rgba32 c)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                pixels[i] = new Rgba32((byte)(p.R * c.R / 255), (byte)(p.G * c.G / 255), (byte)(p.B * c.B / 255), p.A);
            }
        }

        private static Spot HotSpotFraction(string folder, string name, ECursorType type)
        {
            if (_hotSpots == null)
                _hotSpots = ReadHotSpots(Path.Combine(folder, HotSpotFile));
            if (_hotSpots.TryGetValue(name, out var spot))
                return spot;

            switch (type)
            {
                case ECursorType.StretchHorizontal:
                case ECursorType.StretchVertical:
                case ECursorType.StretchCorner:
                case ECursorType.StretchCorner2:
                    return new Spot(0.5f, 0.5f);
                case ECursorType.Hand:
                    return new Spot(0.45f, 0.1f);
                default:
                    return new Spot(0f, 0f);
            }
        }

        private static Dictionary<string, Spot> ReadHotSpots(string path)
        {
            var spots = new Dictionary<string, Spot>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path))
                return spots;

            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;

                var parts = line.Split('=');
                var xy = parts.Length == 2 ? parts[1].Split(',') : null;
                if (xy == null || xy.Length != 2
                    || !float.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                    || !float.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                {
                    Plugin.Log.LogWarning($"Skipping line \"{line}\" in {path}, expected name = x, y.");
                    continue;
                }

                spots[parts[0].Trim()] = new Spot(Math.Clamp(x, 0f, 1f), Math.Clamp(y, 0f, 1f));
            }

            return spots;
        }

        private static Rgba32[] ReadPixels(Texture2D source, int w, int h)
        {
            if (source.isReadable)
                return FromColours(source.GetPixels32());

            // game textures aren't readable
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var previous = RenderTexture.active;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                copy.Apply(false, false);
                return FromColours(copy.GetPixels32());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(copy);
            }
        }

        public static void ExportGame()
        {
            var cursors = CursorSwitcher._cursors;
            if (cursors == null)
            {
                Plugin.Log.LogWarning("The game's cursors aren't loaded yet, try again from the main menu.");
                return;
            }

            var folder = Path.Combine(Plugin.CursorsFolder, ExportFolder);
            Directory.CreateDirectory(folder);
            var lines = new List<string> { "# Where each cursor clicks, as a fraction of the image width and height from the top left." };
            int saved = 0;
            foreach (var pair in FileNames)
            {
                if (pair.Key == ECursorType.Hover || !cursors.TryGetValue(pair.Key, out var data) || data?.Texture == null)
                    continue;

                var source = data.Texture;
                int w = source.width, h = source.height;
                File.WriteAllBytes(Path.Combine(folder, pair.Value + ".png"), Png.Encode(ReadPixels(source, w, h), w, h));

                var hot = data.HotSpot;
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} = {1:0.####}, {2:0.####}", pair.Value, hot.x / w, hot.y / h));
                saved++;
            }

            File.WriteAllLines(Path.Combine(folder, HotSpotFile), lines);
            Plugin.Log.LogInfo($"Saved {saved} game cursors to {folder}.");
        }

        internal static string Hex(Rgba32 c)
        {
            return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        internal static void LogOnce(string key, string message)
        {
            if (Logged.Add(key))
                Plugin.Log.LogInfo(message);
        }
    }
}
