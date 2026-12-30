using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace BetterCursors
{
    // The colour setting in F12: a swatch, a hex box and sliders.
    internal static class ColourField
    {
        private static readonly Dictionary<ConfigEntryBase, string> Typed = new Dictionary<ConfigEntryBase, string>();
        private static readonly HashSet<ConfigEntryBase> Closed = new HashSet<ConfigEntryBase>();
        private static GUIStyle _swatch;

        private static GUIStyle Swatch
        {
            get
            {
                if (_swatch == null)
                {
                    _swatch = new GUIStyle();
                    _swatch.normal.background = Texture2D.whiteTexture;
                    _swatch.hover.background = Texture2D.whiteTexture;
                    _swatch.active.background = Texture2D.whiteTexture;
                    _swatch.margin = new RectOffset(4, 4, 3, 3);
                }

                return _swatch;
            }
        }

        public static void Draw(ConfigEntryBase entryBase)
        {
            var entry = (ColourEntry)entryBase;
            Color colour = Plugin.ReadColour(entry);

            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();

            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = Rgb(colour.r, colour.g, colour.b);
            if (GUILayout.Button(GUIContent.none, Swatch, GUILayout.Width(70), GUILayout.Height(18)))
            {
                if (!Closed.Remove(entry))
                    Closed.Add(entry);
            }
            GUI.backgroundColor = previous;

            if (Typed.TryGetValue(entry, out string typing) && Parse(typing, out Color typed) && !Same(typed, colour))
            {
                Typed.Remove(entry);
                typing = null;
            }

            string shown = typing ?? Plugin.ToHex(colour);
            string edited = GUILayout.TextField(shown, 9, GUILayout.Width(80));
            if (edited != shown)
            {
                Typed[entry] = edited;
                if (Parse(edited, out Color parsed))
                    Plugin.WriteColour(entry, parsed);
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!Closed.Contains(entry))
            {
                float r = Slider("R", colour.r);
                float g = Slider("G", colour.g);
                float b = Slider("B", colour.b);
                if (r != colour.r || g != colour.g || b != colour.b)
                {
                    Typed.Remove(entry);
                    Plugin.WriteColour(entry, Rgb(r, g, b));
                }
            }

            GUILayout.EndVertical();
        }

        // field by field: on 5.0 Color's constructor is a call into the game
        internal static Color Rgb(float r, float g, float b)
        {
            Color colour = default;
            colour.r = r;
            colour.g = g;
            colour.b = b;
            colour.a = 1f;
            return colour;
        }

        private static float Slider(string name, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(16));
            float result = GUILayout.HorizontalSlider(value, 0f, 1f, GUILayout.ExpandWidth(true));
            GUILayout.Label(Mathf.RoundToInt(result * 255f).ToString(), GUILayout.Width(30));
            GUILayout.EndHorizontal();
            return result;
        }

        private static bool Parse(string text, out Color colour)
        {
            colour = default;
            if (string.IsNullOrEmpty(text))
                return false;

            text = text.Trim();
            if (!text.StartsWith("#"))
                text = "#" + text;
            if (text.Length != 7 || !Plugin.TryParseHex(text, out colour))
                return false;

            colour.a = 1f;
            return true;
        }

        private static bool Same(Color a, Color b)
        {
            return Mathf.RoundToInt(a.r * 255f) == Mathf.RoundToInt(b.r * 255f)
                   && Mathf.RoundToInt(a.g * 255f) == Mathf.RoundToInt(b.g * 255f)
                   && Mathf.RoundToInt(a.b * 255f) == Mathf.RoundToInt(b.b * 255f);
        }
    }
}
