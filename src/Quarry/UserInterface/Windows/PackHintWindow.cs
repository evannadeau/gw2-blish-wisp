using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Quarry.Interfaces;

namespace Quarry.UserInterface.Windows
{
    // A small dialog that stays on screen until dismissed, used when a route can't be shown because its marker
    // pack isn't enabled in Pathing or Pathing itself isn't available (a screen notification is too brief and
    // easy to miss).
    public class PackHintWindow : WindowBase2
    {
        private const int WindowWidth = 420;
        private const int WindowHeight = 250;

        private static PackHintWindow current;

        private PackHintWindow(ITextureService textureService, string title, string text)
        {
            this.ConstructWindow(textureService.GetRefTexture("window_blank.png"), new Rectangle(0, 0, WindowWidth, WindowHeight), new Rectangle(0, 30, WindowWidth, WindowHeight - 30));
            this.Title = title;
            this.Parent = GameService.Graphics.SpriteScreen;
            this.CanClose = true;
            this.Id = "wisp_packhint";
            this.Location = new Point((GameService.Graphics.SpriteScreen.Width - WindowWidth) / 2, (GameService.Graphics.SpriteScreen.Height - WindowHeight) / 3);

            var message = new Label
            {
                Parent = this,
                Location = new Point(20, 45),
                Width = WindowWidth - 40,
                Height = 140,
                VerticalAlignment = VerticalAlignment.Top,
                WrapText = true,
                Font = UiStyle.BodyFont,
                Text = text,
            };

            UiStyle.ApplyTextPrimary(message);

            var ok = new StandardButton
            {
                Parent = this,
                Text = "OK",
                Width = 90,
                Location = new Point((WindowWidth - 90) / 2, WindowHeight - 60),
            };

            ok.Click += (s, e) => this.Hide();
        }

        public static void ShowFor(ITextureService textureService, string packName)
        {
            Open(textureService, "Marker pack not enabled", $"These pins come from \"{packName}\", which isn't enabled in Pathing.\n\nOpen Blish's Pathing marker pack list and turn it on to see them in the world.");
        }

        public static void ShowPathingUnavailable(ITextureService textureService)
        {
            Open(textureService, "Pathing not available", "Quarry can't reach Pathing, so it can't show this route in the world.\n\nOpen Blish's module list and check that Pathing is enabled. If it is, a Pathing update may have changed something Quarry relies on; check for a Quarry update.");
        }

        // Called from Module.Unload: the static would otherwise keep the window (and its textures) alive
        // past the module's lifetime.
        public static void CloseCurrent()
        {
            current?.Dispose();
            current = null;
        }

        private static void Open(ITextureService textureService, string title, string text)
        {
            current?.Dispose();
            current = new PackHintWindow(textureService, title, text);
            current.Show();
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            WindowBodyPainter.PaintBody(spriteBatch, this, WindowBodyPainter.BodyRegion(this), showLeftAccent: false);
            base.PaintBeforeChildren(spriteBatch, bounds);
        }

        protected override void DisposeControl()
        {
            if (current == this)
            {
                current = null;
            }

            base.DisposeControl();
        }
    }
}
