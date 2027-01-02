using System;
using System.Security.Cryptography;

namespace Wisp.Services
{
    public enum WhoseProgress
    {
        // Asked for before the newest key came, so it can be the other account's.
        OldKey,
        Same,
        Another,
    }

    // What Wisp's files call an account: enough to tell two apart, and not its id or its name.
    public static class AccountKey
    {
        public static string Of(Guid accountId)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(accountId.ToByteArray()), 0, 8).Replace("-", string.Empty).ToLowerInvariant();
            }
        }
    }

    // 1.1.0: whose progress Wisp has. Blish hands over a new key when it renews its own and when the player logs in to another account,
    // and doesn't say which. Not thread-safe. Blish-free, so the test project links it.
    public sealed class ProgressOwner
    {
        private int knownKey = -1;

        // Goes up with every key Blish hands over.
        public int Key { get; private set; }

        // The API has said whose the newest key is.
        public bool KeyKnown => this.knownKey == this.Key;

        // AccountKey; null while nobody knows.
        public string Account { get; private set; }

        // This PC has had progress of more than one account, now or in an earlier session.
        public bool SeveralAccounts { get; private set; }

        // This session, the change from last session's account included.
        public int Switches { get; private set; }

        public int NewKey() => ++this.Key;

        public void FromFile(string account, bool severalAccounts)
        {
            this.Account = account;
            this.SeveralAccounts = severalAccounts;
        }

        // key: Key as it was when the API was asked.
        public WhoseProgress Answered(int key, string account)
        {
            if (key != this.Key)
            {
                return WhoseProgress.OldKey;
            }

            this.knownKey = key;
            var another = this.Account != null && this.Account != account;
            this.Account = account;

            if (!another)
            {
                return WhoseProgress.Same;
            }

            this.Switches++;
            this.SeveralAccounts = true;
            return WhoseProgress.Another;
        }

        // For the first answer of an account: what's done and isn't to be reported. The Target List is shared, so it can have things this
        // account did long ago and the other one didn't. doneBefore: this account's progress as Wisp had it before; null when it had none.
        // With one account everything is reported, which takes what was finished without Blish off the list.
        public Func<int, bool> OldNews(Func<int, bool> doneBefore)
        {
            if (doneBefore is null)
            {
                var other = this.Switches > 0;
                return _ => other;
            }

            return this.SeveralAccounts ? doneBefore : _ => false;
        }
    }
}
