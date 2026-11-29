using System;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace BetterCursors
{
    internal static class CursorPatches
    {
        private static ECursorType _before;
        private static bool _started;
        private static bool _shown;

        // On SPT 5.0 the game's native code has SetCursor(CursorData) built into SetCursor(ECursorType),
        // so nothing calls SetCursor(CursorData) any more. The enum version is the one the game calls.
        // The game sets its own cursor first and this puts ours on top in the same frame.
        public static void Apply(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(CursorSwitcher), nameof(CursorSwitcher.SetCursor), new[] { typeof(ECursorType) })
                         ?? throw new MissingMethodException("CursorSwitcher.SetCursor(ECursorType)");
            harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(CursorPatches), nameof(SetCursorPrefix)),
                postfix: new HarmonyMethod(typeof(CursorPatches), nameof(SetCursorPostfix)));
        }

        private static void SetCursorPrefix()
        {
            _before = CursorSwitcher._currentCursor;
        }

        private static void SetCursorPostfix(ECursorType type)
        {
            if (!_started)
            {
                // the game's cursors are loaded by now. Export set in the config file runs here,
                // since SettingChanged doesn't fire for values read at startup
                _started = true;
                if (Plugin.Export.Value)
                {
                    Plugin.Export.Value = false;
                    CursorSet.ExportGame();
                }
            }

            if (Plugin.Set.Value == Plugin.Off)
                return;

            // the game only sets a cursor when it changes, so neither do we, once ours is showing
            var current = CursorSwitcher._currentCursor;
            if (current == _before && _shown)
                return;

            CursorSet.LogOnce("hook", $"Cursor hook fired: asked for {type}, now showing {current}.");
            _shown = ShowOurs(current) || _shown;
        }

        // Shows the cursor for the current settings: ours, or the game's own when the set is Off.
        public static void Reapply()
        {
            var cursors = CursorSwitcher._cursors;
            if (cursors == null)
                return;

            var current = CursorSwitcher._currentCursor;
            if (Plugin.Set.Value != Plugin.Off && ShowOurs(current))
                return;

            if (cursors.TryGetValue(current, out var game) && game?.Texture != null)
                Cursor.SetCursor(game.Texture, game.HotSpot, CursorMode.Auto);
        }

        private static bool ShowOurs(ECursorType type)
        {
            var cursors = CursorSwitcher._cursors;
            if (type == ECursorType.Invisible || cursors == null || !cursors.TryGetValue(type, out var game) || game == null)
                return false;

            var built = CursorSet.Get(type, game);
            if (built == null)
                return false;

            var mode = Plugin.Mode.Value == DrawMode.Software ? CursorMode.ForceSoftware : CursorMode.Auto;
            Cursor.SetCursor(built.Texture, built.HotSpot, mode);
            return true;
        }
    }
}
