using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using Wisp.Services;

namespace Wisp.UserInterface
{
    // 0.12.4: the Target List's placement method (0.12.3) for the Inspector and the Wisp window: saved as fractions
    // of the screen about a second after the last move or resize, clamped fully on-screen on load and when the
    // screen changes size. The maths lives in WindowPlacement/SaveDebouncer (unit-tested); this only wires them
    // to a window. The window forwards OnMoved/OnResized to NoteChanged and UpdateContainer to Update.
    public sealed class PlacementTracker
    {
        private const double SaveDelaySeconds = 1.0;

        private readonly WindowBase2 window;
        private readonly Point min;
        private readonly Point max;
        private readonly bool fixedSize;
        private readonly Action<PlacementFractions> commit;
        private readonly SaveDebouncer debouncer = new SaveDebouncer(SaveDelaySeconds);
        private PlacementFractions intent = PlacementFractions.Unknown;
        private bool applying;
        private bool tracking;
        private bool hooked;
        private double clock;
        private bool pendingApply;
        private PlacementFractions pendingSaved = PlacementFractions.Unknown;
        private PlacementFractions storedHeight = PlacementFractions.Unknown;

        // min/max <= 0 mean no limit. fixedSize keeps the window's current size and only places it.
        public PlacementTracker(WindowBase2 window, bool fixedSize, Point min, Point max, Action<PlacementFractions> commit)
        {
            this.window = window;
            this.fixedSize = fixedSize;
            this.min = min;
            this.max = max;
            this.commit = commit;
        }

        public bool Applying => this.applying;

        // 0.12.8: true while the window's height is following its content. Then a save carries position and width only
        // and the height stored from before (the fixed height the user set), so switching back to Fixed finds it.
        public Func<bool> HeightFollowsContent { get; set; }

        // Run a size or position change of our own (a height fit) without it counting as the user moving the window.
        public void RunAsOwnChange(Action change)
        {
            var was = this.applying;
            this.applying = true;
            try
            {
                change();
            }
            finally
            {
                this.applying = was;
            }
        }

        // Place the window from its saved fractions. With nothing saved (an older file) the window keeps its
        // default placement and is only pulled on-screen. Call once, after the window has its size.
        public void Apply(PlacementFractions saved)
        {
            var screen = GameService.Graphics.SpriteScreen.Size;

            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                // Screen not sized yet (minimised, loading): try again at the next screen resize.
                this.pendingSaved = saved;
                this.pendingApply = true;
                this.Hook();
                return;
            }

            this.pendingApply = false;
            this.intent = saved.IsValid ? saved : PlacementFractions.Unknown;
            this.storedHeight = this.intent;
            this.ApplyRect(this.Resolve(screen));
            this.debouncer.Cancel();
            this.tracking = true;

            this.Hook();
        }

        private void Hook()
        {
            if (!this.hooked)
            {
                this.hooked = true;
                GameService.Graphics.SpriteScreen.Resized += this.SpriteScreen_Resized;
            }
        }

        // Called from the window's OnMoved/OnResized.
        public void NoteChanged()
        {
            if (!this.tracking || this.applying)
            {
                return;
            }

            var screen = GameService.Graphics.SpriteScreen.Size;

            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var now = WindowPlacement.FractionsOf(new PixelRect(this.window.Location.X, this.window.Location.Y, this.window.Size.X, this.window.Size.Y), screen.X, screen.Y);

            if (this.HeightFollowsContent != null && this.HeightFollowsContent())
            {
                this.intent = WindowFit.KeepHeight(now, this.storedHeight);
            }
            else
            {
                this.intent = now;
                this.storedHeight = now;
            }

            this.debouncer.Notify(this.clock);
        }

        // Called from the window's UpdateContainer.
        public void Update(double elapsedSeconds)
        {
            this.clock += elapsedSeconds;

            if (this.debouncer.Poll(this.clock))
            {
                this.Commit();
            }
        }

        // Save a pending change now (window closing or being pinned).
        public void Flush()
        {
            if (this.debouncer.Pending)
            {
                this.debouncer.Cancel();
                this.Commit();
            }
        }

        // Flush, then stop following the window (it was pinned or is going away).
        public void Stop()
        {
            this.Flush();
            this.tracking = false;
            this.pendingApply = false;

            if (this.hooked)
            {
                this.hooked = false;
                GameService.Graphics.SpriteScreen.Resized -= this.SpriteScreen_Resized;
            }
        }

        private void Commit()
        {
            if (this.intent.IsValid)
            {
                this.commit?.Invoke(this.intent);
            }
        }

        private PixelRect Resolve(Point screen)
        {
            var size = this.window.Size;
            var rect = WindowPlacement.ResolveRect(this.intent, screen.X, screen.Y, this.min.X, this.min.Y, this.max.X, this.max.Y, this.fixedSize ? size.X : -1, this.fixedSize ? size.Y : -1);

            return rect ?? WindowPlacement.Clamp(new PixelRect(this.window.Location.X, this.window.Location.Y, size.X, size.Y), screen.X, screen.Y, Math.Min(this.min.X, size.X), Math.Min(this.min.Y, size.Y));
        }

        private void ApplyRect(PixelRect r)
        {
            this.applying = true;
            try
            {
                if (r.Width != this.window.Size.X || r.Height != this.window.Size.Y)
                {
                    this.window.Size = new Point(r.Width, r.Height);
                }

                if (r.X != this.window.Location.X || r.Y != this.window.Location.Y)
                {
                    this.window.Location = new Point(r.X, r.Y);
                }
            }
            finally
            {
                this.applying = false;
            }
        }

        // Resolution or windowed/fullscreen change: re-derive from the user's intent, not from the last clamped
        // pixels, so going back to the big screen restores the original spot.
        private void SpriteScreen_Resized(object sender, ResizedEventArgs e)
        {
            var screen = e.CurrentSize;

            if (this.pendingApply && WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                this.Apply(this.pendingSaved);
                return;
            }

            if (!this.tracking || !WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            this.ApplyRect(this.Resolve(screen));
        }
    }
}
