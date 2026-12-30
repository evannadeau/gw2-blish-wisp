// 0.23.0 (docs/WHATS-NEW-DESIGN.md): the notes the Wisp window shows once after an update. Pure, so the tests compile it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public static class WhatsNew
    {
        // What fits on one row at the window's smallest width, and how many rows the note has.
        public const int MaxLineLength = 95;
        public const int MaxLines = 3;

        // Newest first. Only for something the player has to know about to find or use it; the changelog has the rest.
        public static readonly IReadOnlyList<Note> Notes = new[]
        {
            // One line, so the page itself still gets two when someone comes from before 0.24.0.
            new Note(
                "0.24.1",
                SettingGroups.ProfilesGroup,
                "New card icon: track for all characters. Drag the Target List's corner to set its longest size."),
            new Note(
                "0.24.0",
                SettingGroups.ProfilesGroup,
                "Each character can have its own Target List, plus one list for all. Off until you tick it.",
                "Pathing profiles: save what's on in Pathing under a name, and switch between them.",
                "Hide all, Hide story items and Restore are on the Profiles page now."),
        };

        public static string Latest => Notes[0].Version;

        // seen: the newest note the player has dismissed; null when they come from a version without notes.
        public static IReadOnlyList<Note> Unseen(string seen) => Unseen(Notes, seen);

        public static IReadOnlyList<Note> Unseen(IEnumerable<Note> notes, string seen)
            => Version.TryParse(seen, out var last) ? notes.Where(n => Version.Parse(n.Version) > last).ToList() : notes.ToList();

        // After several updates at once the newest lines win.
        public static IReadOnlyList<string> Lines(IEnumerable<Note> unseen) => unseen.SelectMany(n => n.Lines).Take(MaxLines).ToList();

        public sealed class Note
        {
            public Note(string version, string settingsGroup, params string[] lines)
            {
                this.Version = version;
                this.SettingsGroup = settingsGroup;
                this.Lines = lines;
            }

            public string Version { get; }

            // The Settings page its button opens; null for no button.
            public string SettingsGroup { get; }

            public IReadOnlyList<string> Lines { get; }
        }
    }
}
