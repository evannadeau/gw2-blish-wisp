using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.12.19: the heading box at the top of each Wisp window tab, the width of the tab, the title inset on the left.
    // 0.12.20: drawn with the GW2 title-bar art the Target List and the Inspector show in their title bar (Blish's own
    // "titlebar-inactive" and "window-topright" textures, cut the way WindowBase2 cuts them; HeadingBarLayout.TitleArt).
    // 0.12.21: the left texture is scaled whole into the space left of the cap instead of cut off, so it fades out into
    // the cap rather than ending in a hard-edged dark box.
    // Numbers in Services/HeadingBarLayout. The title is a Label so a tab can still trim it and give it a tooltip (Here,
    // Story); a tab's own buttons sit over the band's right end as siblings added after it (later siblings take the mouse
    // first in Blish's Container), with RightReserve keeping the title clear of them.
    public class HeadingBar : Container
    {
        // Blish's own title-bar textures, the inactive (not hovered) pair WindowBase2 paints.
        private static readonly Texture2D ArtLeft = GameService.Content.GetTexture("titlebar-inactive");

        private static readonly Texture2D ArtRight = GameService.Content.GetTexture("window-topright");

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
            if (ArtLeft is null || ArtRight is null)
            {
                return;
            }

            var art = HeadingBarLayout.TitleArt(this.Width, ArtLeft.Width, ArtLeft.Height, ArtRight.Width, ArtRight.Height);
            Draw(spriteBatch, ArtLeft, art.LeftSrc, art.LeftDest);
            Draw(spriteBatch, ArtRight, art.RightSrc, art.RightDest);
        }

        private void Draw(SpriteBatch spriteBatch, Texture2D texture, (int X, int Y, int W, int H) src, (int X, int Y, int W, int H) dest)
        {
            if (src.W <= 0 || src.H <= 0 || dest.W <= 0 || dest.H <= 0)
            {
                return;
            }

            spriteBatch.DrawOnCtrl(this, texture, new Rectangle(dest.X, dest.Y, dest.W, dest.H), new Rectangle(src.X, src.Y, src.W, src.H));
        }
    }
}
