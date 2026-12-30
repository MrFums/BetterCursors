using System.IO;
using UnityEngine;

namespace BetterCursors
{
    // Pixels in and out of the game's textures and PNG files. On SPT 4.1 Unity reads and writes the PNGs.
    internal static class Pixels
    {
        // only SPT 5.0 copies the arrays as raw bytes
        public static void CheckLayout()
        {
        }

        public static void Set(Texture2D texture, Rgba32[] pixels)
        {
            var colours = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
                colours[i] = new Color32(pixels[i].R, pixels[i].G, pixels[i].B, pixels[i].A);
            texture.SetPixels32(colours);
        }

        public static Rgba32[] Get(Texture2D texture)
        {
            var colours = texture.GetPixels32();
            var pixels = new Rgba32[colours.Length];
            for (int i = 0; i < colours.Length; i++)
                pixels[i] = new Rgba32(colours[i].r, colours[i].g, colours[i].b, colours[i].a);
            return pixels;
        }

        // null, with the reason in error, when the file can't be used
        public static Rgba32[] Load(string path, out int width, out int height, out string error)
        {
            width = height = 0;
            error = null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path), false))
                {
                    error = "the game can't read it";
                    return null;
                }

                width = texture.width;
                height = texture.height;
                return Get(texture);
            }
            finally
            {
                Object.Destroy(texture);
            }
        }

        public static byte[] ToPng(Rgba32[] pixels, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                Set(texture, pixels);
                texture.Apply(false, false);
                return texture.EncodeToPNG();
            }
            finally
            {
                Object.Destroy(texture);
            }
        }
    }
}
