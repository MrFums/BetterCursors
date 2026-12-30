global using ColourEntry = BepInEx.Configuration.ConfigEntry<string>;

using System;
using System.Globalization;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace BetterCursors
{
    // SPT 5.0: BepInEx 6. Its config can't store colours, so they're saved as hex codes, with the same
    // sliders in F12 as on 4.1 (ColourField.cs).
    [BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log;

        public override void Load()
        {
            Log = base.Log;
            Setup(typeof(Plugin).Assembly.Location);
        }

        private ConfigEntry<string> BindColour(string key, string fallback, string description, int order, Action<Rgba32> store)
        {
            var entry = Config.Bind("2. Colour", key, fallback,
                new ConfigDescription(description + " Use the sliders (click the colour to hide them), or type a hex code such as #4DA3FF.",
                    null,
                    new ConfigurationManagerAttributes { Order = order, CustomDrawer = ColourField.Draw }));
            var defaultColour = ParseHex(fallback, default, null);

            // registered before the cache is rebuilt in Changed(), so the new colour is in place first
            void Read() => store(ParseHex(entry.Value, defaultColour, key));
            entry.SettingChanged += (_, _) => Read();
            Read();
            return entry;
        }

        internal static Color ReadColour(ConfigEntry<string> entry)
        {
            var c = ParseHex(entry.Value, ParseHex((string)entry.DefaultValue, default, null), null);
            return ColourField.Rgb(c.R / 255f, c.G / 255f, c.B / 255f);
        }

        internal static void WriteColour(ConfigEntry<string> entry, Color colour) => entry.Value = ToHex(colour);

        // ColorUtility is an engine call that may be missing on 5.0
        internal static string ToHex(Color colour) => $"#{ToByte(colour.r):X2}{ToByte(colour.g):X2}{ToByte(colour.b):X2}";

        internal static bool TryParseHex(string text, out Color colour)
        {
            colour = default;
            if (!uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
                return false;

            colour = ColourField.Rgb((value >> 16) / 255f, ((value >> 8) & 255) / 255f, (value & 255) / 255f);
            return true;
        }

        private static byte ToByte(float value) => (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);

        // #RRGGBB, or #RRGGBBAA with the alpha ignored (the form 1.x saved), the # optional.
        // Anything else falls back to the default colour.
        internal static Rgba32 ParseHex(string text, Rgba32 fallback, string key)
        {
            string hex = (text ?? "").Trim().TrimStart('#');
            if ((hex.Length == 6 || hex.Length == 8)
                && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                if (hex.Length == 8)
                    value >>= 8;
                return new Rgba32((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
            }

            if (key != null)
                Log.LogWarning($"\"{text}\" isn't a colour for {key}, using the default. Use hex like #4DA3FF.");
            return fallback;
        }
    }
}
