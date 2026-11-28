using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps;

internal static class BmsExtraChartProcessor
{
    private const double minimum_note_gap = 125;

    public static void Apply(BmsBeatmap beatmap, bool includeScratch, BmsExtraModeLevel selectedLevel)
    {
        var playableNotes = beatmap.HitObjects
            .Where(hitObject => hitObject is not BmsLandmine)
            .ToArray();

        if (playableNotes.Length == 0 || beatmap.BackgroundSampleEvents.Count == 0)
            return;

        var originalNoteTimesByLane = createNoteTimesByLane(playableNotes, beatmap.LayoutVariant);
        var latestAddedNoteTimeByLane = new double?[20];
        var candidateColumns = Enumerable.Range(0, beatmap.TotalColumns)
            .Where(column => includeScratch || !BmsLayout.IsScratchColumn(column, beatmap.LayoutVariant))
            .ToArray();
        var legacyKeyMode = getLegacyKeyMode(beatmap.LayoutVariant);

        var laneBySample = playableNotes
            .Where(hitObject => hitObject.SampleKey.HasValue)
            .Select(hitObject => (sampleKey: hitObject.SampleKey!.Value, lane: getLegacyLaneIndex(hitObject.Column, beatmap.LayoutVariant)))
            .Where(entry => entry.lane is >= 0 and < 20)
            .GroupBy(entry => entry.sampleKey)
            .ToDictionary(
                group => group.Key,
                group => group.GroupBy(entry => entry.lane)
                              .OrderByDescending(laneGroup => laneGroup.Count())
                              .ThenBy(laneGroup => laneGroup.Key)
                              .First()
                              .Key);

        inheritSampleLanesFromPreviousSlot(beatmap, laneBySample, legacyKeyMode);

        var lastPlayableTick = playableNotes.Max(hitObject => hitObject.Tick);
        var densityLevel = resolveDensityLevel(playableNotes.Length, selectedLevel);
        var timingMap = beatmap.TimingMap;
        var initialBpm = timingMap?.BpmEvents
            .Where(bpmEvent => bpmEvent.Tick == 0 && bpmEvent.Sequence == 0 && bpmEvent.Bpm != 0)
            .Select(bpmEvent => (double?)bpmEvent.Bpm)
            .FirstOrDefault() ?? 0;
        var currentMinimumGap = initialBpm > 0
            ? Math.Max(minimum_note_gap, 60000 / initialBpm * getBeatFraction(densityLevel))
            : 0;
        var bpmEvents = timingMap?.BpmEvents
            .Where(bpmEvent => bpmEvent.Bpm != 0 && !(bpmEvent.Tick == 0 && bpmEvent.Sequence == 0))
            .OrderBy(bpmEvent => bpmEvent.Time)
            .ThenBy(bpmEvent => bpmEvent.Sequence)
            .ToArray() ?? [];
        var nextBpmEventIndex = 0;
        var existingAndAddedNotes = new List<BmsHitObject>(playableNotes);
        var promotedEventIndices = new HashSet<int>();
        var flagShuffle = false;

        foreach (var (sampleEvent, index) in beatmap.BackgroundSampleEvents
                     .Select((sampleEvent, index) => (sampleEvent, index))
                     .OrderBy(entry => entry.sampleEvent.Time)
                     .ThenBy(entry => entry.index))
        {
            if (sampleEvent.Tick > lastPlayableTick)
                continue;

            while (nextBpmEventIndex < bpmEvents.Length && bpmEvents[nextBpmEventIndex].Time <= sampleEvent.Time)
            {
                var bpm = bpmEvents[nextBpmEventIndex++].Bpm;
                // LR2 resets to half a beat on each BPM event, regardless of the selected density level.
                var gapAtNewBpm = 30000 / bpm;
                currentMinimumGap = double.IsFinite(gapAtNewBpm) ? Math.Max(minimum_note_gap, gapAtNewBpm) : minimum_note_gap;
            }

            if (!beatmap.SampleDefinitions.ContainsKey(sampleEvent.SampleKey)
                || !laneBySample.TryGetValue(sampleEvent.SampleKey, out var preferredLane)
                || preferredLane is < 0 or >= 20)
                continue;

            if (legacyKeyMode is 10 or 14)
            {
                if (!flagShuffle)
                    preferredLane += preferredLane / 10 * -10 + 10;
                else
                    preferredLane += preferredLane / -10 * 10;

                flagShuffle = !flagShuffle;
            }

            var lane = findDestinationLane(
                preferredLane,
                sampleEvent.SampleKey,
                legacyKeyMode,
                beatmap.LayoutVariant,
                candidateColumns,
                includeScratch,
                currentMinimumGap,
                sampleEvent.Time,
                originalNoteTimesByLane,
                latestAddedNoteTimeByLane);

            if (lane < 0)
                continue;

            var column = mapLegacyLaneToColumn(lane, beatmap.LayoutVariant);
            if (column < 0)
                continue;

            var sourceChannel = playableNotes.FirstOrDefault(hitObject => hitObject.Column == column)?.SourceChannel ?? 0;
            var note = new BmsNote
            {
                Beatmap = beatmap,
                StartTime = sampleEvent.Time,
                Tick = sampleEvent.Tick,
                Column = column,
                SourceChannel = sourceChannel,
                SampleKey = sampleEvent.SampleKey,
                SampleVolume = sampleEvent.Volume,
                ScrollPositionAtStartTime = timingMap?.GetScrollPositionAtTime(sampleEvent.Time) ?? 0,
            };

            existingAndAddedNotes.Add(note);
            latestAddedNoteTimeByLane[lane] = sampleEvent.Time;
            promotedEventIndices.Add(index);
        }

        if (promotedEventIndices.Count == 0)
            return;

        beatmap.HitObjects = existingAndAddedNotes
            .OrderBy(hitObject => hitObject.StartTime)
            .ThenBy(hitObject => hitObject.Column)
            .ToList();

        beatmap.BackgroundSampleEvents = beatmap.BackgroundSampleEvents
            .Where((_, index) => !promotedEventIndices.Contains(index))
            .OrderBy(sampleEvent => sampleEvent.Time)
            .ThenBy(sampleEvent => sampleEvent.Tick)
            .ToArray();
    }

