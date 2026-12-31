using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class UsageReportTests
    {
        public const string Id = "0f8fad5b-d9cb-469f-a165-70867728950e";

        // The server's list: any other name, or one of these missing, and it refuses the report.
        private static readonly string[] Fields =
        {
            "id", "format", "wisp", "report", "minutes",
            "trackedStory", "trackedOther", "trackedPackItems", "targetList",
            "guided2d", "guided3d", "guidedArrows", "bhudLens",
            "pointsShown", "routesByHand", "pathing", "packItems",
            "hideAll", "hideStory", "restore", "cardEyes",
            "stepsGuided", "stepsUnguided", "achievementsGuided", "achievementsUnguided",
            "tabStory", "tabHere", "tabClosest", "tabAll", "inspector",
            "characters", "targetListPerCharacter", "pathingPerCharacter", "pathingProfiles",
            "turnedOff", "achievementsDone", "storyDone",
        };

        private static readonly string[] YesOrNo = { "targetList", "bhudLens", "pathing", "targetListPerCharacter", "pathingPerCharacter" };
        private static readonly string[] Minutes = { "guided2d", "guided3d", "guidedArrows", "tabStory", "tabHere", "tabClosest", "tabAll", "inspector" };

        private static UsageHour Filled(int number, double seconds, int bits)
        {
            var hour = new UsageHour();
            foreach (var property in typeof(UsageHour).GetProperties())
            {
                property.SetValue(hour,
                    property.PropertyType == typeof(string) ? "0.31.0"
                    : property.PropertyType == typeof(double) ? seconds
                    : property.PropertyType == typeof(bool) ? true
                    : property.PropertyType == typeof(PackItemsMode) ? PackItemsMode.LeaveAlone
                    : property.Name == "On" || property.Name == "TurnedOff" ? bits
                    : (object)number);
            }

            return hour;
        }

        // Every rule of the server's format.
        public static JsonElement AssertTheServerTakes(string json)
        {
            Assert.InRange(Encoding.UTF8.GetByteCount(json), 1, UsageReport.MaxBytes - 1);
            var report = JsonDocument.Parse(json).RootElement;
            Assert.Equal(Fields, report.EnumerateObject().Select(p => p.Name));
            Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", report.GetProperty("id").GetString());
            Assert.Equal(1, report.GetProperty("format").GetInt32());
            Assert.Matches(@"^(0|[1-9]\d{0,2})\.(0|[1-9]\d{0,2})\.(0|[1-9]\d{0,2})$", report.GetProperty("wisp").GetString());
            Assert.InRange(report.GetProperty("report").GetInt32(), 1, 1_000_000);
            var minutes = report.GetProperty("minutes").GetInt32();
            Assert.InRange(minutes, 1, 60);
            Assert.Contains(report.GetProperty("packItems").GetString(), new[] { "off", "tracked", "leaveAlone" });

            foreach (var field in report.EnumerateObject())
            {
                var name = field.Name;
                if (new[] { "id", "format", "wisp", "report", "minutes", "packItems" }.Contains(name))
                {
                    continue;
                }

                if (name == "turnedOff")
                {
                    var names = field.Value.EnumerateArray().Select(v => v.GetString()).ToList();
                    Assert.Equal(names.Distinct(), names);
                    Assert.All(names, n => Assert.Contains(n, FeatureNames));
                }
                else if (YesOrNo.Contains(name))
                {
                    Assert.True(field.Value.ValueKind == JsonValueKind.True || field.Value.ValueKind == JsonValueKind.False, name);
                }
                else if (name == "achievementsDone" || name == "storyDone")
                {
                    Assert.True(field.Value.ValueKind == JsonValueKind.Null || (field.Value.GetInt32() % 5 == 0 && field.Value.GetInt32() >= 0 && field.Value.GetInt32() <= 100), name);
                }
                else
                {
                    Assert.InRange(field.Value.GetInt32(), name == "characters" ? 1 : 0, Minutes.Contains(name) ? minutes : name.StartsWith("tracked") ? 500 : name == "characters" || name == "pathingProfiles" ? 100 : 1000);
                }
            }

            return report;
        }

        private static readonly string[] FeatureNames =
        {
            "guide", "guideHeading", "listArrows", "listDistance", "hereInTargetList", "hereNotice", "targetListOverlay",
            "inspectorOverlay", "autoUntrack", "packItems", "targetListPerCharacter", "pathingPerCharacter", "cornerIcon",
        };

        [Fact]
        public void TheFeaturesAreTheServersInItsOrder()
        {
            Assert.Equal(FeatureNames, UsageFeatures.All.Select(f => f.Name));
            Assert.Equal(FeatureNames, UsageFeatures.Names(-1));
            Assert.Empty(UsageFeatures.Names(0));
        }

        // A renamed setting would never be seen as switched off.
        [Fact]
        public void EveryFeaturesSettingIsOneOfWisps()
        {
            var known = GuideSettingKeys.All.Concat(WindowSettingKeys.TargetList).Concat(WindowSettingKeys.Inspector).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles).ToList();
            Assert.All(UsageFeatures.All.Where(f => f.Setting != null), f => Assert.Contains(f.Setting, known));
        }

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(-5, -5, 0)]
        [InlineData(7, 61, 5)]
        [InlineData(int.MaxValue, double.MaxValue, -1)]
        [InlineData(int.MinValue, double.NaN, int.MinValue)]
        [InlineData(1001, double.PositiveInfinity, int.MaxValue)]
        public void WhateverIsCountedTheServerTakesIt(int number, double seconds, int bits)
            => AssertTheServerTakes(Filled(number, seconds, bits).ToReport(Id, 1_000_000).ToJson());

        [Fact]
        public void ANumberOverItsLimitIsLowered()
        {
            var report = AssertTheServerTakes(Filled(99999, 99999, -1).ToReport(Id, 3).ToJson());
            Assert.Equal(60, report.GetProperty("minutes").GetInt32());
            Assert.Equal(60, report.GetProperty("guided3d").GetInt32());
            Assert.Equal(500, report.GetProperty("trackedStory").GetInt32());
            Assert.Equal(1000, report.GetProperty("cardEyes").GetInt32());
            Assert.Equal(100, report.GetProperty("characters").GetInt32());
            Assert.Equal(100, report.GetProperty("storyDone").GetInt32());
        }

        [Fact]
        public void MinutesGoUpAndTheOthersDown()
        {
            var report = Filled(1, 119, 0).ToReport(Id, 1);
            Assert.Equal(2, report.Minutes);
            Assert.Equal(1, report.Guided2d);
            Assert.Equal(1, Filled(1, 0.5, 0).ToReport(Id, 1).Minutes);
            Assert.Equal(60, Filled(1, 3600.9, 0).ToReport(Id, 1).Minutes);
        }

        [Fact]
        public void NoProfilesWithoutPathing()
        {
            var hour = Filled(3, 60, 0);
            Assert.Equal(3, hour.ToReport(Id, 1).PathingProfiles);
            hour.Pathing = false;
            Assert.Equal(0, hour.ToReport(Id, 1).PathingProfiles);
        }

        [Fact]
        public void WhatIsntKnownIsNull()
        {
            var json = AssertTheServerTakes(new UsageHour { Wisp = "0.31.0", Seconds = 1 }.ToReport(Id, 1).ToJson());
            Assert.Equal(JsonValueKind.Null, json.GetProperty("achievementsDone").ValueKind);
            Assert.Equal(JsonValueKind.Null, json.GetProperty("storyDone").ValueKind);
        }

        [Theory]
        [InlineData("0.31.0", "0.31.0")]
        [InlineData("1.0.0-beta.2", "1.0.0")]
        [InlineData("1.2.3.4", "1.2.3")]
        [InlineData("01.002.3", "1.2.3")]
        [InlineData("1234.0.0", "0.0.0")]
        [InlineData("1.0.1234", "0.0.0")]
        [InlineData("unknown", "0.0.0")]
        [InlineData(null, "0.0.0")]
        public void TheVersionIsThreeNumbers(string version, string expected) => Assert.Equal(expected, UsageReport.VersionOf(version));

        [Fact]
        public void AnIdIsARandomOne()
        {
            Assert.All(Enumerable.Range(0, 200), _ => Assert.True(UsageReport.IsId(Guid.NewGuid().ToString())));
            Assert.All(new[] { null, "", Id.ToUpperInvariant(), Id + "\n", "{" + Id + "}", "0f8fad5b-d9cb-169f-a165-70867728950e", "Zara Moonfall" }, id => Assert.False(UsageReport.IsId(id)));
        }

        [Fact]
        public void TheExampleIsAReportTheServerWouldTake() => AssertTheServerTakes(UsageText.Example.ToJson());
    }
}
