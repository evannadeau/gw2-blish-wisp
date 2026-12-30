using System;
using System.Collections.Generic;

namespace Wisp.Services
{
    // 0.24.1: "a long name…" cut to a width, and the cuts kept. Every row of the Target List has two, and measuring them again letter
    // by letter on each refresh was most of what a visible row cost. Blish-free: the caller gives the font and how to measure in it.
    // Main thread only.
    public sealed class TextTrimmer
    {
        private const string Ellipsis = "…";

        // Far more than a list shows; past it, start over rather than keep every name ever shown.
        private const int MaxKept = 2000;

        private readonly Dictionary<(object Font, string Text), Cut> cuts = new Dictionary<(object, string), Cut>();

        // Right for any width from From up to, but not including, Below.
        private readonly struct Cut
        {
            public Cut(string text, int from, int below)
            {
                this.Text = text;
                this.From = from;
                this.Below = below;
            }

            public string Text { get; }

            public int From { get; }

            public int Below { get; }
        }

        // The whole text when it fits, else the longest start of it that fits with an ellipsis, else the ellipsis alone.
        public string Trim(object font, string text, int maxWidth, Func<string, int> measure)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            if (this.cuts.TryGetValue((font, text), out var kept) && maxWidth >= kept.From && maxWidth < kept.Below)
            {
                return kept.Text;
            }

            if (this.cuts.Count >= MaxKept)
            {
                this.cuts.Clear();
            }

            var cut = Find(text, maxWidth, measure);
            this.cuts[(font, text)] = cut;
            return cut.Text;
        }

        private static Cut Find(string text, int maxWidth, Func<string, int> measure)
        {
            var whole = measure(text);

            if (whole <= maxWidth)
            {
                return new Cut(text, whole, int.MaxValue);
            }

            // fits: the longest length known to fit (0: only the ellipsis). tooLong: the shortest known not to.
            var fits = 0;
            var fitsWidth = int.MinValue;
            var tooLong = text.Length;
            var tooLongWidth = whole;

            while (tooLong - fits > 1)
            {
                var length = (fits + tooLong) / 2;
                var width = measure(text.Substring(0, length) + Ellipsis);

                if (width <= maxWidth)
                {
                    fits = length;
                    fitsWidth = width;
                }
                else
                {
                    tooLong = length;
                    tooLongWidth = width;
                }
            }

            // The whole text can be narrower than the text less a letter with its ellipsis, so it bounds the width too.
            return new Cut(text.Substring(0, fits) + Ellipsis, fitsWidth, Math.Min(tooLongWidth, whole));
        }
    }
}
