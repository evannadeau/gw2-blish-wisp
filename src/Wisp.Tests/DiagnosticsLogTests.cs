using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Every name here is made up.
    public class DiagnosticsLogTests
    {
        private static readonly DiagnosticsRedactor Nobody = new DiagnosticsRedactor(null);

        private static bool Own(string logger) => logger.StartsWith("Blish_HUD.", StringComparison.Ordinal);

        private static string Line(string level, string logger, string message) => $"21:01:42.1220 -06:00 | {level,-5} | {logger} | {message}\r\n";

        private static string Written(string log, DiagnosticsRedactor redactor = null, int limit = 100000)
            => DiagnosticsLog.Select(DiagnosticsLog.Parse(log), redactor ?? Nobody, Own, limit).ToString();

        [Fact]
        public void ParsesBothTimeFormatsAndKeepsAnExceptionWithItsLine()
        {
            var entries = DiagnosticsLog.Parse("Blish HUD v1.0.0\r\n21:01:42.1220 | INFO  | A.B | one | two\r\n" + Line("WARN", "C.D", "three") + "System.Exception: four\r\n   at E.F()\r\n");
            Assert.Equal(new[] { "one | two", "three" }, entries.Select(e => e.Message));
            Assert.Equal(new[] { "System.Exception: four", "   at E.F()" }, entries[1].More);
            Assert.Equal("WARN", entries[1].Level);
            Assert.Equal("21:01:42.1220 -06:00", entries[1].Time);
        }

        [Fact]
        public void LeavesOutWhatAsyncCodeAddsToAStackTrace()
        {
            var log = Line("WARN", "Wisp.Module", "x") + "System.Exception: y\r\n   at A.B()\r\n--- End of stack trace from previous location where exception was thrown ---\r\n"
                + "   at System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw()\r\n   at System.Runtime.CompilerServices.TaskAwaiter.HandleNonSuccessAndDebuggerNotification(Task task)\r\n   at C.D()\r\n";
            Assert.Equal(new[] { "System.Exception: y", "   at A.B()", "   at C.D()" }, DiagnosticsLog.Parse(log)[0].More);
        }

        [Fact]
        public void ALineStillBeingWrittenIsLeftOut()
        {
            Assert.Single(DiagnosticsLog.Parse(Line("INFO", "Wisp.Module", "whole") + "21:01:43.0000 -06:00 | INFO  | Wisp.Module | hello Tar"));
            Assert.Empty(DiagnosticsLog.Parse("21:01:43.0000 | INFO"));
            Assert.Empty(DiagnosticsLog.Parse(null));
        }

        [Fact]
        public void KeepsWispAndEveryWarningAndError()
        {
            var text = Written(Line("INFO", "Wisp.Module", "w1") + Line("DEBUG", "Wisp.Guide.X", "w2") + Line("INFO", "Blish_HUD.X", "b1") + Line("WARN", "Blish_HUD.X", "b2") + Line("ERROR", "Other.X", "o1") + Line("FATAL", "Blish_HUD.X", "b3") + Line("INFO", "Wispy.X", "no"));
            Assert.Contains("| w1", text);
            Assert.Contains("| w2", text);
            Assert.Contains("| b2", text);
            Assert.Contains("| b3", text);
            Assert.Contains("| ERROR | Other.X | ", text);
            Assert.DoesNotContain("b1", text);
            Assert.DoesNotContain("| no", text);
            Assert.Equal("(nothing)\n", Written(string.Empty));
        }

        [Fact]
        public void FindsNamesInTheLinesThatListThem()
        {
            var characters = new List<string>();
            var accounts = new List<string>();
            var log = Line("INFO", "Blish_HUD.Gw2WebApiService", "Associated API key \"Sample Player.1234\" with characters: \"Tarn Ashfall, Zoë Vale\"")
                + Line("INFO", "Blish_HUD.Gw2WebApiService", "Could not find registered API key associated with character \"Mira\"")
                + Line("WARN", "Blish_HUD.Gw2WebApiService", "Failed to get list of associated characters for API key \"Other.4321\".")
                + Line("DEBUG", "Blish_HUD.Gw2WebApiService", "Associated key 0123 with user Orrin Vale.")
                + Line("INFO", "Wisp.Module", "Story: character changed ('(none)' -> 'Bram').")
                + Line("INFO", "Wisp.Module", "Story: pruned saved story state for 2 character(s) no longer on the account: Old One, Old Two.")
                + Line("INFO", "Other.X", "Story: character changed ('no' -> 'no').");
            DiagnosticsLog.FindNames(DiagnosticsLog.Parse(log), characters, accounts);
            Assert.Equal(new[] { "Tarn Ashfall", "Zoë Vale", "Mira", "Orrin Vale", "Bram", "Old One", "Old Two" }, characters);
            Assert.Equal(new[] { "Sample Player.1234", "Other.4321" }, accounts);
        }

        [Fact]
        public void ANameSeenLaterIsReplacedInEarlierLines()
        {
            var log = Line("WARN", "Wisp.Module", "Tarn Ashfall early") + Line("INFO", "Wisp.Module", "Story: character changed ('(none)' -> 'Tarn Ashfall').");
            var characters = new List<string>();
            DiagnosticsLog.FindNames(DiagnosticsLog.Parse(log), characters, new List<string>());
            var text = Written(log, new DiagnosticsRedactor(characters));
            Assert.Contains("Character 1 early", text);
            Assert.DoesNotContain("Tarn", text);
        }

        [Fact]
        public void TextOfAnotherModuleIsLeftOutButItsErrorAndCodeStay()
        {
            var log = Line("ERROR", "Other.Chat", "Mira Unknown said hi")
                + "Other.ChatException: Mira Unknown is away ---> System.IO.IOException: Mira Unknown\r\n   at Other.Chat.Run() in C:\\Users\\builder\\Chat.cs:line 5\r\nMira Unknown\r\n";
            var text = Written(log);
            Assert.DoesNotContain("Mira", text);
            Assert.DoesNotContain("builder", text);
            Assert.Contains("| Other.Chat | " + DiagnosticsLog.LeftOut + "\nOther.ChatException\n   at Other.Chat.Run() in (home folder)\\Chat.cs:line 5\n", text);
        }

        [Theory]
        [InlineData("No data for player Mira Unknown")]
        [InlineData("Guild Example Guild not found")]
        [InlineData("invited Some One.4321")]
        public void InDoubtBlishsOwnTextIsLeftOutToo(string message)
        {
            Assert.Contains(DiagnosticsLog.LeftOut, Written(Line("WARN", "Blish_HUD.X", message)));
            Assert.Contains(DiagnosticsLog.LeftOut, Written(Line("WARN", "Blish_HUD.X", "failed") + "System.Exception: " + message + "\r\n"));
        }

        // What was copied, or sent in the game's chat. Blish logs it when that fails.
        [Theory]
        [InlineData("Failed to set clipboard text to Mira Unknown!")]
        [InlineData("Failed to send message hi Mira Unknown")]
        [InlineData("Failed to paste Mira Unknown")]
        public void WhatThePlayerCopiedOrWroteIsLeftOut(string message)
        {
            var text = Written(Line("WARN", "Blish_HUD.X", message + "\nMira Unknown again") + "System.Exception: broken\r\n   at Blish_HUD.X.Run()\r\n");
            Assert.DoesNotContain("Mira", text);
            Assert.Contains(DiagnosticsLog.LeftOut + "\nSystem.Exception\n   at Blish_HUD.X.Run()\n", text);
        }

        [Fact]
        public void TheOldestEntriesGoFirst()
        {
            var log = new LogText(new[] { "one\n", "two\n", "three\n" }, 4);
            Assert.Equal("(4 older entries left out)\none\ntwo\nthree\n", log.ToString());
            Assert.Equal(8, log.DropOldest(5, e => e.Length));
            Assert.Equal("(6 older entries left out)\nthree\n", log.ToString());
            Assert.Equal(6, log.DropOldest(100, e => e.Length));
            Assert.Equal("(7 older entries left out)\n", log.ToString());
            Assert.Equal(0, log.DropOldest(100, e => e.Length));
        }

        [Fact]
        public void CodeInAStackTraceIsNoReasonToLeaveTheTextOut()
        {
            var text = Written(Line("WARN", "Blish_HUD.X", "failed") + "System.Exception: broken\r\n   at Blish_HUD.Gw2Mumble.Character.Run(Player player)\r\n");
            Assert.Contains("| failed\nSystem.Exception: broken\n", text);
        }

        [Fact]
        public void BlishsLineAboutAKeyStaysWithTheNamesReplaced()
        {
            var log = Line("WARN", "Blish_HUD.Gw2WebApiService", "Failed to get list of associated characters for API key \"Sample Player.1234\".");
            Assert.Contains("characters for API key \"(account)\".", Written(log, new DiagnosticsRedactor(null, new[] { "Sample Player.1234" })));
        }

        [Fact]
        public void TheNewestEntriesAreKept()
        {
            var text = Written(string.Concat(Enumerable.Range(0, 100).Select(i => Line("INFO", "Wisp.Module", "entry " + i + "."))), limit: 600);
            Assert.InRange(text.Length, 300, 700);
            Assert.Contains("entry 99.", text);
            Assert.DoesNotContain("entry 1.", text);
            Assert.Matches(@"^\(\d+ older entries left out\)\n", text);
            Assert.True(text.IndexOf("entry 98.", StringComparison.Ordinal) < text.IndexOf("entry 99.", StringComparison.Ordinal));
        }

        [Fact]
        public void OneEntryIsShortenedAfterReplacing()
        {
            var text = Written(Line("INFO", "Wisp.Module", new string('.', DiagnosticsLog.EntryLimit - 4) + " Tarn Ashfall"), new DiagnosticsRedactor(new[] { "Tarn Ashfall" }));
            Assert.DoesNotContain("Tar", text);
            Assert.Contains("the rest of this entry is left out", text);
            Assert.True(Written(Line("INFO", "Wisp.Module", "x") + string.Concat(Enumerable.Repeat("   at A.B()\r\n", 500))).Split('\n').Length <= DiagnosticsLog.EntryLines + 2);
        }

        [Fact]
        public void FindsThisSessionAndTheOneBefore()
        {
            var files = new[] { "blishhud.20260102-100000.log", "blishhud.20260103-100001.log", "blishhud.20260103-100001.10.log", "blishhud.20260103-100001.2.log", "blishhud.20260101-100000.log", "other.log" };
            var (current, previous) = DiagnosticsLog.Sessions(files, new DateTime(2026, 1, 3, 10, 0, 0));
            Assert.Equal(new[] { "blishhud.20260103-100001.2.log", "blishhud.20260103-100001.10.log", "blishhud.20260103-100001.log" }, current);
            Assert.Equal(new[] { "blishhud.20260102-100000.log" }, previous);

            // A second Blish that closed at once left the newest file.
            (current, _) = DiagnosticsLog.Sessions(files, new DateTime(2026, 1, 2, 9, 59, 59));
            Assert.Equal(new[] { "blishhud.20260102-100000.log" }, current);

            // Older than any start time: the newest.
            (current, _) = DiagnosticsLog.Sessions(files, new DateTime(2026, 2, 1));
            Assert.Equal(3, current.Count);

            (current, previous) = DiagnosticsLog.Sessions(new string[0], DateTime.Now);
            Assert.Empty(current);
            Assert.Empty(previous);
        }
    }
}
