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

        // New in format 2, each 0 to 1000.
        private static readonly string[] Buttons =
        {
            "searches", "badgeFilterAll", "badgeFilterHere", "wispClicks", "waypointCopies", "wikiLinks",
            "stepsByHand", "inspectorOpened", "helpOpened",
            "settingsGuide", "settingsTargetList", "settingsInspector", "settingsGeneral", "settingsHuntEsc", "settingsProfiles", "settingsSupport",
        };

        // The server's list: any other name, or one of these missing, and it refuses the report.
        private static readonly string[] Format2 =
        {
            "id", "format", "wisp", "report", "minutes",
            "trackedStory", "trackedOther", "trackedPackItems", "targetList",
            "guided2d", "guided3d", "guidedArrows", "bhudLens",
            "pointsShown", "routesByHand", "pathing", "packItems",
            "hideAll", "hideStory", "restore", "cardEyes",
            "searches", "badgeFilterAll", "badgeFilterHere", "wispClicks", "waypointCopies", "wikiLinks",
            "stepsByHand", "inspectorOpened", "helpOpened",
            "settingsGuide", "settingsTargetList", "settingsInspector", "settingsGeneral", "settingsHuntEsc", "settingsProfiles", "settingsSupport",
            "stepsGuided", "stepsUnguided", "achievementsGuided", "achievementsUnguided",
            "tabStory", "tabHere", "tabClosest", "tabAll", "inspector",
            "characters", "targetListPerCharacter", "pathingPerCharacter", "pathingProfiles",
            "turnedOff", "achievementsDone", "storyDone",
        };

        private static readonly string[] Format1 = Format2.Except(Buttons).ToArray();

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
                    : property.Name == "Format" ? UsageReport.CurrentFormat
                    : property.Name == "On" || property.Name == "TurnedOff" ? bits
                    : (object)number);
            }

            return hour;
        }

        // Every rule of the server's two formats.
        public static JsonElement AssertTheServerTakes(string json)
        {
            Assert.InRange(Encoding.UTF8.GetByteCount(json), 1, UsageReport.MaxBytes - 1);
            var report = JsonDocument.Parse(json).RootElement;
            var format = report.GetProperty("format").GetInt32();
            Assert.InRange(format, 1, 2);
            Assert.Equal(format == 1 ? Format1 : Format2, report.EnumerateObject().Select(p => p.Name));
            Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", report.GetProperty("id").GetString());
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
        public void ThisWispSendsFormatTwo()
        {
            Assert.Equal(2, UsageReport.CurrentFormat);
            Assert.Equal(2, AssertTheServerTakes(new UsageCounter("1.1.0").Hour.ToReport(Id, 1).ToJson()).GetProperty("format").GetInt32());
        }

        // An hour saved by 1.0.x doesn't say which list it was counted with, and it never had the new counts.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(-1)]
        [InlineData(99)]
        public void AnHourOfAnotherListGoesInFormatOne_WithoutTheNewCounts(int format)
        {
            var hour = Filled(7, 600, 0);
            hour.Format = format;
            var report = AssertTheServerTakes(hour.ToReport(Id, 4).ToJson());
            Assert.Equal((1, 7), (report.GetProperty("format").GetInt32(), report.GetProperty("cardEyes").GetInt32()));
        }

        // As it waits in the file: a report of 1.0.x stays what it was, to the letter.
        [Fact]
        public void AReportOfAnOlderWispStaysAsItWas()
        {
            const string saved = "{\"Id\":\"" + Id + "\",\"Format\":1,\"Wisp\":\"1.0.1\",\"Report\":3,\"Minutes\":60,\"PackItems\":\"tracked\",\"HideAll\":2,\"Characters\":1,\"TurnedOff\":[],\"AchievementsDone\":null,\"StoryDone\":35}";
            var report = JsonSerializer.Deserialize<UsageReport>(saved);
            var sent = AssertTheServerTakes(report.ToJson());
            Assert.Equal((1, 3, 2), (sent.GetProperty("format").GetInt32(), sent.GetProperty("report").GetInt32(), sent.GetProperty("hideAll").GetInt32()));
            Assert.Equal(report.ToJson(), JsonSerializer.Deserialize<UsageReport>(JsonSerializer.Serialize(report)).ToJson());
        }

        // Each value as long as it gets, every feature turned off, and the line ends Windows writes. The server's own figure is 1,610: it also counts
        // 100 profiles without Pathing, which Wisp doesn't send.
        [Fact]
        public void TheLargestReportFitsWithRoomToSpare()
        {
            var hour = Filled(int.MaxValue, double.MaxValue, -1);
            hour.Wisp = "999.999.999";
            hour.TargetList = hour.BhudLens = false;
            hour.On = 0;
            hour.AchievementsDone = hour.StoryDone = null;
            var json = hour.ToReport(Id, 1_000_000).ToJson();
            _ = AssertTheServerTakes(json);
            var sent = json.Replace("\r\n", "\n").Replace("\n", "\r\n");
            Assert.Equal(1_609, Encoding.UTF8.GetByteCount(sent));
            Assert.True(1_609 < UsageReport.MaxBytes);
        }

        [Fact]
        public void ANumberOverItsLimitIsLowered()
        {
            var report = AssertTheServerTakes(Filled(99999, 99999, -1).ToReport(Id, 3).ToJson());
            Assert.Equal(60, report.GetProperty("minutes").GetInt32());
            Assert.Equal(60, report.GetProperty("guided3d").GetInt32());
            Assert.Equal(500, report.GetProperty("trackedStory").GetInt32());
            Assert.Equal(1000, report.GetProperty("cardEyes").GetInt32());
            Assert.All(Buttons, name => Assert.Equal(1000, report.GetProperty(name).GetInt32()));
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
            var json = AssertTheServerTakes(new UsageHour { Format = 2, Wisp = "0.31.0", Seconds = 1 }.ToReport(Id, 1).ToJson());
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
        public void TheExampleIsAReportTheServerWouldTake()
            => Assert.Equal(UsageReport.CurrentFormat, AssertTheServerTakes(UsageText.Example.ToJson()).GetProperty("format").GetInt32());
    }
}
