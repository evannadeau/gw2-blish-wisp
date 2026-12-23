using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Guide;

namespace Wisp.UserInterface.Controls
{
    // 0.17.0: a row of "dot + name" items, green when that thing is there, grey when it isn't, each with a tooltip saying
    // what is missing. Asks for the state again every second while it shows.
    public sealed class StatusDotsRow : Panel
    {
        private const double RefreshSeconds = 1.0;
        private const int ItemGap = 18;
        private const int RowHeight = 24;

        private readonly Func<IReadOnlyList<StatusItem>> read;
        private readonly List<Dot> dots;
        private double sinceRefresh;

        public StatusDotsRow(AsyncTexture2D dotTexture, Func<IReadOnlyList<StatusItem>> read, int width)
        {
            this.read = read;
            this.Size = new Point(width, RowHeight);

            var x = 4;
            this.dots = read().Select(item =>
            {
                var dot = new Dot(dotTexture, item) { Parent = this, Location = new Point(x, 0) };
                x += dot.Width + ItemGap;
                return dot;
            }).ToList();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            this.sinceRefresh += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.sinceRefresh < RefreshSeconds)
            {
                return;
            }

            this.sinceRefresh = 0;
            var items = this.read();
            for (var i = 0; i < this.dots.Count && i < items.Count; i++)
            {
                this.dots[i].Set(items[i]);
            }
        }

        private sealed class Dot : Control
        {
            private const int DotSize = 10;
            private const int TextLeft = DotSize + 6;
            private static readonly Color OnColor = new Color(120, 200, 120);

            private readonly AsyncTexture2D texture;
            private StatusItem item;

            public Dot(AsyncTexture2D texture, StatusItem item)
            {
                this.texture = texture;
                this.Size = new Point(TextLeft + (int)Math.Ceiling(UiStyle.BodyFont.MeasureString(item.Label).Width) + 2, RowHeight);
                this.Set(item);
            }

            public void Set(StatusItem value)
            {
                this.item = value;
                this.BasicTooltipText = value.Tooltip;
            }

            protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
            {
                if (this.texture != null)
                {
                    spriteBatch.DrawOnCtrl(this, this.texture, new Rectangle(0, (bounds.Height - DotSize) / 2, DotSize, DotSize), this.item.On ? OnColor : UiStyle.TextMuted);
                }

                spriteBatch.DrawStringOnCtrl(this, this.item.Label, UiStyle.BodyFont, new Rectangle(TextLeft, 0, bounds.Width - TextLeft, bounds.Height), this.item.On ? UiStyle.TextPrimary : UiStyle.TextMuted);
            }
        }
    }
}
