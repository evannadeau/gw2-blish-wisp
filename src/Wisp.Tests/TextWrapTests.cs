using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TextWrapTests
    {
        // Every character is 1 wide.
        private static float Measure(string text) => text.Length;

        private static string[] Wrapped(string text, int width) => TextWrap.Lines(text, width, Measure).Select(l => text.Substring(l.Start, l.Length) + (l.Soft ? "~" : string.Empty)).ToArray();

        [Theory]
        [InlineData("", 10, new[] { "" })]
        [InlineData("one two", 10, new[] { "one two" })]
        [InlineData("one two three", 10, new[] { "one two ~", "three" })]
        [InlineData("one two  three", 8, new[] { "one two  ~", "three" })]
        [InlineData("one\n\ntwo\n", 10, new[] { "one", "", "two", "" })]
        [InlineData("abcdefghijkl", 5, new[] { "abcde~", "fghij~", "kl" })]
        [InlineData("ab abcdefghi", 5, new[] { "ab ~", "abcde~", "fghi" })]
        [InlineData("abc", 0, new[] { "a~", "b~", "c" })]
        public void Breaks(string text, int width, string[] expected) => Assert.Equal(expected, Wrapped(text, width));

        [Fact]
        public void EveryCharacterIsInOneLineAndNoneIsTooLong()
        {
            var text = string.Concat(Enumerable.Range(0, 400).Select(i => new string((char)('a' + (i % 26)), i % 17) + (i % 31 == 0 ? "\n" : " ")));
            var lines = TextWrap.Lines(text, 40, Measure);
            Assert.All(lines, l => Assert.InRange(text.Substring(l.Start, l.Length).TrimEnd(' ').Length, 0, 40));
            Assert.Equal(text.Replace("\n", string.Empty), string.Concat(lines.Select(l => text.Substring(l.Start, l.Length))));
            Assert.Equal(new string('x', 2000), string.Concat(TextWrap.Lines(new string('x', 2000), 5000, Measure).Select(l => new string('x', l.Length))));
        }

        [Fact]
        public void DoesntSplitAnEmoji() => Assert.Equal(new[] { "ab~", "\U0001F525c" }, Wrapped("ab\U0001F525c", 3));

        [Fact]
        public void FindsTheLineAndThePlaceInIt()
        {
            const string Text = "one two three\nfour";
            var lines = TextWrap.Lines(Text, 10, Measure);
            Assert.Equal(new[] { 0, 0, 1, 1, 2, 2 }, new[] { 0, 7, 8, 13, 14, 18 }.Select(i => TextWrap.LineOf(lines, i)));

            // To the right of a line that goes on: still in that line.
            Assert.Equal(7, TextWrap.IndexAt(Text, lines[0], 99, Measure));
            Assert.Equal(13, TextWrap.IndexAt(Text, lines[1], 99, Measure));
            Assert.Equal(16, TextWrap.IndexAt(Text, lines[2], 2.2f, Measure));
            Assert.Equal(14, TextWrap.IndexAt(Text, lines[2], -5, Measure));
        }

        // Home and End, then once more: they stay in the line that's seen.
        [Theory]
        [InlineData(4, 0, 7)]
        [InlineData(7, 0, 7)]
        [InlineData(8, 8, 13)]
        [InlineData(13, 8, 13)]
        [InlineData(15, 14, 18)]
        [InlineData(18, 14, 18)]
        public void HomeAndEndStayInTheLine(int index, int start, int end)
        {
            var lines = TextWrap.Lines("one two three\nfour", 10, Measure);
            Assert.Equal((start, end), (TextWrap.StartOfLine(lines, index), TextWrap.EndOfLine(lines, index)));
            Assert.Equal((start, end), (TextWrap.StartOfLine(lines, end), TextWrap.EndOfLine(lines, start)));
        }
    }
}
