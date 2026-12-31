using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.28.0 (docs/PROFILES-PAGE-DESIGN.md): what the Pathing half of the Profiles page shows, and when. Blish-free, so the test
    // project links it; PathingProfilePanel only draws.
    public static class PathingProfilePage
    {
        public const string Waiting = "Starts with the character you play next.";

        public const int Indent = 25;
        public const int Gap = 6;

        // Kept free at the right edge, as in CharacterListsPanel.
        public const int RightMargin = 4;
        private const int NameWidth = 150;
        private const int MinProfileWidth = 150;
        private const int MinButtonWidth = 100;
        private const int MaxButtonWidth = 150;

        public sealed class Row
        {
            public Row(bool isYou, string character, string profile)
            {
                this.IsYou = isYou;
                this.Character = character;
                this.Profile = profile;
            }

            public bool IsYou { get; }

            public string Character { get; }

            // The profile it used last; null when that isn't known.
            public string Profile { get; }

            public string Label => this.IsYou ? $"{this.Character} (you)" : this.Character;
        }

        // You first, then the others by name. live is whose changes are on in Pathing, which isn't you while Wisp waits to switch;
        // playing is null at character select. characters: by name, the name of the profile each used last.
        public static IReadOnlyList<Row> Rows(string playing, string live, IEnumerable<KeyValuePair<string, string>> characters)
        {
            var all = characters.ToList();
            var you = string.IsNullOrWhiteSpace(playing) ? live : playing;

            return new[] { new Row(true, you, all.FirstOrDefault(c => c.Key == you).Value) }
                .Concat(all.Where(c => c.Key != you).OrderBy(c => c.Key, StringComparer.CurrentCultureIgnoreCase).Select(c => new Row(false, c.Key, c.Value)))
                .ToList();
        }

        public readonly struct Parts
        {
            public Parts(bool waiting, bool characters, bool newCharacters, bool picker)
            {
                this.Waiting = waiting;
                this.Characters = characters;
                this.NewCharacters = newCharacters;
                this.Picker = picker;
            }

            // The line for "turned on, and no character yet".
            public bool Waiting { get; }

            public bool Characters { get; }

            public bool NewCharacters { get; }

            // The dropdown, Rename and Delete.
            public bool Picker { get; }
        }

        public static Parts Show(bool perCharacter, bool hasLiveCharacter, int profiles)
            => new Parts(perCharacter && !hasLiveCharacter, perCharacter && hasLiveCharacter, perCharacter && profiles > 1, profiles > 1);

        // After the profile's name in your row. Null: not counted yet.
        public static string Changes(int? count)
            => count is null ? string.Empty : count == 0 ? ", no changes" : count == 1 ? ", 1 change" : $", {count:#,0} changes";

        // Around the profile's name, which is trimmed when it's long.
        public static (string Before, string After) TurnOffQuestion(int? count)
            => (count == 1 ? "Your 1 change becomes part of " : count > 0 ? $"Your {count:#,0} changes become part of " : "Your changes become part of ", ", for everyone:");

        // Across a row: the name, the profile, and your two buttons. The buttons get what's spare first, then the profile.
        public static (int Profile, int ProfileWidth, int Add, int Back, int ButtonWidth) Columns(int width)
        {
            var profile = Indent + NameWidth;
            var button = Math.Max(MinButtonWidth, Math.Min(MaxButtonWidth, (width - RightMargin - profile - MinProfileWidth - (2 * Gap)) / 2));
            var back = width - RightMargin - button;
            var add = back - Gap - button;
            return (profile, Math.Max(add - Gap - profile, 0), add, back, button);
        }

        // The one line at the bottom: what was said last, by the profiles or by the Hide buttons.
        public sealed class LastLine
        {
            private string profiles;
            private string hide;

            public string Text { get; private set; }

            // Each one's last result. A swap clears the Hide buttons' own.
            public void See(string profiles, string hide)
            {
                if (hide != this.hide)
                {
                    this.hide = hide;
                    this.Text = hide ?? profiles;
                }

                if (profiles != this.profiles)
                {
                    this.profiles = profiles;
                    this.Text = profiles;
                }
            }

            // The answer to a click, also when it's the same as last time.
            public void Say(string text) => this.Text = text ?? this.Text;
        }
    }
}
