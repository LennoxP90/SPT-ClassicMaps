#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Customs' scene preset and what classic loads instead: the scripts, design, AI and sound scenes stay, everything
    /// else (geometry, the expansion, lights, culling) gives way to the classic map's own scenes, loaded right after
    /// the scripts scene.
    /// </summary>
    public static class CustomsScenes
    {
        public const string ScriptsScene = "Assets/Content/Locations/Custom/custom_Scripts.unity";
        public const string ClassicScenePrefix = "customsclassic_";

        static readonly HashSet<string> Kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "custom_Scripts", "custom_DesignMain", "custom_AI", "Custom_Sound" };

        public static bool IsCustomsPreset(IEnumerable<string?> paths) => paths.Any(p => p == ScriptsScene);

        public static bool IsKept(string? path) => path != null && Kept.Contains(Path.GetFileNameWithoutExtension(path));

        public static bool IsClassicScene(string? sceneName)
            => sceneName != null && sceneName.StartsWith(ClassicScenePrefix, StringComparison.Ordinal);

        public static IReadOnlyList<string> ClassicPaths(IReadOnlyList<string?> shipped, IReadOnlyList<string> bundleScenes)
        {
            var result = new List<string>();
            foreach (var path in shipped)
            {
                if (!IsKept(path)) continue;
                result.Add(path!);
                if (path == ScriptsScene) result.AddRange(bundleScenes);
            }
            if (!result.Contains(ScriptsScene)) result.InsertRange(0, bundleScenes);
            return result;
        }
    }
}
