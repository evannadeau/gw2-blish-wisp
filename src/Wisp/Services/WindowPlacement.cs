// Pure placement maths for the Target List (0.12.3): screen-relative fractions, clamping on-screen, and a
// debouncer. No Blish or MonoGame types, so the test project compiles this file directly.
using System;

namespace Wisp.Services
{
    public readonly struct PixelRect
    {
        public PixelRect(int x, int y, int width, int height)
        {
            this.X = x;
            this.Y = y;
            this.Width = width;
            this.Height = height;
        }

        public int X { get; }
        public int Y { get; }
        public int Width { get; }
        public int Height { get; }
    }

    // A window's outer rectangle as fractions of the screen (top-left X/Y, then width/height). -1 = unknown.
    public readonly struct PlacementFractions
    {
        public PlacementFractions(double x, double y, double w, double h)
        {
            this.X = x;
            this.Y = y;
            this.W = w;
            this.H = h;
        }

        public static PlacementFractions Unknown => new PlacementFractions(-1, -1, -1, -1);

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }

        // A saved position is usable when X/Y are not the -1 sentinel and the size is positive. A window can be
        // dragged slightly off a screen edge, so X/Y may be a little negative; anything absurd is rejected.
        public bool IsValid => this.X > -2 && this.X < 2 && this.Y > -2 && this.Y < 2 && this.W > 0 && this.W <= 2 && this.H > 0 && this.H <= 2
            && !(this.X == -1 && this.Y == -1);
    }

    public readonly struct ResolvedPlacement
    {
        public ResolvedPlacement(PixelRect rect, PlacementFractions intent)
        {
            this.Rect = rect;
            this.Intent = intent;
        }

        // The on-screen rectangle to apply.
        public PixelRect Rect { get; }

        // The user's intended placement before clamping. Kept as the canonical value so a temporary small screen
        // (windowed, then back to full screen) does not permanently squash the window.
        public PlacementFractions Intent { get; }
    }

    // Keys for SetWindowPlacement (0.12.4).
    public static class WindowIds
    {
        public const string Inspector = "inspector";
        public const string Overview = "overview";
    }

    public static class WindowPlacement
    {
        public const int MinScreenPx = 100;

        public static bool IsUsableScreen(int screenW, int screenH) => screenW >= MinScreenPx && screenH >= MinScreenPx;

        public static double ToFraction(int px, int screenPx) => screenPx > 0 ? (double)px / screenPx : -1;

        public static int FromFraction(double fraction, int screenPx) => (int)Math.Round(fraction * screenPx);

        public static PlacementFractions FractionsOf(PixelRect r, int screenW, int screenH)
            => IsUsableScreen(screenW, screenH)
                ? new PlacementFractions(ToFraction(r.X, screenW), ToFraction(r.Y, screenH), ToFraction(r.Width, screenW), ToFraction(r.Height, screenH))
                : PlacementFractions.Unknown;

        public static PixelRect RectOf(PlacementFractions f, int screenW, int screenH)
            => new PixelRect(FromFraction(f.X, screenW), FromFraction(f.Y, screenH), FromFraction(f.W, screenW), FromFraction(f.H, screenH));

        // Pull a rectangle fully on-screen: shrink to the screen if bigger (never below the minimum unless the
        // screen itself is smaller), then slide it back inside. Negative coordinates and overhangs on any edge are fixed.
        public static PixelRect Clamp(PixelRect r, int screenW, int screenH, int minW, int minH)
        {
            var w = Math.Min(Math.Max(r.Width, minW), screenW);
            var h = Math.Min(Math.Max(r.Height, minH), screenH);
            var x = Math.Max(0, Math.Min(r.X, screenW - w));
            var y = Math.Max(0, Math.Min(r.Y, screenH - h));
            return new PixelRect(x, y, w, h);
        }

        // 0.12.4: the placement for a window with its own saved fractions (Inspector, main Wisp window).
        // Null when nothing usable is saved, so the caller keeps Blish's default placement. A fixed-size window
        // passes fixedW/fixedH and only its position comes from the fractions. maxW/maxH <= 0 mean no maximum.
        // The result is always fully on-screen.
        public static PixelRect? ResolveRect(PlacementFractions saved, int screenW, int screenH, int minW, int minH, int maxW, int maxH, int fixedW = -1, int fixedH = -1)
        {
            if (!saved.IsValid || !IsUsableScreen(screenW, screenH))
            {
                return null;
            }

            var raw = RectOf(saved, screenW, screenH);
            var w = fixedW > 0 ? fixedW : raw.Width;
            var h = fixedH > 0 ? fixedH : raw.Height;
            if (fixedW <= 0)
            {
                w = Math.Max(w, minW);
                w = maxW > 0 ? Math.Min(w, maxW) : w;
            }

            if (fixedH <= 0)
            {
                h = Math.Max(h, minH);
                h = maxH > 0 ? Math.Min(h, maxH) : h;
            }

            return Clamp(new PixelRect(raw.X, raw.Y, w, h), screenW, screenH, Math.Min(minW, w), Math.Min(minH, h));
        }

        // What to put on screen at load or after a resolution change.
        //   Fractions saved (0.12.3+)  -> use them against the current screen.
        //   Only old pixel fields       -> convert those pixels using the current screen, so existing users keep their spot.
        //   Nothing saved (-1)          -> centre the default size.
        // storedCompact* are the old pixel size of the content area; titleBarPx is added to get the outer height.
        public static ResolvedPlacement Resolve(
            PlacementFractions saved,
            int storedX,
            int storedY,
            int storedCompactW,
            int storedCompactH,
            int screenW,
            int screenH,
            int titleBarPx,
            int defaultW,
            int defaultCompactH,
            int minW,
            int minH)
        {
            PixelRect raw;
            if (saved.IsValid)
            {
                raw = RectOf(saved, screenW, screenH);
            }
            else
            {
                var w = storedCompactW > 0 ? storedCompactW : defaultW;
                var h = (storedCompactH > 0 ? storedCompactH : defaultCompactH) + titleBarPx;
                if (storedX == -1 || storedY == -1)
                {
                    raw = new PixelRect((screenW - w) / 2, (screenH - h) / 2, w, h);
                }
                else
                {
                    raw = new PixelRect(storedX, storedY, w, h);
                }
            }

            return new ResolvedPlacement(Clamp(raw, screenW, screenH, minW, minH), FractionsOf(raw, screenW, screenH));
        }
    }

    // Waits until changes stop for `delaySeconds`, then reports once. Driven by a caller-supplied clock
    // (the window's update loop), so it needs no timers and no threads.
    public sealed class SaveDebouncer
    {
        private readonly double delaySeconds;
        private double lastChange;
        private bool pending;

        public SaveDebouncer(double delaySeconds) => this.delaySeconds = delaySeconds;

        public bool Pending => this.pending;

        public void Notify(double now)
        {
            this.lastChange = now;
            this.pending = true;
        }

        public void Cancel() => this.pending = false;

        // True exactly once per burst of Notify calls, after the quiet period.
        public bool Poll(double now)
        {
            if (!this.pending || now - this.lastChange < this.delaySeconds)
            {
                return false;
            }

            this.pending = false;
            return true;
        }
    }
}
