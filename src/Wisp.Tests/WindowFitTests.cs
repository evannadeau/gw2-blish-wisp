using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class WindowFitTests
    {
        [Fact]
        public void FitHeightAddsTheFrameToTheContent()
            => Assert.Equal(541, WindowFit.FitHeight(400, 141, 200, 2160));

        [Fact]
        public void FitHeightNeverGoesBelowTheMinimum()
            => Assert.Equal(300, WindowFit.FitHeight(10, 141, 300, 2160));

        [Fact]
        public void FitHeightIsCappedAt85PercentOfTheScreen()
            => Assert.Equal(1836, WindowFit.FitHeight(5000, 141, 200, 2160));

        [Fact]
        public void TheCapNeverDropsBelowTheMinimumOnATinyScreen()
            => Assert.Equal(300, WindowFit.FitHeight(5000, 141, 300, 200));

        [Fact]
        public void NegativeInputsAreTreatedAsZero()
            => Assert.Equal(200, WindowFit.FitHeight(-50, -10, 200, 2160));

        [Fact]
        public void TheTopStaysPutWhenTheWindowFits()
            => Assert.Equal(100, WindowFit.ClampTop(100, 500, 2160));

        [Fact]
        public void TheTopSlidesUpWhenTheWindowWouldRunOffTheBottom()
            => Assert.Equal(1660, WindowFit.ClampTop(1800, 500, 2160));

        [Fact]
        public void TheTopIsNeverNegative()
            => Assert.Equal(0, WindowFit.ClampTop(-40, 500, 2160));

        [Fact]
        public void StackHeightCountsGapsAndOuterPadding()
            => Assert.Equal(20 + 30 + 40 + (2 * 8) + (2 * 10), WindowFit.StackHeight(new[] { 20, 30, 40 }, 8, 10));

        [Fact]
        public void StackHeightIgnoresInvisibleZeroHeightChildren()
            => Assert.Equal(20 + 30 + 8 + 20, WindowFit.StackHeight(new[] { 20, 0, 30 }, 8, 10));

        [Fact]
        public void KeepHeightKeepsPositionAndWidthButTheStoredHeight()
        {
            var kept = WindowFit.KeepHeight(new PlacementFractions(0.1, 0.2, 0.3, 0.9), new PlacementFractions(0.5, 0.5, 0.5, 0.4));
            Assert.Equal(0.1, kept.X);
            Assert.Equal(0.2, kept.Y);
            Assert.Equal(0.3, kept.W);
            Assert.Equal(0.4, kept.H);
        }

        [Fact]
        public void KeepHeightWithNothingStoredUsesTheCurrentHeight()
        {
            var current = new PlacementFractions(0.1, 0.2, 0.3, 0.9);
            Assert.Equal(0.9, WindowFit.KeepHeight(current, PlacementFractions.Unknown).H);
        }

        // The fitted rectangle, clamped, always stays on screen whatever the top was.
        [Theory]
        [InlineData(0, 100)]
        [InlineData(900, 1000)]
        [InlineData(2100, 1836)]
        public void AFittedWindowStaysOnScreen(int top, int height)
        {
            var y = WindowFit.ClampTop(top, height, 2160);
            Assert.InRange(y, 0, 2160 - height);
        }

        [Fact]
        public void TheEnumNamesAreNiceOnTheirDescriptions()
        {
            var fit = typeof(WindowHeightMode).GetField(nameof(WindowHeightMode.FitToContent)).GetCustomAttributes(typeof(System.ComponentModel.DescriptionAttribute), false);
            Assert.Equal("Fit to content", ((System.ComponentModel.DescriptionAttribute)fit.Single()).Description);
        }

        [Fact]
        public void TexturedAndFitAreTheDefaultsAndTheFirstMembers()
        {
            Assert.Equal(0, (int)WindowBackgroundStyle.Textured);
            Assert.Equal(0, (int)WindowHeightMode.FitToContent);
        }
    }

    public class HideReasonsTests
    {
        private static bool Alive(string _) => true;

        [Fact]
        public void CombatHoldReleasesTheWindowsItHid()
        {
            var r = new HideReasons<string>();
            r.HoldForCombat("a");
            r.HoldForCombat("b");
            Assert.Equal(new[] { "a", "b" }, r.ReleaseCombat(Alive).OrderBy(x => x).ToArray());
            Assert.Equal(0, r.Count);
        }

        [Fact]
        public void AWindowTheMapAlsoHoldsStaysHiddenWhenCombatEnds()
        {
            var r = new HideReasons<string>();
            r.HoldForCombat("a");
            r.HoldForMap("a");
            Assert.Empty(r.ReleaseCombat(Alive));
            Assert.True(r.IsHeld("a"));
            Assert.Equal(new[] { "a" }, r.ReleaseMap(Alive).ToArray());
        }

        [Fact]
        public void AWindowTheCombatAlsoHoldsStaysHiddenWhenTheMapCloses()
        {
            var r = new HideReasons<string>();
            r.HoldForMap("a");
            r.HoldForCombat("a");
            Assert.Empty(r.ReleaseMap(Alive));
            Assert.Equal(new[] { "a" }, r.ReleaseCombat(Alive).ToArray());
        }

        [Fact]
        public void AWindowClosedAndForgottenIsNotBroughtBack()
        {
            var r = new HideReasons<string>();
            r.HoldForCombat("a");
            r.HoldForCombat("b");
            r.Forget("a");
            Assert.Equal(new[] { "b" }, r.ReleaseCombat(Alive).ToArray());
        }

        [Fact]
        public void ADisposedWindowIsNotBroughtBack()
        {
            var r = new HideReasons<string>();
            r.HoldForCombat("a");
            r.HoldForCombat("b");
            Assert.Equal(new[] { "b" }, r.ReleaseCombat(w => w != "a").ToArray());
            Assert.Equal(0, r.Count);
        }

        [Fact]
        public void IsHeldGuardsTheHiddenHandlerForBothReasons()
        {
            var r = new HideReasons<string>();
            Assert.False(r.IsHeld("a"));
            r.HoldForCombat("a");
            Assert.True(r.IsHeld("a"));
            r.HoldForMap("b");
            Assert.True(r.IsHeld("b"));
        }
    }
}

namespace Wisp.Tests
{
    public class CombatRuleTests
    {
        [Theory]
        [InlineData(true, true, true)]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, false)]
        public void HidesOnlyWhenTheSettingIsOnAndInCombat(bool setting, bool inCombat, bool hidden)
            => Xunit.Assert.Equal(hidden, Wisp.Services.CombatRule.ShouldHide(setting, inCombat));
    }
}
