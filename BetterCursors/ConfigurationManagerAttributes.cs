using System;
using BepInEx.Configuration;

namespace BetterCursors
{
    // Read by name by the BepInEx Configuration Manager (F12).
    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;
        public bool? IsAdvanced;
        public Action<ConfigEntryBase> CustomDrawer;
    }
}
