using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The BepInEx 6 entry point. BasePlugin is not a MonoBehaviour, so nothing here receives Update
    /// or OnGUI; ClassicMapsHost does and forwards them to whoever registered with OnUpdate / OnGui.
    /// </summary>
    [BepInDependency(HeadlessGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInPlugin(BuildInfo.Guid, "ClassicMaps", BuildInfo.Version)]
    public class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log;
        internal static string PluginDir;
        internal static ConfigFile Cfg;

        const string HeadlessGuid = "com.fika.headless";
        internal static bool Headless;

        static ConfigEntry<bool> VerboseLogging;
        internal static ConfigEntry<bool> SpatialRouting;
        internal static ConfigEntry<bool> WirePortals;
        internal static ConfigEntry<bool> CameraReport;
        internal static ConfigEntry<string> SkipModules;
        internal static ConfigEntry<bool> RepairLootClusters;
        internal static ConfigEntry<KeyCode> LabsToggleKey;
        internal static ConfigEntry<KeyCode> CullingToggleKey;

        static readonly List<Action> UpdateHandlers = new List<Action>();
        static readonly List<Action> GuiHandlers = new List<Action>();

        internal static bool IsVerbose => VerboseLogging.Value;

        /// <summary>What went as it should: written only with Verbose Logging on.</summary>
        internal static void Verbose(string text)
        {
            if (IsVerbose) Log.LogInfo(text);
        }

        internal static void OnUpdate(Action handler) => UpdateHandlers.Add(handler);
        internal static void OnGui(Action handler) => GuiHandlers.Add(handler);

        public override void Load()
        {
            Log = base.Log;
            Headless = IL2CPPChainloader.Instance.Plugins.ContainsKey(HeadlessGuid);
            Cfg = Config;
            PluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            BindConfig();
            if (Headless) Verbose("[CM] headless host: map UI, hotkeys, culling stand-down and shader rebinding are off; map data and bot logic stay on");

            Safe(nameof(ClientMaps), () => ClientMaps.Install(Config));
            Safe(nameof(ConfigReload), () => ConfigReload.Install(Config));
            Safe(nameof(Installers), Installers.Run);

            // Names every patch whose target did not bind, in one line. An unbound patch is the most
            // likely way an il2cpp port fails quietly.
            Safe("ModulePatch.Summarise", () => ModulePatch.Summarise("ClassicMaps"));

            AddComponent<ClassicMapsHost>();
            Log.LogInfo($"[CM] ClassicMaps {BuildInfo.Version} loaded; prompt={ClientMaps.Prompt}; {ClientMaps.Summary()}");
        }

        internal static void Tick()
        {
            foreach (var handler in UpdateHandlers) Guard(handler, "Update");
        }

        internal static void DrawGui()
        {
            foreach (var handler in GuiHandlers) Guard(handler, "OnGUI");
        }

        static void Guard(Action handler, string what)
        {
            try { handler(); }
            catch (Exception e) { Log.LogError($"[CM] {what} handler {handler.Method.DeclaringType?.Name}.{handler.Method.Name} threw: {e}"); }
        }

        void BindConfig()
        {
            // Off is the broken setting, not the safe one: with an empty table there is no propagation
            // at all, since every occluder except Fast reads baked routes only.
            SpatialRouting = Config.Bind("Factory", "SpatialRouting", true, Shown(
                "Use the classic Factory's real routing table, so sound carries between rooms through the openings that "
                + "connect them. Off falls back to an empty table: no room-to-room routing anywhere on the map.", 10));

            WirePortals = Config.Bind("Factory", "WirePortals", true, Shown(
                "Repair the audio portals in the classic sound scene that connect no rooms. Without this, sound does not "
                + "carry through the openings they sit in, and a door whose portal is unwired throws inside its own "
                + "opening animation.", 5));

            RepairLootClusters = Config.Bind("Factory", "RepairLootClusters", true, Shown(
                "Give the classic Factory's loot clusters the connection group and Bot Zone the scene never recorded. "
                + "Without this every bot stands on the nearest cover point for the whole raid.", 26));

            // A plain KeyCode, not KeyboardShortcut: on 5.0 that type ships in ConfigurationManager, which is optional.
            LabsToggleKey = Config.Bind("Labs", "ToggleKey", KeyCode.F10, Shown(
                "In a raid on classic Factory, Interchange, Labs or Lighthouse: switch between the classic and the shipped map in "
                + "place, for A/B screenshots from the same spot. Local only, so use it alone; the map choice decides what each "
                + "raid starts as.", 0));

            CullingToggleKey = Config.Bind("Diagnostics", "CullingToggleKey", KeyCode.None, Hidden(
                "In a classic raid on a map whose 5.0 visibility bake is stood down (Lighthouse): switch 5.0's Perfect "
                + "Culling back on and off in place, to compare the view and the frame rate. Local only."));

            SkipModules = Config.Bind("Diagnostics", "SkipModules", "", Hidden(
                "Comma-separated module names (as the log's install lines name them) NOT to install at game start, "
                + "so a fault can be bisected without a rebuild. Empty = everything installs."));

            VerboseLogging = Config.Bind("Debug", "Verbose Logging", false, Shown(
                "Writes detailed diagnostics to the BepInEx log.", 0));

            CameraReport = Config.Bind("Diagnostics", "CameraReport", false, Hidden(
                "Once per Factory raid, log what the render camera and its effects prefab carry."));
        }

        // Hidden from the F12 menu but still bound, so the instrument stays there for a bug report.
        static ConfigDescription Hidden(string text) =>
            new ConfigDescription(text, null, new ConfigurationManagerAttributes { Browsable = false });

        // ConfigurationManager sorts by Order DESCENDING, then alphabetically.
        static ConfigDescription Shown(string text, int order) =>
            new ConfigDescription(text, null, new ConfigurationManagerAttributes { Order = order });

        static bool Skipped(string name)
        {
            var list = SkipModules?.Value;
            if (string.IsNullOrWhiteSpace(list)) return false;
            foreach (var item in list.Split(','))
                if (string.Equals(item.Trim(), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // One module's install must not take out the others.
        internal static void Safe(string name, Action install)
        {
            if (Skipped(name)) { Log.LogWarning($"[CM] {name} NOT installed: listed in Diagnostics.SkipModules"); return; }
            try { install(); }
            catch (Exception e) { Log.LogError($"[CM] {name} install failed, continuing without it: {e}"); }
        }
    }

    /// <summary>The Unity callbacks BasePlugin cannot receive. Nothing but forwarding belongs here.</summary>
    public class ClassicMapsHost : MonoBehaviour
    {
        // il2cpp constructs injected components from native code through this constructor.
        public ClassicMapsHost(IntPtr handle) : base(handle) { }

        private void Update() => Plugin.Tick();

        private void OnGUI() => Plugin.DrawGui();
    }
}
