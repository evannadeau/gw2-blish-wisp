using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    // 0.6.0: which of a story's achievements belong to which of its quests. The API has no link, so this
    // is by text: the quest's name as a whole phrase in the achievement's name, description or
    // requirement. Free of Blish types so it can be exercised outside Blish.
    public static class StoryQuestMatch
    {
        // Under this length, or a single word, a bare mention is too weak ("a Dragonsblood shield" is not
        // the quest "Dragonsblood"): the text has to name it as a mission.
        private const int PlainPhraseLength = 10;

        // Shorter names are never matched.
        private const int MinNameLength = 4;

        // Quest id -> its achievement ids, in the order given; quests with none are left out.
        public static Dictionary<int, List<int>> Match(
            IEnumerable<(int Id, string Name)> quests,
            IEnumerable<(int Id, string Name, string Description, string Requirement)> achievements)
        {
            var list = achievements.ToList();
            var result = new Dictionary<int, List<int>>();
            foreach (var quest in quests)
            {
                var matched = list.Where(a => Mentions(quest.Name, a.Name, a.Description, a.Requirement)).Select(a => a.Id).Distinct().ToList();
                if (matched.Count > 0)
                {
                    result[quest.Id] = matched;
                }
            }

            return result;
        }

        public static bool Mentions(string questName, string name, string description, string requirement)
        {
            var quest = Clean(questName).Trim('"').Trim();
            if (quest.Length < MinNameLength)
            {
                return false;
            }

            var text = string.Join("\n", Clean(name), Clean(description), Clean(requirement));
            var phrase = @"(?<!\w)" + Regex.Escape(quest) + @"(?!\w)";

            if (quest.Length >= PlainPhraseLength && quest.Contains(" "))
            {
                return Regex.IsMatch(text, phrase, RegexOptions.IgnoreCase);
            }

            if (string.Equals(Clean(name), quest, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var exact = Regex.Escape(quest) + @"(?!\w)";
            return new[]
            {
                // "Story Instance: Cornered", "Journal: Legacy".
                @"(?:Story Instance|Story Mission|Story|Journal|Instance|Mission|Chapter):\s*" + exact,
                "[\"\u201c]" + Regex.Escape(quest) + "[.!?,]?[\"\u201d]",

                // "Complete Bad Blood.", but not "Complete Dragonsblood Weapons".
                @"(?<!\w)(?:Complete|Completing|Return to|During|the mission|the story mission)\s+(?:the\s+)?" + exact + @"(?!\s+(?-i:[A-Z]))",
                phrase + @"\s+(?:story|mission|chapter|instance|encounter)(?!\w)",
            }.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase));
        }

        // API text carries colour tags and curly apostrophes.
        private static string Clean(string text)
            => Regex.Replace(Regex.Replace(text ?? string.Empty, "<[^>]*>", string.Empty), "[ \t]+", " ").Replace('\u2019', '\'').Trim();
    }
}
