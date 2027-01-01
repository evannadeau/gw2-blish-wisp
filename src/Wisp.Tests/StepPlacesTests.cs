using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Wisp.WikiData.Achievement;
using Xunit;

namespace Wisp.Tests
{
    // A wiki table in Dive Master's shape: a number, the step's name, a picture, its map, its area, the closest waypoint.
    public class StepPlacesTests
    {
        private static readonly string[] PublicMaps = { "Harbor City", "Green Fields", "Cold Peaks" };

        private static readonly string[] Steps = { "Point #1", "Point #2", "Point #3", "Point #4" };

        private static CollectionAchievementTable Table(params (string Name, string Map, string Area)[] rows)
            => new CollectionAchievementTable
            {
                ColumnNames = new[] { "Number", "Objective", "Map", "Zone", "Area", "Closest Waypoint" },
                Entries = rows.Select(r => new List<CollectionAchievementTable.CollectionAchievementTableEntry>
                {
                    new CollectionAchievementTable.CollectionAchievementTableNumberEntry { Number = 1 },
                    new CollectionAchievementTable.CollectionAchievementTableStringEntry { Text = r.Name + "\n" },
                    new CollectionAchievementTable.CollectionAchievementTableMapEntry { ImageLink = "/wiki/File:Somewhere.jpg" },
                    new CollectionAchievementTable.CollectionAchievementTableLinkEntry { Text = r.Map },
                    new CollectionAchievementTable.CollectionAchievementTableLinkEntry { Text = r.Area },
                    new CollectionAchievementTable.CollectionAchievementTableLinkEntry { Text = "Old Mill" },
                }).ToList(),
            };

        private static CollectionAchievementTable Goggles() => Table(
            ("Point #1", "Green Fields", "Mill Pond"),
            ("Point #2", "Harbor City", "Inner Harbor"),
            ("Point #3", "Green Fields", "High Keep"),
            ("Point #4", "Cold Peaks", "Frozen Lake"));

        private static StepPlaces Read(CollectionAchievementTable table, params string[] steps)
            => StepPlaces.Read(table, steps.Length == 0 ? Steps : steps, name => PublicMaps.Contains(name, StringComparer.OrdinalIgnoreCase));

        // The game's own order differs from the wiki's.
        private static readonly int[] StepToBit = { 3, 0, 2, 1 };

        private static bool Finished(StepPlaces places, string map, params int[] bits) => places.IsFinished(map, StepToBit, bits.Contains);

        [Fact]
        public void TheMapAndTheAreaOfEachStepComeFromItsRow()
        {
            var places = Read(Goggles());

            Assert.True(places.HasMaps);
            Assert.Equal("Harbor City", places.MapOf(1));
            Assert.Equal(new[] { "Inner Harbor" }, places.AreasOf(1));
            Assert.Equal(new[] { "High Keep" }, places.AreasOf(2));
        }

        [Fact]
        public void AMapIsFinishedOnceTheOnlyStepThatNamesItIs()
        {
            var places = Read(Goggles());

            Assert.True(Finished(places, "Harbor City", 0));
            Assert.False(Finished(places, "Harbor City", 1, 2, 3));
        }

        [Fact]
        public void AMapWithTwoStepsNeedsBoth()
        {
            var places = Read(Goggles());

            Assert.False(Finished(places, "Green Fields", 3));
            Assert.True(Finished(places, "Green Fields", 3, 2));
        }

        // A pack can put an achievement on maps where none of its steps is.
        [Fact]
        public void AMapNoStepNamesIsNeverFinished()
            => Assert.False(Finished(Read(Goggles()), "Dragon Coast", 0, 1, 2, 3));

        [Fact]
        public void AStepWithoutAMatchInTheGamesListLeavesEverythingAsItIs()
        {
            var places = Read(Goggles());

            Assert.False(places.IsFinished("Harbor City", new[] { 3, 0, -1, 1 }, _ => true));
            Assert.False(places.IsFinished("Harbor City", new[] { 3, 0 }, _ => true));
            Assert.False(places.IsFinished("Harbor City", null, _ => true));
        }

        // Dive Master's list ends with two empty names; the game's has two empty steps.
        [Fact]
        public void EmptyNamesAtTheEndAreNoSteps()
        {
            var places = Read(Goggles(), Steps.Concat(new[] { "", " " }).ToArray());

            Assert.True(places.IsFinished("Harbor City", new[] { 3, 0, 2, 1, -1, -1 }, bit => bit == 0));
        }

        [Fact]
        public void ARowWithoutAPublicMapMeansNoMaps()
        {
            foreach (var map in new[] { "", "Somewhere Else", "Harbor City or Green Fields" })
            {
                var table = Goggles();
                ((CollectionAchievementTable.CollectionAchievementTableLinkEntry)table.Entries[3][3]).Text = map;
                var places = Read(table);

                Assert.False(places.HasMaps);
                Assert.False(Finished(places, "Harbor City", 0, 1, 2, 3));
                Assert.Null(places.MapOf(1));
                Assert.Equal(new[] { "Inner Harbor" }, places.AreasOf(1));
            }
        }

        // From one map to another: which of the two it's on isn't said.
        [Fact]
        public void TwoColumnsOfMapsMeanNoMaps()
        {
            var table = Goggles();

            foreach (var row in table.Entries)
            {
                row[5] = new CollectionAchievementTable.CollectionAchievementTableLinkEntry { Text = "Cold Peaks" };
            }

            Assert.False(Read(table).HasMaps);
        }

        [Theory]
        // Not as many rows as steps.
        [InlineData("Point #1", "Point #2", "Point #3")]
        // Another name.
        [InlineData("Point #1", "Point #2", "Point #3", "Point #5")]
        // The same names in another order: then a row isn't the step at its place.
        [InlineData("Point #2", "Point #1", "Point #3", "Point #4")]
        [InlineData("Point #1", "Point #2", "", "Point #4")]
        public void ATableThatIsNotTheStepsOneToOneSaysNothing(params string[] steps)
            => Assert.Null(Read(Goggles(), steps));

        // Which of the two is which bit can't be told.
        [Fact]
        public void TwoStepsWithOneNameSayNothing()
            => Assert.Null(Read(Table(("Ring", "Green Fields", "Mill Pond"), ("Ring", "Cold Peaks", "Frozen Lake")), "Ring", "Ring"));

        [Fact]
        public void MarkupAndCaseDoNotMatter()
        {
            var places = Read(
                Table(("Find the <a href=\"/wiki/Pin\">pin</a>", "<a href=\"/wiki/HC\">Harbor City</a>", "Captain&#39;s Row")),
                "find the pin ");

            Assert.Equal("Harbor City", places.MapOf(0));
            Assert.Equal(new[] { "Captain's Row" }, places.AreasOf(0));
        }

        // "Closest Waypoint" can be in the next area, so only Area and Location count.
        [Fact]
        public void TheWaypointsAreaIsNotTheSteps()
            => Assert.DoesNotContain("Old Mill", Enumerable.Range(0, 4).SelectMany(Read(Goggles()).AreasOf));
    }
}
