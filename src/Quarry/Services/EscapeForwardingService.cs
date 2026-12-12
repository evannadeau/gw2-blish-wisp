using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework.Input;
using Quarry.Interfaces;
using Quarry.UserInterface.Windows;
using System;

namespace Quarry.Services
{
    public class EscapeForwardingService : IEscapeForwardingService
    {
        // Enabled only while there is a window to forward to, so Esc still reaches the game (main menu)
        // when the only thing open is a Quarry window that ignores it. While enabled, the binding blocks
        // Esc from the game the same way Blish does when it closes a window itself.
        private readonly KeyBinding escape = new KeyBinding(Keys.Escape)
        {
            BlockSequenceFromGw2 = true,
        };

        public EscapeForwardingService()
        {
            this.escape.Activated += this.Escape_Activated;
        }

        public void Update()
        {
            var shouldForward = TryGetForwardTarget(out _);

            if (this.escape.Enabled != shouldForward)
            {
                this.escape.Enabled = shouldForward;
            }
        }

        public void Dispose()
        {
            this.escape.Activated -= this.Escape_Activated;
            this.escape.Enabled = false;
        }

        private static bool IsQuarryWindow(IWindow window)
        {
            return window is AchievementTrackWindow || window is AchievementOverviewWindow || window is InspectorWindow;
        }

        // Mirrors Blish's own rule (topmost visible window, CanClose && CanCloseWithEscape), one step down:
        // only when the topmost window is a Quarry window set to ignore Esc.
        private static bool TryGetForwardTarget(out IWindow target)
        {
            target = null;

            if (!GameService.Overlay.CloseWindowOnEscape.Value)
            {
                return false;
            }

            // Runs every frame: single passes, no sorting or list allocation. Ties on z-index resolve to the
            // first window enumerated, matching the stable OrderByDescending this replaces.
            IWindow top = null;
            var topZ = 0;

            foreach (var window in WindowBase2.GetWindows())
            {
                if (!window.Visible)
                {
                    continue;
                }

                var z = WindowBase2.GetZIndex(window);

                if (top == null || z > topZ)
                {
                    top = window;
                    topZ = z;
                }
            }

            // Nothing to forward unless the topmost window is a Quarry window that ignores Esc. With the
            // default settings (every Esc toggle on) this always returns here.
            if (top == null || !IsQuarryWindow(top) || (top.CanClose && top.CanCloseWithEscape))
            {
                return false;
            }

            var targetZ = 0;

            foreach (var window in WindowBase2.GetWindows())
            {
                if (window == top || !window.Visible || !window.CanClose || !window.CanCloseWithEscape)
                {
                    continue;
                }

                var z = WindowBase2.GetZIndex(window);

                if (target == null || z > targetZ)
                {
                    target = window;
                    targetZ = z;
                }
            }

            return target != null;
        }

        private void Escape_Activated(object sender, EventArgs e)
        {
            if (TryGetForwardTarget(out var target))
            {
                target.Hide();
            }
        }
    }
}
