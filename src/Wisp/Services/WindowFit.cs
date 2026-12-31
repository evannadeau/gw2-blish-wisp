// Pure window background / height-fit / hide-reason logic for the Target List and the Inspector (0.12.8). No Blish or
// MonoGame types, so the test project compiles this file directly.
// The height-fit idea (window height = content + the frame read off the window, capped at a share of the screen) is
// adapted from Quarry PR #8 by Matsadura (MIT).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Wisp.Services
{
    // Blish shows an enum setting as a dropdown with the humanised member names; the Description gives the nice name
    // either way.
    public enum WindowBackgroundStyle
    {
        [Description("Textured")]
        Textured = 0,

        [Description("Black")]
        Black = 1,
    }

    public enum WindowHeightMode
    {
        [Description("Fit to content")]
        FitToContent = 0,

        [Description("Fixed")]
        Fixed = 1,
    }

    public static class WindowFit
    {
        // A fitted window never grows taller than this share of the screen; past it the content scrolls.
        public const double MaxScreenFraction = 0.85;

        // 0.12.10: slack added to the measured content so the panel's own scroll threshold is never crossed by a pixel
        // or two (the frame read off the window can lag a layout pass behind). Scales with the text size.
        public const int SafetyMarginPx = 8;

        public static int SafetyMargin(int scaledLinePx) => Math.Max(SafetyMarginPx, scaledLinePx / 2);

        // The scroll bar is wanted only when the content really is taller than the room it has.
        public static bool NeedsScroll(int contentHeight, int availableHeight) => contentHeight > availableHeight;

        public static int MaxHeight(int screenHeight) => (int)Math.Floor(Math.Max(screenHeight, 0) * MaxScreenFraction);

        // Outer window height for a content height: the content plus the frame around it (read off the window as
        // Size.Y - ContentRegion.Height), at least minHeight, at most the screen cap (but never below minHeight).
        public static int FitHeight(int contentHeight, int frameHeight, int minHeight, int screenHeight)
        {
            var cap = Math.Max(minHeight, MaxHeight(screenHeight));
            var wanted = Math.Max(contentHeight, 0) + Math.Max(frameHeight, 0);
            return Math.Max(minHeight, Math.Min(wanted, cap));
        }

        // 0.25.0 (docs/PROFILES-PAGE-DESIGN.md, "How tall the Target List gets"): a fitted Target List stops growing at a number of
        // rows and scrolls from there. 15 until the player drags the window to a maximum of their own.
        public const int DefaultMaxRows = 15;
        public const int MinRows = 3;

        // 0.26.0: on the resize corner, since a list that snaps back to its rows after a drag looks broken without a word about it.
        public static readonly string FitCornerTooltip = $"Fits your items. Drag to set the most rows it shows, double-click for {DefaultMaxRows}.";

        public static int ValidMaxRows(int saved) => Math.Max(saved, MinRows);

        // The room for the list. shown: the rows that show and the All characters heading, each with the gap under it. heading: that
        // heading's part of it, 0 without one; it comes on top of the rows. pitch: one row with its gap.
        public static int RowsHeight(int shown, int heading, int pitch, int maxRows)
            => Math.Max(Math.Min(shown, heading + (ValidMaxRows(maxRows) * pitch)), MinRows * pitch);

        // The maximum a drag of the bottom edge sets: the rows that had room before it plus what was dragged, to the nearest row.
        // Null for less than half a row, so changing the width doesn't set one by accident.
        public static int? DraggedMaxRows(double rowsBefore, int dragged, int pitch)
            => pitch <= 0 || Math.Abs(dragged) * 2 < pitch
                ? (int?)null
                : ValidMaxRows((int)Math.Round(rowsBefore + ((double)dragged / pitch), MidpointRounding.AwayFromZero));

        // Keep the top edge where it is unless the window would then run off the bottom (or the top).
        public static int ClampTop(int top, int height, int screenHeight)
            => Math.Max(0, Math.Min(top, screenHeight - height));

        // Height of a vertical stack: heights plus the padding between them and the outer padding top and bottom.
        public static int StackHeight(IEnumerable<int> childHeights, int betweenPadding, int outerPadding)
        {
            var heights = childHeights.Where(h => h > 0).ToList();
            var gaps = Math.Max(heights.Count - 1, 0) * betweenPadding;
            return heights.Sum() + gaps + (2 * outerPadding);
        }

        // A saved placement with its height kept: in Fit mode the window's own height must not become the stored
        // "fixed" height, so only position and width follow the window.
        public static PlacementFractions KeepHeight(PlacementFractions current, PlacementFractions stored)
            => stored.IsValid && stored.H > 0 ? new PlacementFractions(current.X, current.Y, current.W, stored.H) : current;
    }

    // The one in-combat rule every "hide in combat" setting uses (Target List, Inspector, guide wisp): hidden only
    // while the setting is on and the player is in combat. Hiding is visibility only; it never changes what is being
    // guided to, so the wisp comes back to the same target.
    public static class CombatRule
    {
        public static bool ShouldHide(bool settingOn, bool inCombat) => settingOn && inCombat;
    }

    // Who has hidden a window. A window is wanted visible only when no reason holds it, so the world-map rule and the
    // in-combat rule can overlap without one bringing a window back while the other still wants it hidden, and a
    // window the user closed (forgotten) is never brought back.
    public sealed class HideReasons<T>
    {
        private readonly HashSet<T> map = new HashSet<T>();
        private readonly HashSet<T> combat = new HashSet<T>();

        public bool IsHeldByMap(T window) => this.map.Contains(window);

        public bool IsHeldByCombat(T window) => this.combat.Contains(window);

        // True while any reason holds the window hidden, so the window's own Hidden handler must not dispose it.
        public bool IsHeld(T window) => this.map.Contains(window) || this.combat.Contains(window);

        public int Count => this.map.Count + this.combat.Count;

        public void HoldForMap(T window) => this.map.Add(window);

        public void HoldForCombat(T window) => this.combat.Add(window);

        // Drops the map hold; returns the windows no reason holds any more (to be shown, or to be passed to
        // HoldForCombat instead if combat wants them hidden). Only windows isAlive says are still around come back.
        public List<T> ReleaseMap(Func<T, bool> isAlive) => Release(this.map, this.combat, isAlive);

        public List<T> ReleaseCombat(Func<T, bool> isAlive) => Release(this.combat, this.map, isAlive);

        public void Forget(T window)
        {
            this.map.Remove(window);
            this.combat.Remove(window);
        }

        public void Clear()
        {
            this.map.Clear();
            this.combat.Clear();
        }

        private static List<T> Release(HashSet<T> releasing, HashSet<T> other, Func<T, bool> isAlive)
        {
            var back = releasing.Where(w => !other.Contains(w) && isAlive(w)).ToList();
            releasing.Clear();
            return back;
        }
    }
}
