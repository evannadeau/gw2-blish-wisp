using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class WindowPlacementTests
    {
        private static ResolvedPlacement Resolve(PlacementFractions saved, int x, int y, int cw, int ch, int sw, int sh)
            => WindowPlacement.Resolve(saved, x, y, cw, ch, sw, sh, 40, 300, 300, 220, 150);

        [Fact]
        public void Fractions_RoundTripBetweenResolutions()
        {
            var f = WindowPlacement.FractionsOf(new PixelRect(960, 540, 480, 270), 1920, 1080);
            Assert.Equal(0.5, f.X, 6);
            Assert.Equal(0.5, f.Y, 6);
            var r = WindowPlacement.RectOf(f, 3840, 2160);
            Assert.Equal(1920, r.X);
            Assert.Equal(1080, r.Y);
            Assert.Equal(960, r.Width);
            Assert.Equal(540, r.Height);
        }

        [Fact]
        public void Fractions_UnusableScreenIsUnknown()
        {
            Assert.False(WindowPlacement.FractionsOf(new PixelRect(1, 1, 1, 1), 0, 0).IsValid);
        }

        [Fact]
        public void Resolve_PrefersFractions()
        {
            var p = Resolve(new PlacementFractions(0.25, 0.1, 0.2, 0.3), 5, 5, 999, 999, 2000, 1000);
            Assert.Equal(500, p.Rect.X);
            Assert.Equal(100, p.Rect.Y);
            Assert.Equal(400, p.Rect.Width);
            Assert.Equal(300, p.Rect.Height);
        }

        [Fact]
        public void Resolve_OldPixelFilesKeepTheirPosition()
        {
            var p = Resolve(PlacementFractions.Unknown, 1200, 300, 400, 500, 3840, 2160);
            Assert.Equal(1200, p.Rect.X);
            Assert.Equal(300, p.Rect.Y);
            Assert.Equal(400, p.Rect.Width);
            Assert.Equal(540, p.Rect.Height); // compact height + title bar
            Assert.Equal(1200.0 / 3840, p.Intent.X, 6);
        }

        [Fact]
        public void Resolve_NothingSavedCentresTheDefault()
        {
            var p = Resolve(PlacementFractions.Unknown, -1, -1, -1, -1, 2000, 1000);
            Assert.Equal(850, p.Rect.X);
            Assert.Equal(330, p.Rect.Y); // (1000 - 340) / 2
        }

        [Fact]
        public void Resolve_SmallerScreenClampsButKeepsIntent()
        {
            var p = Resolve(new PlacementFractions(0.9, 0.9, 0.2, 0.2), 0, 0, 0, 0, 1000, 1000);
            Assert.Equal(780, p.Rect.X); // widened to the 220 minimum, then 1000 - 220
            Assert.Equal(800, p.Rect.Y);
            Assert.Equal(0.9, p.Intent.X, 6);
        }

        [Fact]
        public void Clamp_OffRightEdge()
        {
            var r = WindowPlacement.Clamp(new PixelRect(1900, 100, 400, 300), 1920, 1080, 220, 150);
            Assert.Equal(1520, r.X);
            Assert.Equal(100, r.Y);
        }

        [Fact]
        public void Clamp_OffBottom()
        {
            var r = WindowPlacement.Clamp(new PixelRect(100, 1000, 400, 300), 1920, 1080, 220, 150);
            Assert.Equal(780, r.Y);
        }

        [Fact]
        public void Clamp_NegativeCoordinates()
        {
            var r = WindowPlacement.Clamp(new PixelRect(-50, -20, 400, 300), 1920, 1080, 220, 150);
            Assert.Equal(0, r.X);
            Assert.Equal(0, r.Y);
        }

        [Fact]
        public void Clamp_BiggerThanScreenShrinks()
        {
            var r = WindowPlacement.Clamp(new PixelRect(300, 300, 3000, 2000), 1920, 1080, 220, 150);
            Assert.Equal(0, r.X);
            Assert.Equal(0, r.Y);
            Assert.Equal(1920, r.Width);
            Assert.Equal(1080, r.Height);
        }

        [Fact]
        public void Clamp_InsideIsUntouched()
        {
            var r = WindowPlacement.Clamp(new PixelRect(100, 100, 400, 300), 1920, 1080, 220, 150);
            Assert.Equal(100, r.X);
            Assert.Equal(400, r.Width);
        }

        [Fact]
        public void ResolveRect_NothingSaved_IsNull()
        {
            Assert.Null(WindowPlacement.ResolveRect(PlacementFractions.Unknown, 3840, 2160, 100, 100, 0, 0));
            Assert.Null(WindowPlacement.ResolveRect(new PlacementFractions(0.1, 0.1, 0.1, 0.1), 50, 50, 100, 100, 0, 0));
        }

        [Fact]
        public void ResolveRect_FixedSize_UsesOnlyPosition()
        {
            var r = WindowPlacement.ResolveRect(new PlacementFractions(0.5, 0.25, 0.1, 0.1), 3840, 2160, 100, 100, 0, 0, 394, 576);
            Assert.True(r.HasValue);
            Assert.Equal(1920, r.Value.X);
            Assert.Equal(540, r.Value.Y);
            Assert.Equal(394, r.Value.Width);
            Assert.Equal(576, r.Value.Height);
        }

        [Fact]
        public void ResolveRect_FixedSize_OffScreenSlidesBack()
        {
            // Saved on a 4K screen at the far right, loaded on 1920x1080.
            var r = WindowPlacement.ResolveRect(new PlacementFractions(0.99, 0.99, 0.1, 0.1), 1920, 1080, 100, 100, 0, 0, 394, 576).Value;
            Assert.Equal(1920 - 394, r.X);
            Assert.Equal(1080 - 576, r.Y);
        }

        [Fact]
        public void ResolveRect_NegativeSavedIsPulledOnScreen()
        {
            var r = WindowPlacement.ResolveRect(new PlacementFractions(-0.05, -0.02, 0.2, 0.3), 2000, 1000, 100, 100, 0, 0).Value;
            Assert.Equal(0, r.X);
            Assert.Equal(0, r.Y);
        }

        [Fact]
        public void ResolveRect_ResizableIsLimitedByMinAndMax()
        {
            var big = WindowPlacement.ResolveRect(new PlacementFractions(0.1, 0.1, 0.9, 0.9), 3840, 2160, 900, 680, 1200, 1100).Value;
            Assert.Equal(1200, big.Width);
            Assert.Equal(1100, big.Height);
            var small = WindowPlacement.ResolveRect(new PlacementFractions(0.1, 0.1, 0.05, 0.05), 3840, 2160, 900, 680, 1200, 1100).Value;
            Assert.Equal(900, small.Width);
            Assert.Equal(680, small.Height);
        }

        [Fact]
        public void ResolveRect_FractionsSurviveResolutionChange()
        {
            var f = WindowPlacement.FractionsOf(new PixelRect(1000, 500, 1000, 800), 3840, 2160);
            var r = WindowPlacement.ResolveRect(f, 3840, 2160, 900, 680, 1200, 1100).Value;
            Assert.Equal(1000, r.X);
            Assert.Equal(500, r.Y);
            Assert.Equal(1000, r.Width);
        }

        [Fact]
        public void Debouncer_FiresOnceAfterQuiet()
        {
            var d = new SaveDebouncer(1.0);
            Assert.False(d.Poll(0));
            d.Notify(10.0);
            Assert.False(d.Poll(10.5));
            d.Notify(10.8);
            Assert.False(d.Poll(11.5)); // the burst restarted the wait
            Assert.True(d.Poll(11.8));
            Assert.False(d.Poll(12.5)); // only once
        }

        [Fact]
        public void Debouncer_CancelDrops()
        {
            var d = new SaveDebouncer(1.0);
            d.Notify(0);
            d.Cancel();
            Assert.False(d.Poll(5));
        }
    }
}
