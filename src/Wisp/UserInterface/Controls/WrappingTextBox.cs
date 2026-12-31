using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.30.0: a text box of several lines that wraps. Blish's MultilineTextBox (1.0.0 to 1.3) doesn't: a long line runs out of it. It
    // doesn't scroll either; WantedHeight says how high it has to be for all of its text. Looks like Blish's.
    public class WrappingTextBox : TextInputBase
    {
        private const int PaddingX = 10;
        private const int PaddingY = 7;

        private readonly int fewestLines;
        private string wrappedText;
        private float wrappedWidth;
        private List<TextWrap.Line> wrapped;

        public WrappingTextBox(int fewestLines)
        {
            this.fewestLines = fewestLines;
            this._multiline = true;
        }

        public int WantedHeight => (Math.Max(this.Lines(this._text).Count, this.fewestLines) * this._font.LineHeight) + (2 * PaddingY);

        // A paste comes in on another thread, so each method works on the text it finds at its start.
        private List<TextWrap.Line> Lines(string text)
        {
            var width = Math.Max(this._size.X - (2 * PaddingX), 1);

            if (!ReferenceEquals(text, this.wrappedText) || width != this.wrappedWidth)
            {
                this.wrapped = TextWrap.Lines(text, width, this.MeasureStringWidth);
                this.wrappedText = text;
                this.wrappedWidth = width;
            }

            return this.wrapped;
        }

        protected override void MoveLine(int delta)
        {
            var text = this._text;
            var lines = this.Lines(text);
            var cursor = Math.Min(this._cursorIndex, text.Length);
            var from = TextWrap.LineOf(lines, cursor);
            var to = from + delta;

            this.UserSetCursorIndex(
                to < 0 ? 0
                : to >= lines.Count ? text.Length
                : TextWrap.IndexAt(text, lines[to], this.X(text, lines[from], cursor), this.MeasureStringWidth));
            this.UpdateSelectionIfShiftDown();
        }

        // Blish's go to the ends of the paragraph. With Ctrl they go to the ends of the text, as there.
        protected override void HandleHome(bool ctrlDown) => this.MoveTo(ctrlDown ? 0 : TextWrap.StartOfLine(this.Lines(this._text), this._cursorIndex));

        protected override void HandleEnd(bool ctrlDown) => this.MoveTo(ctrlDown ? this._text.Length : TextWrap.EndOfLine(this.Lines(this._text), this._cursorIndex));

        private void MoveTo(int index)
        {
            this.UserSetCursorIndex(index);
            this.UpdateSelectionIfShiftDown();
        }

        public override int GetCursorIndexFromPosition(int x, int y)
        {
            var text = this._text;
            var lines = this.Lines(text);
            var line = MathHelper.Clamp((y - PaddingY) / this._font.LineHeight, 0, lines.Count - 1);
            return TextWrap.IndexAt(text, lines[line], x - PaddingX, this.MeasureStringWidth);
        }

        protected override void UpdateScrolling()
        {
        }

        // From the start of the line to a place in the text; the line's end for a place after it.
        private float X(string text, TextWrap.Line line, int index)
            => this.MeasureStringWidth(text.Substring(line.Start, MathHelper.Clamp(index - line.Start, 0, line.Length)));

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            this.PaintBox(spriteBatch, bounds);

            var text = this._text;
            var lines = this.Lines(text);
            var height = this._font.LineHeight;

            if (text.Length == 0)
            {
                // The placeholder.
                this.PaintText(spriteBatch, new Rectangle(PaddingX, PaddingY, bounds.Width - (2 * PaddingX), height));
            }

            var from = Math.Min(this._selectionStart, this._selectionEnd);
            var to = Math.Max(this._selectionStart, this._selectionEnd);
            var cursor = Math.Min(this._cursorIndex, text.Length);
            var cursorLine = TextWrap.LineOf(lines, cursor);

            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var top = PaddingY + (i * height);

                if (line.Length > 0)
                {
                    spriteBatch.DrawStringOnCtrl(this, text.Substring(line.Start, line.Length), this._font, new Rectangle(PaddingX, top, bounds.Width - PaddingX, height), this._foreColor, false, false, 0, HorizontalAlignment.Left, VerticalAlignment.Top);
                }

                if (from < to && from < line.Start + line.Length && to > line.Start)
                {
                    var left = this.X(text, line, from);
                    this.PaintHighlight(spriteBatch, new Rectangle(PaddingX + (int)left - 1, top, (int)(this.X(text, line, to) - left), height - 1));
                }

                if (from == to && i == cursorLine)
                {
                    this.PaintCursor(spriteBatch, new Rectangle(PaddingX + (int)this.X(text, line, cursor) - 2, top + 2, 2, height - 4));
                }
            }
        }

        private void PaintBox(SpriteBatch spriteBatch, Rectangle bounds)
        {
            void Fill(int x, int y, int width, int height, float dark)
                => spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, y, width, height), Color.Black * dark);

            Fill(1, 1, bounds.Width - 2, bounds.Height - 2, 0.5f);
            Fill(1, 0, bounds.Width - 2, 2, 0.4f);
            Fill(1, bounds.Height - 2, bounds.Width - 2, 2, 0.4f);
            Fill(0, 1, 2, bounds.Height - 2, 0.4f);
            Fill(bounds.Width - 2, 1, 2, bounds.Height - 2, 0.4f);
        }
    }
}
