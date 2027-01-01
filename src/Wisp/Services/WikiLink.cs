using System;

namespace Wisp.Services
{
    // The address a link from the wiki data opens in the browser, or null when it isn't a web address. Windows starts whatever it's
    // given, so a file or a program must never get that far.
    public static class WikiLink
    {
        private const string Wiki = "https://wiki.guildwars2.com";

        public static string Url(string link)
        {
            if (string.IsNullOrEmpty(link) || link.Contains("\\"))
            {
                return null;
            }

            var full = link.StartsWith("//", StringComparison.Ordinal) ? "https:" + link
                : link.StartsWith("/", StringComparison.Ordinal) ? Wiki + link
                : link;

            return Uri.TryCreate(full, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? full : null;
        }
    }
}
