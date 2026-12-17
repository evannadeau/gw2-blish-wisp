using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Blish_HUD;
using Blish_HUD.Content;
using System.Collections.Generic;

namespace Wisp.Services
{
    // 0.8.7: the game shows a lock on an achievement you can't start yet ("To Unlock: ..."). The API says so
    // with the RequiresUnlock flag, and the account's record says when it has been unlocked.
    public static class AchievementLock
    {
        // Same rule HereService uses to skip such an achievement: flagged, and no record saying Unlocked.
        // (Unlocked is null for an achievement that can't be locked.) A finished one is never locked.
        public static bool IsLocked(bool requiresUnlock, bool? unlocked, bool done)
            => requiresUnlock && unlocked != true && !done;

        // 0.8.8: the one line a locked card shows. Expansion first, then prerequisites, then the achievement's own
        // locked_text. Null when nothing blocks it.
        public static string Reason(string missingExpansion, bool unmetPrerequisite, bool lockedByFlag, string lockedText)
        {
            if (!string.IsNullOrWhiteSpace(missingExpansion))
            {
                return missingExpansion.Trim() + " required";
            }

            if (unmetPrerequisite)
            {
                return "Prerequisites not met";
            }

            if (lockedByFlag)
            {
                return string.IsNullOrWhiteSpace(lockedText) ? "Locked" : "To unlock: " + lockedText.Trim();
            }

            return null;
        }

        // Blish's basic tooltip doesn't wrap, and locked_text can run to a sentence or two.
        public static string TooltipLine(string lockedText, int maxChars = 60)
        {
            if (string.IsNullOrWhiteSpace(lockedText))
            {
                return "Locked.";
            }

            var result = new System.Text.StringBuilder();
            var line = 0;
            foreach (var word in ("To unlock: " + lockedText.Trim()).Split(new[] { ' ', '\n' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                if (line > 0 && line + 1 + word.Length > maxChars)
                {
                    result.Append('\n');
                    line = 0;
                }
                else if (line > 0)
                {
                    result.Append(' ');
                    line++;
                }

                result.Append(word);
                line += word.Length;
            }

            return result.ToString();
        }

        // The lock is painted from rectangles (Wisp has no lock image, and the module's art isn't ours to
        // pull from the game): a shackle over a body with a keyhole. Pure so the shape can be checked.
        // Rectangles are in a 12 x 14 grid; scaled to the target size by Draw.
        public static IReadOnlyList<(Rectangle Rect, bool Hole)> Shape { get; } = new[]
        {
            (new Rectangle(3, 0, 6, 2), false),   // shackle top
            (new Rectangle(3, 2, 2, 4), false),   // shackle left
            (new Rectangle(7, 2, 2, 4), false),   // shackle right
            (new Rectangle(0, 6, 12, 8), false),  // body
            (new Rectangle(5, 8, 2, 3), true),    // keyhole
        };

        public const int GridWidth = 12;
        public const int GridHeight = 14;

        // Draws the lock inside box (kept to its aspect, centred), body in color and keyhole in hole.
        public static void Draw(SpriteBatch spriteBatch, Control control, Rectangle box, Color color, Color hole)
        {
            var scale = System.Math.Max(1, System.Math.Min(box.Width / GridWidth, box.Height / GridHeight));
            var left = box.X + ((box.Width - (GridWidth * scale)) / 2);
            var top = box.Y + ((box.Height - (GridHeight * scale)) / 2);

            foreach (var (rect, isHole) in Shape)
            {
                spriteBatch.DrawOnCtrl(control, ContentService.Textures.Pixel,
                    new Rectangle(left + (rect.X * scale), top + (rect.Y * scale), rect.Width * scale, rect.Height * scale),
                    isHole ? hole : color);
            }
        }
    }
}
