using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.UserInterface.Controls
{
    // 1.1.0: a small icon for something an achievement gives, on a card and in the Inspector. Its tooltip says what; a click goes to
    // what it's on.
    public class BadgeIcon : Control
    {
        private const int Gap = 4;

        private readonly BadgePainter painter;

        private BadgeIcon(BadgePainter painter)
        {
            this.painter = painter;
        }

        public static int RowWidth(int count, int size) => count == 0 ? 0 : (count * size) + ((count - 1) * Gap);

        // Side by side from there on.
        public static IReadOnlyList<BadgeIcon> Build(Container parent, Badges badges, ITextureService textures, Point location, int size)
            => badges.Shown
                .Select((badge, index) => new BadgeIcon(new BadgePainter(badge.Picture, textures))
                {
                    Parent = parent,
                    Size = new Point(size, size),
                    Location = new Point(location.X + (index * (size + Gap)), location.Y),
                    BasicTooltipText = badge.Tooltip,
                })
                .ToList();

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) => this.painter.Draw(spriteBatch, this, bounds);
    }
}
