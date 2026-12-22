using System;
using System.IO;
using BepInEx.Configuration;

namespace ClassicMaps.Client
{
    /// <summary>
    /// BepInEx reads the cfg once at start; this watches the file so an edit between raids applies
    /// without a relaunch. Every value is read through ConfigEntry.Value at the point of use, and one
    /// cached value undoes that.
    /// </summary>
    internal static class ConfigReload
    {
        static ConfigFile _config;
        static FileSystemWatcher _watcher;
        static volatile bool _dirty;

        internal static void Install(ConfigFile config)
        {
            _config = config;
            var path = config.ConfigFilePath;
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            // The watcher fires on a thread-pool thread; the reload waits for the main thread.
            _watcher.Changed += (_, __) => _dirty = true;
            Plugin.OnUpdate(Tick);
        }

        static void Tick()
        {
            if (!_dirty) return;
            _dirty = false;
            try
            {
                _config.Reload();
                Plugin.Log.LogInfo("[CM] config reloaded");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CM] config reload failed: {e.Message}");
            }
        }
    }
}
