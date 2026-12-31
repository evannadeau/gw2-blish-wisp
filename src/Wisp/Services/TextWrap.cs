// 0.30.0: where the lines of a text box break. Blish's own multiline box doesn't wrap: a long line runs out of it. Pure, so the tests
// compile it; the box is WrappingTextBox.
using System;
using System.Collections.Generic;

namespace Wisp.Services
{
    public static class TextWrap
    {
        // No line in the window has more characters than this.
        private const int Longest = 400;

        // Soft: the text goes on in the next line without a line break of its own.
        public struct Line
        {
            public int Start;
            public int Length;
            public bool Soft;
        }

        // After a space where there is one, else in the middle of the word. Every character is in exactly one line, but a line break is in
        // none. There's always at least one line.
        public static List<Line> Lines(string text, float width, Func<string, float> measure)
        {
            var lines = new List<Line>();
            var from = 0;

            while (true)
            {
                var end = text.IndexOf('\n', from);
                var last = end < 0;
                end = last ? text.Length : end;

                while (true)
                {
                    var length = Fitting(text, from, end, width, measure);
                    var soft = from + length < end;
                    lines.Add(new Line { Start = from, Length = length, Soft = soft });
                    from += length;

                    if (!soft)
                    {
                        break;
                    }
                }

                if (last)
                {
                    return lines;
                }

                from = end + 1;
            }
        }

        private static int Fitting(string text, int from, int end, float width, Func<string, float> measure)
        {
            // The spaces at the end of a line may stick out.
            bool Fits(int length) => measure(text.Substring(from, length).TrimEnd(' ')) <= width;

            var all = end - from;
            if (all <= Longest && Fits(all))
            {
                return all;
            }

            // The most that fits; one character always goes.
            var fits = 1;
            var over = Math.Min(all, Longest) + 1;
            while (over - fits > 1)
            {
                var middle = (fits + over) / 2;
                if (Fits(middle))
                {
                    fits = middle;
                }
                else
                {
                    over = middle;
                }
            }

            if (fits >= all)
            {
                return all;
            }

            var space = text.LastIndexOf(' ', from + fits - 1, fits);
            return space >= from ? space - from + 1
                : fits > 1 && char.IsLowSurrogate(text[from + fits]) ? fits - 1
                : fits;
        }

        // The line a place in the text is in. Between two lines of one paragraph it's the second.
        public static int LineOf(IReadOnlyList<Line> lines, int index)
        {
            var line = 0;
            while (line + 1 < lines.Count && lines[line + 1].Start <= index)
            {
                line++;
            }

            return line;
        }

        // Where Home and End go: the ends of the line as it's seen.
        public static int StartOfLine(IReadOnlyList<Line> lines, int index) => lines[LineOf(lines, index)].Start;

        public static int EndOfLine(IReadOnlyList<Line> lines, int index) => End(lines[LineOf(lines, index)]);

        // The last place that's still in the line. Past the end of a soft one is the start of the next, so there it's one place back.
        private static int End(Line line) => line.Start + Math.Max(line.Soft ? line.Length - 1 : line.Length, 0);

        // The place in the text that's nearest to x in a line.
        public static int IndexAt(string text, Line line, float x, Func<string, float> measure)
        {
            var most = End(line) - line.Start;
            var before = 0f;

            for (var i = 0; i < most; i++)
            {
                var after = measure(text.Substring(line.Start, i + 1));
                if (x < (before + after) / 2)
                {
                    return line.Start + i;
                }

                before = after;
            }

            return End(line);
        }
    }
}
