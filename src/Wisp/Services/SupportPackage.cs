// 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): puts a report together: the diagnostics file with the player's answers in it, and the request
// that sends the same text. Pure, so the tests compile it.
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wisp.Services
{
    public sealed class SupportPackage
    {
        public const int Format = 1;

        // The server's limit, 300 KB for the finished JSON: a line break, a quote or a backslash takes two bytes in it.
        public const int MaxBytes = 300 * 1024;

        // An answer that was only one long token or address.
        private const string LeftOut = "(left out)";

        // Letters with an accent as they are: written as \u00eb they'd take three times the room.
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private SupportPackage(string file, byte[] body)
        {
            this.File = file;
            this.Body = body;
        }

        // What's saved on the PC, and what's in the request.
        public string File { get; }

        public byte[] Body { get; }

        // Uses up info: over the limit, the oldest log entries go, first those of the session before. The file says how many.
        public static SupportPackage Make(DiagnosticsInfo info, DiagnosticsRedactor redactor, string version, SupportAnswers answers, int maxBytes = MaxBytes)
        {
            // How to reach them is given on purpose.
            info.Answers = new SupportAnswers(
                Answer(answers.What, redactor),
                Answer(answers.Doing, redactor),
                SupportText.Clip(SupportText.Clean(answers.Contact), SupportText.MaxContact));

            while (true)
            {
                var file = DiagnosticsText.Build(info, redactor);
                var body = JsonSerializer.SerializeToUtf8Bytes(new Request { Wisp = version, What = info.Answers.What, Doing = info.Answers.Doing, Contact = info.Answers.Contact, File = file }, Json);
                var over = body.Length - maxBytes;

                if (over <= 0 || (Drop(info.PreviousLog, over) == 0 && Drop(info.CurrentLog, over) == 0))
                {
                    return new SupportPackage(file, body);
                }
            }
        }

        // Names are replaced first. After that a text as long as the box takes loses its end: it was probably cut there, maybe in a name.
        // So does one that's too long with the replacements in it.
        private static string Answer(string written, DiagnosticsRedactor redactor)
        {
            var text = redactor.Redact(SupportText.Clean(written));

            // One less: half an emoji at the end is dropped.
            if (text.Length == 0 || (written.Length < SupportText.MaxAnswer - 1 && text.Length <= SupportText.MaxAnswer))
            {
                return text;
            }

            text = DiagnosticsRedactor.WithoutEnd(SupportText.Clip(text, SupportText.MaxAnswer));
            return text.Length == 0 ? LeftOut : text;
        }

        private static int Drop(LogText log, int over) => log?.DropOldest(over, Size) ?? 0;

        // Of an entry in the request, without its quotes.
        private static int Size(string entry) => JsonSerializer.SerializeToUtf8Bytes(DiagnosticsText.WindowsLines(entry), Json).Length - 2;

        private sealed class Request
        {
            [JsonPropertyName("format")]
            public int Format { get; set; } = SupportPackage.Format;

            [JsonPropertyName("wisp")]
            public string Wisp { get; set; }

            [JsonPropertyName("what")]
            public string What { get; set; }

            [JsonPropertyName("doing")]
            public string Doing { get; set; }

            [JsonPropertyName("contact")]
            public string Contact { get; set; }

            [JsonPropertyName("file")]
            public string File { get; set; }
        }
    }
}
