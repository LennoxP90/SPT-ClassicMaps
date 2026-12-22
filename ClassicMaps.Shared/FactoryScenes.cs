#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Which of the three presets a Factory raid loads. They cannot be told apart by ServerName:
    /// the base preset carries an empty one and the night culling child carries "factory4_day".
    /// Only the scene paths are reliable.
    /// </summary>
    public enum PresetKind
    {
        NotOurs,
        Day,
        Night,
        Base,
        Culling,
    }

    public static class FactoryScenes
    {
        // The trailing slashes are load-bearing: without them every Factory_Rework path also
        // matches ClassicPrefix.
        public const string ClassicPrefix = "Assets/Content/Locations/Factory/";
        public const string CurrentPrefix = "Assets/Content/Locations/Factory_Rework/";

        public const string ClassicSoundScene = "Factory_Sound";

        /// <summary>
        /// EFT 1.3.5's own rebuild of the classic Factory, shipped for its Halloween event (factory_event_preset): the same
        /// building (1,144 of the 2019 scenes' 1,147 mesh names, 1,038 at the same place) plus event dressing, lit and set up
        /// for RenderStack. The 2019 scenes draw unlit on 1.3.5, so classic loads these and hides the dressing.
        /// </summary>
        public const string EventPrefix = "Assets/Content/Locations/Factory_event/";
        public const string EventSoundScene = "Factory_Event_Sound";

        static readonly string[] EventBase =
        {
            EventPrefix + "Factory_Event.unity",
            EventPrefix + "Factory_Event_Scripts.unity",
            EventPrefix + "Factory_Event_AI.unity",
            EventPrefix + "Factory_Event_DesignStuff.unity",
            EventPrefix + "Factory_Event_new.unity",
            EventPrefix + "Factory_Event_Sound.unity",
        };

        // The event ships one lighting scene; night raids use it too until night has its own answer.
        static readonly string[] EventDay = { EventPrefix + "Factory_Event_Day.unity", EventPrefix + "Factory_Event_Day_Location.unity" };
        static readonly string[] EventCulling = { EventPrefix + "Factory_Event_Culling.unity" };

        public static readonly IReadOnlyList<string> ServerNames = new[] { "factory4_day", "factory4_night" };

        static readonly string[] ClassicBase =
        {
            ClassicPrefix + "Factory.unity",
            ClassicPrefix + "Factory_Scripts.unity",
            ClassicPrefix + "Factory_AI.unity",
            ClassicPrefix + "Factory_DesignStuff.unity",
            ClassicPrefix + "Factory_new.unity",
            ClassicPrefix + "Factory_Sound.unity",
        };

        static readonly string[] ClassicDay = { ClassicPrefix + "Factory_Day.unity" };
        static readonly string[] ClassicNight = { ClassicPrefix + "Factory_Night.unity" };
        static readonly string[] None = new string[0];

        /// <summary>
        /// Any loaded scene belonging to either Factory, by scene name. StartsWith rather than
        /// Contains: custom_factoryStorageZone, Custom_ChemicalFactory and
        /// Custom_Construction_Factory all mention the word without being this map.
        /// </summary>
        public static bool IsFactoryScene(string? sceneName)
            => sceneName != null && sceneName.StartsWith("Factory", StringComparison.Ordinal);

        public static bool IsClassicPath(string? path)
            => path != null && (path.StartsWith(ClassicPrefix, StringComparison.Ordinal) || path.StartsWith(EventPrefix, StringComparison.Ordinal));

        public static bool IsCurrentPath(string? path)
            => path != null && path.StartsWith(CurrentPrefix, StringComparison.Ordinal);

        public static PresetKind Classify(IReadOnlyList<string?> paths)
        {
            if (paths == null || paths.Count == 0) return PresetKind.NotOurs;
            var ours = paths.Where(IsCurrentPath).ToList();
            if (ours.Count == 0) return PresetKind.NotOurs;

            // Culling before Day and Night: the children are Factory_Rework_Day_Culling and
            // Factory_Rework_Night_Culling, so a Day test would claim them.
            if (ours.Any(p => p!.Contains("_Culling."))) return PresetKind.Culling;
            if (ours.Any(p => p!.Contains("_Day_"))) return PresetKind.Day;
            if (ours.Any(p => p!.Contains("_Night_"))) return PresetKind.Night;
            return PresetKind.Base;
        }

        /// <summary>
        /// The shipped scene a classic preset keeps beside its classic scenes. EFT 1.3.5 renders through RenderStack,
        /// set up per location by the scripts scene's GraphicsSystem; the classic scenes predate it.
        /// </summary>
        public static string? KeptShippedFor(PresetKind kind) => null; // the event scenes carry their own RenderStack setup

        /// <summary>A kept shipped scripts scene, by scene name.</summary>
        public static bool IsKeptShippedScene(string? sceneName)
            => sceneName == "Factory_Rework_Day_Scripts" || sceneName == "Factory_Rework_Night_Scripts";

        public static IReadOnlyList<string> ClassicPathsFor(PresetKind kind) => kind switch
        {
            PresetKind.Day => EventDay,
            PresetKind.Night => EventDay,
            PresetKind.Base => EventBase,
            PresetKind.Culling => EventCulling,
            _ => None,
        };
    }
}
