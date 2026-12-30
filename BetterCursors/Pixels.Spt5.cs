using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterCursors
{
    // Pixels in and out of the game's textures and PNG files. SPT 5.0's game can't load or save PNGs for mods, so Png does it.
    internal static class Pixels
    {
        // Rgba32 arrays are copied straight into the game's Color32 arrays, so both must be 4 bytes
        public static void CheckLayout()
        {
            if (Unsafe.SizeOf<Color32>() != 4 || Unsafe.SizeOf<Rgba32>() != 4)
                throw new InvalidOperationException($"Color32 is {Unsafe.SizeOf<Color32>()} bytes, expected 4.");
        }

        public static void Set(Texture2D texture, Rgba32[] pixels)
        {
            var colours = new Il2CppStructArray<Color32>(pixels.Length);
            MemoryMarshal.Cast<Rgba32, Color32>(pixels).CopyTo(colours.AsSpan());
            texture.SetPixels32(colours);
        }

        public static Rgba32[] Get(Texture2D texture)
        {
            Il2CppStructArray<Color32> colours = texture.GetPixels32();
            var pixels = new Rgba32[colours.Length];
            MemoryMarshal.Cast<Color32, Rgba32>(colours.AsSpan()).CopyTo(pixels);
            return pixels;
        }

        // null, with the reason in error, when the file can't be used
        public static Rgba32[] Load(string path, out int width, out int height, out string error)
        {
            return Png.Decode(File.ReadAllBytes(path), out width, out height, out error);
        }

        public static byte[] ToPng(Rgba32[] pixels, int width, int height)
        {
            return Png.Encode(pixels, width, height);
        }
    }
}
