// 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): the words of the Support tab and the limits of its form. Pure, so the tests compile it.
using System.Text;

namespace Wisp.Services
{
    // What the player wrote.
    public sealed class SupportAnswers
    {
        public SupportAnswers(string what = null, string doing = null, string contact = null)
        {
            this.What = what ?? string.Empty;
            this.Doing = doing ?? string.Empty;
            this.Contact = contact ?? string.Empty;
        }

        public string What { get; }

        public string Doing { get; }

        public string Contact { get; }
    }

    public static class SupportText
    {
        // The server's limits. A character is one of C#'s, so what fits here fits however the server counts.
        public const int MaxAnswer = 2000;
        public const int MaxContact = 100;

        public const string Heading = "REPORT A PROBLEM";
        public const string WhatLabel = "What happened?";
        public const string DoingLabel = "What were you doing?";
        public const string ContactLabel = "How can I reach you?";
        public const string ContactHint = "optional";
        public const string SentAlong = "Sent with your report: Wisp's log, settings and versions.";
        public const string NoNames = "No character or account names are sent.";
        public const string Submit = "Submit report";
        public const string SubmitTooltip = "Also in it: warnings and errors from Blish's log, the names and sizes of Wisp's files, and your Windows version and screen size.\nA copy stays on your PC, in wisp\\diagnostics.";
        public const string Sending = "Sending...";

        public static string Result(ReportResult result)
        {
            const string Kept = "It's saved on your PC, and you can try again.";

            switch (result.Outcome)
            {
                case ReportOutcome.Sent: return $"Sent. Your report number is {result.Number}.";
                case ReportOutcome.NotAccepted: return "Your report wasn't sent: the server didn't accept it. It's saved on your PC. You can change the text and try again.";
                case ReportOutcome.TooLarge: return "Your report wasn't sent: it's too large. It's saved on your PC. You can shorten the text and try again.";
                case ReportOutcome.TooManyToday: return "Your report wasn't sent: there were too many reports today. It's saved on your PC, and you can try again after 00:00 UTC.";
                case ReportOutcome.TooFast: return "Your report wasn't sent: the server is busy. It's saved on your PC, and you can try again in a minute.";
                case ReportOutcome.TooOld: return "Your report wasn't sent: this version of Wisp can't send reports any more. It's saved on your PC. Update Wisp, then you can try again.";
                case ReportOutcome.Unavailable: return "Your report wasn't sent: the server can't take reports right now. It's saved on your PC, and you can try again later.";
                case ReportOutcome.NoAnswer: return "Your report wasn't sent: the server took too long to answer. " + Kept;
                case ReportOutcome.NoConnection: return "Your report wasn't sent: Wisp couldn't reach the server. " + Kept;
                case ReportOutcome.BadAnswer: return "Your report wasn't sent: Wisp didn't understand the server's answer. " + Kept;
                case ReportOutcome.Stopped: return "Your report wasn't sent: Wisp was turned off. You can try again.";
                case ReportOutcome.NotMade: return "Your report wasn't sent: Wisp couldn't put it together. You can change the text and try again.";
                default: return "Your report wasn't sent: Wisp couldn't save it on your PC. You can try again.";
            }
        }

        // At most max characters, without half an emoji at the end.
        public static string Clip(string text, int max)
        {
            text = text ?? string.Empty;
            return text.Length <= max ? text : text.Substring(0, char.IsHighSurrogate(text[max - 1]) ? max - 1 : max);
        }

        // Lines end in \n, and there's nothing in it that can't be written as UTF-8.
        public static string Clean(string text)
        {
            text = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            var clean = new StringBuilder(text.Length);

            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    _ = clean.Append(text[i]).Append(text[++i]);
                }
                else
                {
                    _ = clean.Append(char.IsSurrogate(text[i]) ? '?' : text[i]);
                }
            }

            return clean.ToString();
        }
    }
}
