using System;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TextTrimmerTests
    {
        private static readonly object Font = new object();

        // Letters of different widths, as in a real font.
        private static int Measure(string text)
        {
            var width = 0;

            foreach (var letter in text)
            {
                width += letter == '…' ? 9 : 3 + (letter % 7);
            }

            return width;
        }

        // The letter-by-letter search the Target List used until 0.24.0.
        private static string Slow(string name, int maxWidth)
        {
            if (Measure(name) <= maxWidth)
            {
                return name;
            }

            for (var length = name.Length - 1; length > 0; length--)
            {
                var candidate = name.Substring(0, length) + "…";

                if (Measure(candidate) <= maxWidth)
                {
                    return candidate;
                }
            }

            return "…";
        }

        [Theory]
        [InlineData("Go to Lornar's Pass +3 more maps")]
        [InlineData("Ab")]
        [InlineData("A")]
        public void Every_width_gives_what_the_old_search_gave_in_any_order(string text)
        {
            var trimmer = new TextTrimmer();
            var random = new Random(1);

            for (var i = 0; i < 2000; i++)
            {
                var width = random.Next(-5, 260);
                Assert.Equal(Slow(text, width), trimmer.Trim(Font, text, width, Measure));
            }
        }

        [Fact]
        public void The_same_text_and_width_is_measured_once()
        {
            var trimmer = new TextTrimmer();
            var measured = 0;
            int Count(string t)
            {
                measured++;
                return Measure(t);
            }

            var first = trimmer.Trim(Font, "A rather long achievement name", 60, Count);
            var after = measured;

            Assert.Equal(first, trimmer.Trim(Font, "A rather long achievement name", 60, Count));
            Assert.Equal(after, measured);
        }

        [Fact]
        public void Another_font_is_measured_again()
        {
            var trimmer = new TextTrimmer();
            _ = trimmer.Trim(Font, "Some name", 40, Measure);

            Assert.Equal("Some name", trimmer.Trim(new object(), "Some name", 40, _ => 1));
        }

        [Fact]
        public void Nothing_stays_nothing()
        {
            Assert.Equal(string.Empty, new TextTrimmer().Trim(Font, string.Empty, 10, Measure));
            Assert.Null(new TextTrimmer().Trim(Font, null, 10, Measure));
        }
    }
}
