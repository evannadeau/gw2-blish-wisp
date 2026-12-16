using Wisp.WikiData.Achievement;
using System.Collections.Generic;

namespace Wisp.Models
{
    public sealed class ObjectiveHint
    {
        public ObjectiveHint(string text, string tooltip = null)
        {
            this.Text = text;
            this.Tooltip = tooltip;
        }

        public string Text { get; }

        public string Tooltip { get; }
    }

    public sealed class MetaInfo
    {
        public MetaInfo(IReadOnlyList<(AchievementTableEntry Achievement, bool Done)> children, int? remaining)
        {
            this.Children = children;
            this.Remaining = remaining;
        }

        // Unfinished first, otherwise in the parent's own order.
        public IReadOnlyList<(AchievementTableEntry Achievement, bool Done)> Children { get; }

        // How many more the parent needs; null until the required count is known.
        public int? Remaining { get; }
    }
}
