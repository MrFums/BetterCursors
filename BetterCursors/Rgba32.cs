using System.Runtime.InteropServices;

namespace BetterCursors
{
    // Same byte layout as UnityEngine.Color32, so arrays can be copied across in one go.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rgba32
    {
        public byte R, G, B, A;

        public Rgba32(byte r, byte g, byte b, byte a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }
}
