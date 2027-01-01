using System.Linq;
using Wisp.Guide;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class GuideOptionsTests
    {
        private GuideStyle style = GuideStyle.World;
        private bool live = true;

        private GuideOptions Open()
        {
            var options = new GuideOptions(() => this.style, () => this.live);
            options.Look();
            return options;
        }

        private static void AssertShows(GuideOptions options, bool world, bool screen)
        {
            Assert.All(GuideSettingKeys.World, k => Assert.Equal(world, options.Shows(k)));
            Assert.All(GuideSettingKeys.Screen, k => Assert.Equal(screen, options.Shows(k)));
        }

        [Theory]
        [InlineData(GuideStyle.World, true, true, false)]
        [InlineData(GuideStyle.World, false, true, true)]
        [InlineData(GuideStyle.Screen, true, false, true)]
        [InlineData(GuideStyle.Screen, false, false, true)]
        public void Opening_ShowsTheOptionsOfTheWispInUse(GuideStyle style, bool live, bool world, bool screen)
        {
            this.style = style;
            this.live = live;
            AssertShows(this.Open(), world, screen);
        }

        [Theory]
        [InlineData(GuideStyle.World, true)]
        [InlineData(GuideStyle.World, false)]
        [InlineData(GuideStyle.Screen, true)]
        public void EverythingElse_AlwaysShows(GuideStyle style, bool live)
        {
            this.style = style;
            this.live = live;
            var options = this.Open();
            Assert.All(new[] { "GuideToNearest", "GuideHideInCombat", "GuideStyle", "HereCap", "SomethingNew", null }, k => Assert.True(options.Shows(k)));
        }

        [Fact]
        public void LosingLivePositionsWhileOpen_AddsThe2DOptions_AndTheyStay()
        {
            var options = this.Open();

            this.live = false;
            options.Update();
            AssertShows(options, true, true);

            this.live = true;
            options.Update();
            AssertShows(options, true, true);

            options.Look();
            AssertShows(options, true, false);
        }

        [Fact]
        public void LivePositionsReturningWhileOpen_HidesNothing()
        {
            this.live = false;
            var options = this.Open();
            this.live = true;
            options.Update();
            AssertShows(options, true, true);
            Assert.True(options.HasNoteRoom);
        }

        [Fact]
        public void ChangingTheStyleWhileOpen_LooksAgain()
        {
            var options = this.Open();
            this.live = false;
            options.Update();

            this.style = GuideStyle.Screen;
            options.Update();
            AssertShows(options, false, true);

            this.live = true;
            this.style = GuideStyle.World;
            options.Update();
            AssertShows(options, true, false);
        }

        [Fact]
        public void Screen_IgnoresLivePositions()
        {
            this.style = GuideStyle.Screen;
            var options = this.Open();
            this.live = false;
            options.Update();
            AssertShows(options, false, true);
            Assert.False(options.HasNoteRoom);
        }

        // The note is above the options, so it only gets its room when the page is looked at anew.
        [Fact]
        public void TheNotesRoom_DoesNotComeOrGoWithLivePositions()
        {
            var options = this.Open();
            Assert.False(options.HasNoteRoom);

            this.live = false;
            options.Update();
            Assert.False(options.HasNoteRoom);

            options.Look();
            Assert.True(options.HasNoteRoom);

            this.style = GuideStyle.Screen;
            options.Update();
            Assert.False(options.HasNoteRoom);
        }

        [Fact]
        public void TheTwoLists_CoverTheGuidePage_AndThe2DOnesAreLast()
        {
            var shared = new[] { "GuideToNearest", "GuideHideInCombat", "GuideStyle" };
            var shownScreen = GuideSettingKeys.Screen.Where(k => !SettingGroups.IsHidden(k));
            Assert.Equal(GuideSettingKeys.All, shared.Concat(GuideSettingKeys.World).Concat(shownScreen));
        }
    }
}
