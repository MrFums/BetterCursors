using System;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace BetterCursors
{
    public enum DrawMode
    {
        Software,
        Hardware
    }

    public enum HoverStyle
    {
        Normal,
        Hand
    }

    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.fums.bettercursors";
        public const string Name = "Fums-BetterCursors";
        public const string Version = "2.0.0";

        internal const string Off = "Off";
        internal const string Game = "Game";

        internal static new ManualLogSource Log;
        internal static string CursorsFolder;

        internal static ConfigEntry<string> Set;
        internal static ConfigEntry<int> Size;
        internal static ConfigEntry<DrawMode> Mode;
        internal static ConfigEntry<HoverStyle> Hover;
        internal static ConfigEntry<string> Colour;
        internal static ConfigEntry<string> HoverColour;
        internal static ConfigEntry<bool> Export;

        internal static Rgba32 Tint;
        internal static Rgba32 HoverTint;

        public override void Load()
        {
            Log = base.Log;
            CursorsFolder = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? "", "cursors");

            var sets = Directory.Exists(CursorsFolder)
                ? Directory.GetDirectories(CursorsFolder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()
                : new string[0];
            var choices = new[] { Off, Game }.Concat(sets).ToArray();

            Set = Config.Bind("1. Cursor", "Cursor set", Off,
                new ConfigDescription("Which cursors to use. Off: leave the game's cursor alone (the default). "
                                      + "Game: the game's own cursors, drawn at the size below. "
                                      + "The rest are the folders in BepInEx/plugins/BetterCursors/cursors. "
                                      + "Add a folder of your own there and restart the game to see it here.",
                    new AcceptableValueList<string>(choices),
                    new ConfigurationManagerAttributes { Order = 100 }));
            Size = Config.Bind("1. Cursor", "Size (pixels)", 40,
                new ConfigDescription("How big the cursor is on screen, in pixels across its longest side. "
                                      + "The game's own arrow is drawn at about 41.",
                    new AcceptableValueRange<int>(16, 256),
                    new ConfigurationManagerAttributes { Order = 99 }));
            Mode = Config.Bind("1. Cursor", "Draw mode", DrawMode.Software,
                new ConfigDescription("Software: the game draws the cursor itself, at exactly the size above, "
                                      + "whatever the Windows pointer size is. "
                                      + "Hardware: Windows draws it, which follows the mouse a frame sooner, "
                                      + "but Windows may stretch it to its own pointer size and blur it.",
                    null,
                    new ConfigurationManagerAttributes { Order = 98 }));
            Hover = Config.Bind("2. Colour", "Hover style", HoverStyle.Normal,
                new ConfigDescription("What the cursor does over something you can click, such as an item or a button. "
                                      + "Normal: it keeps its shape and turns the hover colour. "
                                      + "Hand: it turns into the set's pointing hand, in the cursor's colour, like a Windows link cursor. "
                                      + "Hover colour isn't used with Hand.",
                    null,
                    new ConfigurationManagerAttributes { Order = 97 }));
            Colour = BindColour("Colour", "#FFFFFF",
                "The cursor's colour, for every cursor but hover. The light parts of the cursor take the colour "
                + "and dark outlines stay dark, so white leaves it as drawn.",
                96, c => Tint = c);
            HoverColour = BindColour("Hover colour", "#FFAA3C",
                "The cursor's colour when it's over something you can click, such as an item or a button. "
                + "Only used when Hover style is Normal.",
                95, c => HoverTint = c);
            Export = Config.Bind("3. Tools", "Export game cursors", false,
                new ConfigDescription("Tick to save the game's own cursors as PNG files into cursors/Game Export, "
                                      + "ready to edit or upscale. Set to true in the config file to export when the game starts. "
                                      + "Restart the game to pick the folder as a set. "
                                      + "Shown with the config manager's advanced settings.",
                    null,
                    new ConfigurationManagerAttributes { Order = 90, IsAdvanced = true }));

            var harmony = new Harmony(Guid);
            try
            {
                CursorSet.CheckLayout();
                CursorPatches.Apply(harmony);
            }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Log.LogError($"{Name} {Version} could not patch the game, the cursor is left alone: {e}");
                return;
            }

            Set.SettingChanged += (_, _) => Changed();
            Size.SettingChanged += (_, _) => Changed();
            Mode.SettingChanged += (_, _) => CursorPatches.Reapply();
            Hover.SettingChanged += (_, _) => Changed();
            Colour.SettingChanged += (_, _) => Changed();
            HoverColour.SettingChanged += (_, _) => Changed();
            Export.SettingChanged += (_, _) =>
            {
                if (!Export.Value)
                    return;
                Export.Value = false;
                CursorSet.ExportGame();
            };
            Log.LogInfo($"{Name} {Version} loaded, {sets.Length} cursor set(s) found.");
        }

        private ConfigEntry<string> BindColour(string key, string fallback, string description, int order, Action<Rgba32> store)
        {
            var entry = Config.Bind("2. Colour", key, fallback,
                new ConfigDescription(description + " Hex, like " + fallback + ".",
                    null,
                    new ConfigurationManagerAttributes { Order = order }));
            var defaultColour = ParseHex(fallback, default, null);

            // registered before the cache is rebuilt in Changed(), so the new colour is in place first
            void Read() => store(ParseHex(entry.Value, defaultColour, key));
            entry.SettingChanged += (_, _) => Read();
            Read();
            return entry;
        }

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

        private static void Changed()
        {
            CursorSet.Invalidate();
            CursorPatches.Reapply();
            CursorSet.DestroyRetired();
        }
    }
}
