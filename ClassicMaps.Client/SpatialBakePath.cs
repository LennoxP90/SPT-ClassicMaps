using System.Collections.Generic;
using Audio.SpatialSystem.Data;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Points a location's spatial audio table at one of ours. EFT 1.2.0.47888 inlined SpatialAudioDataLoader's
    /// constructor and LoadDataAsync into SpatialAudioSystem.Initialize's state machine, so a patch on either never runs;
    /// the constructor builds _fullPath as Path.Combine(dir, info.relativeBakeDataPath), which returns an absolute second
    /// argument unchanged, so the redirect is made on the location info from a prefix on Initialize.
    ///
    /// The info is a shared asset, so each owner remembers what it changed and puts it back at the next Initialize:
    /// a shipped raid after a classic one reads the shipped table, and two owners never undo each other's change.
    /// </summary>
    internal sealed class SpatialBakePath
    {
        private readonly List<(SpatialAudioLocationInfo Info, string Original)> _changed =
            new List<(SpatialAudioLocationInfo, string)>();

        internal void Restore()
        {
            foreach (var (info, original) in _changed)
                if (info != null)
                    info.relativeBakeDataPath = original;
            _changed.Clear();
        }

        /// <summary>The path the loader would read, then that location's table pointed at <paramref name="path"/>.</summary>
        internal string Point(SpatialAudioLocationInfo info, string path)
        {
            var was = info.relativeBakeDataPath;
            _changed.Add((info, was));
            info.relativeBakeDataPath = path;
            return was;
        }
    }
}
