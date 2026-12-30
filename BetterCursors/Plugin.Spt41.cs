global using ColourEntry = BepInEx.Configuration.ConfigEntry<UnityEngine.Color>;

using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace BetterCursors
{
    // SPT 4.1: BepInEx 5. Colours are stored as colours, with sliders in F12 (ColourField.cs).
    [BepInDependency("com.SPT.core", BepInDependency.DependencyFlags.HardDependency)]
    public partial class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Setup(Info.Location);
        }

        private ConfigEntry<Color> BindColour(string key, string fallback, string description, int order, Action<Rgba32> store)
        {
            ColorUtility.TryParseHtmlString(fallback, out Color defaultColour);
            var entry = Config.Bind("2. Colour", key, defaultColour,
                new ConfigDescription(description + " Use the sliders (click the colour to hide them), or type a hex code such as #4da3ff.",
                    null,
                    new ConfigurationManagerAttributes { Order = order, CustomDrawer = ColourField.Draw }));

            // registered before the cache is rebuilt in Changed(), so the new colour is in place first
            void Read()
            {
                Color32 c = entry.Value;
                store(new Rgba32(c.r, c.g, c.b, 255));
            }

            entry.SettingChanged += (_, _) => Read();
            Read();
            return entry;
        }

        internal static Color ReadColour(ConfigEntry<Color> entry) => entry.Value;

        internal static void WriteColour(ConfigEntry<Color> entry, Color colour) => entry.Value = colour;

        internal static string ToHex(Color colour) => "#" + ColorUtility.ToHtmlStringRGB(colour);

        internal static bool TryParseHex(string text, out Color colour) => ColorUtility.TryParseHtmlString(text, out colour);
    }
}