    private static double[][] createNoteTimesByLane(IEnumerable<BmsHitObject> notes, BmsLayoutVariant variant)
    {
        var noteTimesByLane = new List<double>[20];

        foreach (var note in notes)
        {
            var lane = getLegacyLaneIndex(note.Column, variant);
            if (lane is < 0 or >= 20)
                continue;

            noteTimesByLane[lane] ??= [];
            noteTimesByLane[lane].Add(note.StartTime);
        }

        return noteTimesByLane
            .Select(noteTimes =>
            {
                if (noteTimes == null)
                    return Array.Empty<double>();

                noteTimes.Sort();
                return noteTimes.ToArray();
            })
            .ToArray();
    }

    private static int resolveDensityLevel(int noteCount, BmsExtraModeLevel selectedLevel) => selectedLevel switch
    {
        BmsExtraModeLevel.Level1 => noteCount >= 1000 ? 2 : 1,
        BmsExtraModeLevel.Level2 => 2,
        _ => noteCount >= 1200 ? 2 : noteCount >= 1000 ? 1 : 0,
    };

    private static double getBeatFraction(int densityLevel) => densityLevel switch
    {
        1 => 0.75,
        2 => 0.5,
        _ => 1,
    };

    private static int getLegacyKeyMode(BmsLayoutVariant variant) => variant switch
    {
        BmsLayoutVariant.Bms5K or BmsLayoutVariant.Bms5K2P => 5,
        BmsLayoutVariant.Bme7K or BmsLayoutVariant.Bme7K2P => 7,
        BmsLayoutVariant.Pms9K => 9,
        BmsLayoutVariant.Bms5KDouble => 10,
        BmsLayoutVariant.Bme7KDouble => 14,
        BmsLayoutVariant.Pms9KDouble => 18,
        _ => BmsLayout.GetManiaKeyCount(variant),
    };

