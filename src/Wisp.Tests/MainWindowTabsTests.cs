using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.19: a hover tooltip for each tab of the Wisp window: its name, then one short plain sentence.
    public class MainWindowTabsTests
    {
        public static TheoryData<string> AllNames()
        {
            var data = new TheoryData<string>();
            foreach (var name in MainWindowTabs.Names)
            {
                data.Add(name);
            }

            return data;
        }

        [Fact]
        public void SixTabsInSidebarOrder()
        {
            Assert.Equal(new[] { "Story", "Here", "Closest to done", "All achievements", "Settings", "Support" }, MainWindowTabs.Names);
        }

        [Theory]
        [MemberData(nameof(AllNames))]
        public void TooltipIsTheNameThenOneSentence(string name)
        {
            var lines = MainWindowTabs.Tooltip(name).Split('\n');
            Assert.Equal(2, lines.Length);
            Assert.Equal(name, lines[0]);

            var sentence = lines[1];
            Assert.EndsWith(".", sentence);
            Assert.Equal(1, sentence.Count(c => c == '.' || c == '!' || c == '?'));
            Assert.InRange(sentence.Length, 20, 100);
        }

        [Theory]
        [MemberData(nameof(AllNames))]
        public void NoEmOrEnDashes(string name)
        {
            Assert.DoesNotContain('\u2014', MainWindowTabs.Tooltip(name));
            Assert.DoesNotContain('\u2013', MainWindowTabs.Tooltip(name));
        }

        [Fact]
        public void UnknownNamesPassThrough()
        {
            Assert.Equal("Other", MainWindowTabs.Tooltip("Other"));
            Assert.Null(MainWindowTabs.Tooltip(null));
        }
    }
}
