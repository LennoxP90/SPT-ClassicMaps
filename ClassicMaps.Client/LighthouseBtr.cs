using System;
using System.Linq;
using ClassicMaps.Shared;
using Comfort.Common;
using EFT;

namespace ClassicMaps.Client
{
    /// <summary>
    /// 4.1 Lighthouse had no BTR. The game builds one when globals' LocationsWithBTR names the raid's
    /// location, checked as the GameWorld is created, so the list is set when the variant is chosen and
    /// put back for the shipped map. The shipped list is kept per settings object: a re-login loads
    /// fresh globals.
    /// </summary>
    internal static class LighthouseBtr
    {
        static IntPtr _settings;
        static string[] _shipped;

        internal static void Apply(bool classic)
        {
            if (!Singleton<GlobalConfiguration>.Instantiated) return;
            var settings = Singleton<GlobalConfiguration>.Instance.BTRSettings;
            if (settings == null) return;
            if (settings.Pointer != _settings)
            {
                _settings = settings.Pointer;
                _shipped = settings.LocationsWithBTR?.ToArray() ?? Array.Empty<string>();
            }
            settings.LocationsWithBTR = BtrPolicy.Locations(_shipped, LighthouseMap.LocationId, classic);
            Plugin.Log.LogInfo($"[CM][Lighthouse] BTR maps: {string.Join(", ", settings.LocationsWithBTR)}");
        }
    }
}