    private static int getLegacyLaneIndex(int column, BmsLayoutVariant variant)
    {
        if (!tryGetLanePosition(column, variant, out var side, out var lane))
            return -1;

        return lane + side * 10;
    }

    private static int mapLegacyLaneToColumn(int laneIndex, BmsLayoutVariant variant)
    {
        if (laneIndex is < 0 or >= 20)
            return -1;

        var side = laneIndex / 10;
        var lane = laneIndex % 10;

        return mapLanePositionToColumn(lane, side, variant);
    }

    private static bool tryGetLanePosition(int column, BmsLayoutVariant variant, out int side, out int lane)
    {
        side = 0;
        lane = -1;

        switch (variant)
        {
            case BmsLayoutVariant.Bms5K:
            case BmsLayoutVariant.Bms5K2P:
            case BmsLayoutVariant.Bme7K:
            case BmsLayoutVariant.Bme7K2P:
                lane = BmsLayout.IsScratchColumn(column, variant) ? 0 : column;
                break;
            case BmsLayoutVariant.Pms9K:
                lane = column + 1;
                break;
            case BmsLayoutVariant.Bms5KDouble:
                if (column == 11)
                {
                    side = 1;
                    lane = 0;
                }
                else if (column >= 6)
                {
                    side = 1;
                    lane = column - 5;
                }
                else
                    lane = column;
                break;
            case BmsLayoutVariant.Bme7KDouble:
                if (column == 15)
                {
                    side = 1;
                    lane = 0;
                }
                else if (column >= 8)
                {
                    side = 1;
                    lane = column - 7;
                }
                else
                    lane = column;
                break;
            case BmsLayoutVariant.Pms9KDouble:
                if (column >= 9)
                {
                    side = 1;
                    lane = column - 8;
                }
                else
                    lane = column + 1;
                break;
        }

        return lane >= 0;
    }

    private static int mapLanePositionToColumn(int lane, int side, BmsLayoutVariant variant) => variant switch
    {
        BmsLayoutVariant.Bms5K or BmsLayoutVariant.Bms5K2P or BmsLayoutVariant.Bme7K or BmsLayoutVariant.Bme7K2P => lane,
        BmsLayoutVariant.Pms9K => lane == 0 ? -1 : lane - 1,
        BmsLayoutVariant.Bms5KDouble => side == 0 ? lane : lane == 0 ? 11 : lane + 5,
        BmsLayoutVariant.Bme7KDouble => side == 0 ? lane : lane == 0 ? 15 : lane + 7,
        BmsLayoutVariant.Pms9KDouble => lane == 0 ? -1 : side == 0 ? lane - 1 : lane + 8,
        _ => -1,
    };

    private static int remapInheritedLane(int lane, int legacyKeyMode)
    {
        if (lane < 1)
            return 7;

        return legacyKeyMode switch
        {
            7 or 14 => lane switch
            {
                1 or 6 => 3,
                2 => 4,
                3 => 5,
                4 => 6,
                5 => 7,
                7 => 2,
                _ => -1,
            },
            5 or 10 => lane switch
            {
                1 => 3,
                2 => 4,
                3 => 5,
                4 => 1,
                5 => 2,
                _ => -1,
            },
            9 => lane switch
            {
                1 => 3,
                2 => 5,
                3 => 7,
                4 => 9,
                5 => 2,
                6 => 4,
                7 => 6,
                8 => 8,
                9 => 1,
                _ => -1,
            },
            _ => -1,
        };
    }

