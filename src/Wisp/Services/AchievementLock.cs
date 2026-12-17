using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Blish_HUD;
using Blish_HUD.Content;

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

        // 0.8.10: the lock is drawn from the game's own art when it has loaded: GameAssetId below, fetched through
        // Blish's asset cache. That id is UNVERIFIED as the padlock the game draws on locked achievements; changing
        // it later is this one line. Until that texture has data (or if it never loads) the embedded ref/lock.png,
        // a 64 x 64 padlock drawn to match, is used. Both are set by the module at load.
        public const int GameAssetId = 733265;

        public static AsyncTexture2D GameIcon { get; set; }

        public static AsyncTexture2D Icon { get; set; }

        // The texture to draw right now, or null when neither has loaded. Checked at paint time, so the game's art
        // takes over on the first repaint after it arrives.
        public static AsyncTexture2D Current()
        {
            var game = GameIcon;

            if (game != null && game.HasTexture && game.Texture != null)
            {
                return game;
            }

            var fallback = Icon;
            return fallback != null && fallback.HasTexture ? fallback : null;
        }

        // Side of the square the lock is drawn in on a one-line row.
        public const int RowSize = 16;

        // Draws the lock centred in box, kept square. Nothing is drawn until the texture has loaded.
        public static void Draw(SpriteBatch spriteBatch, Control control, Rectangle box)
        {
            var icon = Current();

            if (icon == null)
            {
                return;
            }

            var side = System.Math.Min(box.Width, box.Height);
            spriteBatch.DrawOnCtrl(control, icon, new Rectangle(box.X + ((box.Width - side) / 2), box.Y + ((box.Height - side) / 2), side, side));
        }
    }
}
