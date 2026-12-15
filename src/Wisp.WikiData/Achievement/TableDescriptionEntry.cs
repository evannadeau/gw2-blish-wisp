using Wisp.WikiData.Interfaces;
using System.Diagnostics;

namespace Wisp.WikiData.Achievement
{
    [DebuggerDisplay("{DisplayName}")]
    public class TableDescriptionEntry : ILinkEntry
    {
        public string DisplayName { get; set; } = string.Empty;

        public string Link { set; get; } = string.Empty;
    }
}
