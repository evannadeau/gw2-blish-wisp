using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;

namespace Wisp.UserInterface.Controls
{
    // 0.22.0: a button that asks first: the first click changes its text, a second one within a few seconds does it.
    public class ConfirmButton : StandardButton
    {
        private const double AskSeconds = 5;

        private readonly string question;
        private string text;
        private double askLeft;

        public ConfirmButton(string text, string question, Action confirmed)
        {
            this.text = text;
            this.question = question;
            this.Text = text;

            this.Click += (s, e) =>
            {
                if (!this.Enabled)
                {
                    return;
                }

                if (this.askLeft <= 0)
                {
                    this.askLeft = AskSeconds;
                    this.Text = this.question;
                    return;
                }

                this.Reset();
                confirmed();
            };
        }

        // 0.28.0: another text for the first click. A question that's being asked stays.
        public void SetText(string text)
        {
            this.text = text;
            this.Text = this.askLeft > 0 ? this.question : text;
        }

        public void Reset()
        {
            this.askLeft = 0;
            this.Text = this.text;
        }

        public override void DoUpdate(GameTime gameTime)
        {
            base.DoUpdate(gameTime);

            if (this.askLeft > 0 && (this.askLeft -= gameTime.ElapsedGameTime.TotalSeconds) <= 0)
            {
                this.Reset();
            }
        }
    }
}
