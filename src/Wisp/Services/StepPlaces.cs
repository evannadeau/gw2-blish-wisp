using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using Wisp.WikiData.Achievement;

namespace Wisp.Services
{
    // 0.33.2: the map and the area that the wiki's table of an achievement gives for each step. Free of Blish types.
    public sealed class StepPlaces
    {
        private static readonly Regex Markup = new Regex("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);

        private readonly string[] maps;
        private readonly IReadOnlyList<string>[] areas;

        private StepPlaces(string[] maps, IReadOnlyList<string>[] areas)
        {
            this.maps = maps;
            this.areas = areas;
        }

        // Every step's row names a public map.
        public bool HasMaps => this.maps != null;

        // Null unless the rows are the steps one to one: as many, with the same names in the same order, no name twice. Of 306 tables
        // whose achievement has unlabelled points, 234 are and 3 have the same names in another order; the names are what shows it.
        // steps: their names in the wiki's list, where empty ones at the end are none (Dive Master has two). Also null when the table
        // has neither maps nor areas.
        public static StepPlaces Read(CollectionAchievementTable table, IReadOnlyList<string> steps, Func<string, bool> isPublicMap)
        {
            var names = steps.Select(Plain).ToList();

            while (names.Count > 0 && names[names.Count - 1].Length == 0)
            {
                names.RemoveAt(names.Count - 1);
            }

            if (names.Count == 0 || table.Entries.Count != names.Count || names.Contains(string.Empty) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            {
                return null;
            }

            var rows = table.Entries.Select(row => Enumerable.Range(0, table.ColumnNames.Length).Select(c => c < row.Count ? TextOf(row[c]) : string.Empty).ToArray()).ToList();
            var columns = Enumerable.Range(0, table.ColumnNames.Length).ToList();

            if (!columns.Any(c => rows.Select(r => r[c]).SequenceEqual(names, StringComparer.OrdinalIgnoreCase)))
            {
                return null;
            }

            // By what's in it: the column called "Map" often holds a picture, and the map is under "Zone". With two such columns (from one
            // map to another) it isn't clear which one the step is on.
            var mapColumns = columns.Where(c => rows.All(r => r[c].Length > 0 && isPublicMap(r[c]))).ToList();
            var maps = mapColumns.Count == 1 ? rows.Select(r => r[mapColumns[0]]).ToArray() : null;

            // By name: "Closest Waypoint" and "Closest landmark" also name areas, often the next one.
            var areaColumns = columns.Where(c => IsArea(table.ColumnNames[c])).ToList();
            var areas = areaColumns.Count == 0 ? null : rows.Select(r => (IReadOnlyList<string>)areaColumns.Select(c => r[c]).Where(a => a.Length > 0).ToArray()).ToArray();

            return maps is null && areas is null ? null : new StepPlaces(maps, areas);
        }

        public string MapOf(int step) => this.maps != null && step < this.maps.Length ? this.maps[step] : null;

        public IReadOnlyList<string> AreasOf(int step) => this.areas != null && step < this.areas.Length ? this.areas[step] : null;

        // At least one step is on this map, and every one that is, is done. Any doubt is a no: a step without a match in the game's list
        // (-1), or the matching not in yet (null).
        public bool IsFinished(string mapName, IReadOnlyList<int> stepToBit, Func<int, bool> finished)
        {
            if (this.maps is null || stepToBit is null || stepToBit.Count < this.maps.Length)
            {
                return false;
            }

            var any = false;

            for (var step = 0; step < this.maps.Length; step++)
            {
                if (stepToBit[step] < 0)
                {
                    return false;
                }

                if (string.Equals(this.maps[step], mapName, StringComparison.OrdinalIgnoreCase))
                {
                    if (!finished(stepToBit[step]))
                    {
                        return false;
                    }

                    any = true;
                }
            }

            return any;
        }

        private static bool IsArea(string column)
            => string.Equals(column?.Trim(), "Area", StringComparison.OrdinalIgnoreCase) || string.Equals(column?.Trim(), "Location", StringComparison.OrdinalIgnoreCase);

        private static string TextOf(CollectionAchievementTable.CollectionAchievementTableEntry cell)
            => Plain((cell as CollectionAchievementTable.CollectionAchievementTableStringEntry)?.Text ?? (cell as CollectionAchievementTable.CollectionAchievementTableItemEntry)?.Name);

        private static string Plain(string text)
            => text is null ? string.Empty : Spaces.Replace(WebUtility.HtmlDecode(Markup.Replace(text, string.Empty)), " ").Trim();
    }
}
