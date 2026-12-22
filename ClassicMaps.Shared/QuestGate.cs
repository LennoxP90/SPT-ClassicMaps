#nullable enable
using System;
using System.Collections.Generic;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// What the mod does about quests whose objective sits on a trigger zone that exists only on the
    /// map SPT 5.0 ships.
    /// </summary>
    public static class QuestGateMode
    {
        public const string Warn = "warn";
        public const string Hide = "hide";
        public const string Off = "off";

        public static string Normalise(string? mode)
        {
            var trimmed = (mode ?? "").Trim().ToLowerInvariant();
            return trimmed == Hide || trimmed == Off ? trimmed : Warn;
        }

        public static bool Warns(string? mode) => Normalise(mode) != Off;
        public static bool Hides(string? mode) => Normalise(mode) == Hide;
    }

    /// <summary>
    /// A quest gate is per map: db/&lt;map&gt;/quest-gate.json. Factory's day and night share one, every
    /// other map is named by its location id.
    /// </summary>
    public static class QuestGateMaps
    {
        public const string Factory = "factory";

        public static string MapOf(string? mapOrLocationId)
        {
            var id = (mapOrLocationId ?? "").Trim().ToLowerInvariant();
            foreach (var factory in FactoryScenes.ServerNames)
                if (id == factory) return Factory;
            return id;
        }

        public static IReadOnlyList<string> LocationsOf(string map)
            => MapOf(map) == Factory ? FactoryScenes.ServerNames : new[] { MapOf(map) };
    }

    /// <summary>
    /// SPT's QuestStatusEnum, mirrored so this compiles under net472 with no server reference.
    /// QuestGatePolicyTests asserts every value against the real enum, so a renumber upstream fails
    /// the build rather than silently regrading every quest.
    /// </summary>
    public static class QuestStatusCode
    {
        public const int Locked = 0;
        public const int AvailableForStart = 1;
        public const int Started = 2;
        public const int AvailableForFinish = 3;
        public const int Success = 4;
        public const int Fail = 5;
        public const int FailRestartable = 6;
        public const int MarkedAsFailed = 7;
        public const int Expired = 8;
        public const int AvailableAfter = 9;
    }

    public static class QuestGatePolicy
    {
        /// <summary>
        /// The hard boundary of the feature: an accepted quest is warned about, never touched.
        /// </summary>
        public static bool IsAccepted(int status)
            => status == QuestStatusCode.Started || status == QuestStatusCode.AvailableForFinish;

        // Finished with, one way or another. Nothing to warn about and nothing to hide.
        public static bool IsSettled(int status)
            => status == QuestStatusCode.Success
            || status == QuestStatusCode.Fail
            || status == QuestStatusCode.MarkedAsFailed
            || status == QuestStatusCode.Expired;

        // Absent is the state every quest starts in, so it reads as Locked, not as an error.
        public static int StatusOf(IReadOnlyDictionary<string, int> statuses, string questId)
            => statuses != null && statuses.TryGetValue(questId, out var status) ? status : QuestStatusCode.Locked;

        // Sorted, so the list reads the same every time.
        public static List<string> Warnings(
            IReadOnlyDictionary<string, string> gated, IReadOnlyDictionary<string, int> statuses)
        {
            var names = new List<string>();
            if (gated == null) return names;

            // An empty name is a quest the game never shows the player (no English name, an internal trader): it stays
            // gated but is not listed.
            foreach (var entry in gated)
                if (IsAccepted(StatusOf(statuses, entry.Key)) && entry.Value != "")
                    names.Add(entry.Value ?? entry.Key);

            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        // Settled ones are excluded too: removing a completed quest would read as losing it.
        public static HashSet<string> Hidden(
            IEnumerable<string> gatedIds, IReadOnlyDictionary<string, int> statuses)
        {
            var hidden = new HashSet<string>(StringComparer.Ordinal);
            if (gatedIds == null) return hidden;

            foreach (var questId in gatedIds)
            {
                var status = StatusOf(statuses, questId);
                if (!IsAccepted(status) && !IsSettled(status)) hidden.Add(questId);
            }
            return hidden;
        }
    }
}
