using System;
using System.Linq;

namespace Wisp.Services
{
    // The address a link from the wiki data opens in the browser, or null when it isn't a web address. Windows starts whatever it's
    // given, so a file or a program must never get that far.
    public static class WikiLink
    {
        public const string Host = "wiki.guildwars2.com";

        private const string Wiki = "https://" + Host;

        public static string Url(string link)
        {
            if (string.IsNullOrEmpty(link) || link.Any(c => c == '\\' || c == '"' || char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                return null;
            }

            var full = link.StartsWith("//", StringComparison.Ordinal) ? "https:" + link
                : link.StartsWith("/", StringComparison.Ordinal) ? Wiki + link
                : link;

            return Uri.TryCreate(full, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                && uri.UserInfo.Length == 0 ? full : null;
        }
    }
}
