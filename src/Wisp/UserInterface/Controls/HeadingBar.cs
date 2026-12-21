using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.12.19: the heading box at the top of each Wisp window tab, after the header of Blish HUD's own module settings page:
    // a slightly lighter translucent band the width of the tab, the title inset on the left, a thin darker line under it.
    // Numbers in Services/HeadingBarLayout. The title is a Label so a tab can still trim it and give it a tooltip (Here,
    // Story); a tab's own buttons sit over the band's right end as siblings added after it (later siblings take the mouse
    // first in Blish's Container), with RightReserve keeping the title clear of them.
    public class HeadingBar : Container
    {
        public static readonly Color Band = new Color(238, 233, 217) * 0.08f;

        public static readonly Color Line = Color.Black * 0.55f;

        private int rightReserve;

        public HeadingBar(Container parent, string text = null)
        {
            this.Title = new Label
            {
                Parent = this,
                Font = UiStyle.HeaderFont,
                VerticalAlignment = VerticalAlignment.Middle,
                Text = text ?? string.Empty,
            };

            UiStyle.ApplyTextPrimary(this.Title);

            this.Parent = parent;
            this.Location = new Point(0, 0);
            this.WidthSizingMode = SizingMode.Fill;
            // Fill only applies on the first update; start at the width it will give so a tab can measure the title now.
            this.Size = new Point(parent.ContentRegion.Width, HeadingBarLayout.Height);
        }

        public Label Title { get; }

        // Px kept free at the band's right end for the tab's own controls.
        public int RightReserve
        {
            get => this.rightReserve;
            set
            {
                this.rightReserve = value;
                this.LayoutTitle();
            }
        }

        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);
            this.LayoutTitle();
        }

        private void LayoutTitle()
        {
            if (this.Title is null)
            {
                return;
            }

            var box = HeadingBarLayout.TitleBox(this.Width, this.rightReserve);
            this.Title.Location = new Point(box.X, 0);
            this.Title.Size = new Point(box.Width, box.Height);
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            var line = HeadingBarLayout.Line;
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, 0, this.Width, line.Y), Band);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, line.Y, this.Width, line.Height), Line);
        }
    }
}