    private static void inheritSampleLanesFromPreviousSlot(BmsBeatmap beatmap, Dictionary<ushort, int> laneBySample, int legacyKeyMode)
    {
        var resourceBySample = beatmap.SampleDefinitions
            .ToDictionary(definition => definition.Key, definition => normaliseResourcePath(definition.Value));

        var resourcesWithLane = laneBySample.Keys
            .Where(resourceBySample.ContainsKey)
            .Select(sampleKey => resourceBySample[sampleKey])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var sampleKey in beatmap.SampleDefinitions.Keys.Order())
        {
            if (laneBySample.ContainsKey(sampleKey)
                || !resourceBySample.TryGetValue(sampleKey, out var resource)
                || !resourcesWithLane.Contains(resource)
                || sampleKey == 0
                || !laneBySample.TryGetValue((ushort)(sampleKey - 1), out var previousLane))
                continue;

            var inheritedLane = remapInheritedLane(previousLane, legacyKeyMode);
            if (inheritedLane is >= 0 and < 20)
                laneBySample[sampleKey] = inheritedLane;
        }
    }

    private static string normaliseResourcePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        try
        {
            return Path.GetFullPath(path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim().Replace('\\', '/');
        }
    }

    private static int findDestinationLane(
        int preferredLane,
        ushort sampleKey,
        int legacyKeyMode,
        BmsLayoutVariant variant,
        int[] candidateColumns,
        bool includeScratch,
        double spacing,
        double time,
        double[][] originalNoteTimesByLane,
        double?[] latestAddedNoteTimeByLane)
    {
        var preferredColumn = mapLegacyLaneToColumn(preferredLane, variant);
        var directLaneAllowed = preferredLane % 10 <= legacyKeyMode % 10;

        if (directLaneAllowed
            && isAvailable(preferredLane)
            && candidateColumns.Contains(preferredColumn))
            return preferredLane;

        var shift = sampleKey % 2 == 0 ? -1 : 1;

        if (legacyKeyMode < 10)
        {
            var firstLane = includeScratch ? 0 : 1;

            for (var distance = 1; distance <= legacyKeyMode; distance++)
            {
                var next = preferredLane + distance * shift;
                var previous = preferredLane - distance * shift;

                if (firstLane <= next && next <= legacyKeyMode && isAvailable(next))
                    return next;

                if (firstLane <= previous && previous <= legacyKeyMode && isAvailable(previous))
                    return previous;
            }
        }
        else
        {
            var lane = preferredLane;
            var halfKeyMode = legacyKeyMode / 2;

            for (var distance = 1; distance <= halfKeyMode; distance++)
            {
                var next = lane + distance * shift;
                var previous = lane - distance * shift;
                var minimumLanePosition = includeScratch ? 0 : 1;

                if (minimumLanePosition <= next % 10 && next % 10 <= halfKeyMode && isAvailable(next))
                    return next;

                if (minimumLanePosition <= previous % 10 && previous % 10 <= halfKeyMode && isAvailable(previous))
                    return previous;

                lane = lane <= 10 ? lane + 10 : lane - 10;
                next = lane + distance * shift;
                previous = lane - distance * shift;

                if (minimumLanePosition <= next % 10 && next % 10 <= halfKeyMode && isAvailable(next))
                    return next;

                if (minimumLanePosition <= previous % 10 && previous % 10 <= halfKeyMode && isAvailable(previous))
                    return previous;
            }
        }

        return -1;

        bool isAvailable(int lane)
        {
            var column = mapLegacyLaneToColumn(lane, variant);

            return column >= 0
                   && candidateColumns.Contains(column)
                   && isLaneAvailable(lane, time, spacing, originalNoteTimesByLane, latestAddedNoteTimeByLane);
        }
    }

    private static bool isLaneAvailable(int lane, double time, double spacing, double[][] originalNoteTimesByLane, double?[] latestAddedNoteTimeByLane)
    {
        if (latestAddedNoteTimeByLane[lane] is { } latestAddedTime && isTooClose(time, latestAddedTime, spacing))
            return false;

        var noteTimes = originalNoteTimesByLane[lane];
        var index = Array.BinarySearch(noteTimes, time);
        if (index >= 0)
            return false;

        index = ~index;

        if (index > 0 && isTooClose(time, noteTimes[index - 1], spacing))
            return false;

        if (index < noteTimes.Length && isTooClose(time, noteTimes[index], spacing))
            return false;

        return true;
    }

    private static bool isTooClose(double firstTime, double secondTime, double spacing)
    {
        var delta = Math.Abs(firstTime - secondTime);
        return delta == 0 || spacing > 0 && delta < spacing;
    }
}
