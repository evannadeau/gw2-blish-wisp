using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // 1.1.0: what the Story tab remembers of a character goes when the character was deleted, not when it's on another account.
    // Blish-free, so the test project links it.
    public static class StoryRoster
    {
        // roster: every character on the account. playing: the one in the game, which the roster may spell differently. One with no account
        // noted (a file from 1.0.1) can be anybody's, so it stays.
        public static (IReadOnlyList<string> Deleted, bool Changed) Settle(IDictionary<string, StoryCharacterState> states, IReadOnlyCollection<string> roster, string account, IReadOnlyCollection<string> playing)
        {
            var onAccount = new HashSet<string>(roster, StringComparer.Ordinal);
            var changed = false;

            foreach (var entry in states.Where(s => onAccount.Contains(s.Key) && s.Value.Account != account))
            {
                entry.Value.Account = account;
                changed = true;
            }

            var deleted = states.Where(s => s.Value.Account == account && !onAccount.Contains(s.Key) && !playing.Contains(s.Key)).Select(s => s.Key).ToList();

            foreach (var name in deleted)
            {
                _ = states.Remove(name);
            }

            return (deleted, changed || deleted.Count > 0);
        }
    }
}
