using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Interfaces;
using Wisp.Services;

namespace Wisp.UserInterface.Windows
{
    // 0.31.0 (docs/USAGE-STATS.md): "See what's sent": the last report as it was sent and the hour so far, or an example before there's a yes.
    // It shows what was so when it opened; a click on the button again shows it fresh.
    public class UsageReportWindow : WindowBase2
    {
        private const int WindowWidth = 560;
        private const int WindowHeight = 640;

        private static UsageReportWindow current;

        private UsageReportWindow(ITextureService textureService, string text)
        {
            this.ConstructWindow(textureService.GetRefTexture("window_blank.png"), new Rectangle(0, 0, WindowWidth, WindowHeight), new Rectangle(0, 30, WindowWidth, WindowHeight - 30));
            this.Title = UsageText.See;
            this.Parent = GameService.Graphics.SpriteScreen;
            this.CanClose = true;
            this.Id = "wisp_usagereport";
            this.Location = new Point((GameService.Graphics.SpriteScreen.Width - WindowWidth) / 2, (GameService.Graphics.SpriteScreen.Height - WindowHeight) / 3);

            var page = new Panel
            {
                Parent = this,
                Location = new Point(20, 25),
                Size = new Point(WindowWidth - 30, WindowHeight - 75),
                CanScroll = true,
            };

            var label = new Label
            {
                Parent = page,
                Width = page.Width - 30,
                AutoSizeHeight = true,
                VerticalAlignment = VerticalAlignment.Top,
                WrapText = true,
                Font = UiStyle.BodyFont,
                Text = text,
            };

            UiStyle.ApplyTextPrimary(label);
        }

        public static void Open(ITextureService textureService, UsageStats usage)
        {
            CloseCurrent();
            current = new UsageReportWindow(textureService, usage.WhatsSent());
            current.Show();
            current.BringWindowToFront();
        }

        // Called from Module.Unload too: the static would otherwise keep the window past the module's lifetime.
        public static void CloseCurrent()
        {
            current?.Dispose();
            current = null;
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
