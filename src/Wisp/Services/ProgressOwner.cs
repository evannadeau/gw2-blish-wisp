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
        private const int FailuresBeforeDoingWithout = 4;

        private int knownKey = -1;
        private int failures;

        // The last account the API named, or last session's.
        private string named;

        // The key that brought progress without the API having said whose it is.
        private int? unknownKey;

        // Goes up with every key Blish hands over.
        public int Key { get; private set; }

        // The API has said whose the newest key is.
        public bool KeyKnown => this.knownKey == this.Key;

        // Whose the progress is (AccountKey); null while nobody knows.
        public string Account => this.unknownKey is null ? this.named : null;

        // This PC has had progress of more than one account, now or in an earlier session.
        public bool SeveralAccounts { get; private set; }

        // This session, the change from last session's account included.
        public int Switches { get; private set; }

        // What the progress says of the Target List and the hand ticks can be about another account than the one they were made on.
        public bool Careful => this.SeveralAccounts || (this.unknownKey != null && this.named != null);

        // Progress that can be another account's isn't saved over the one whose account is known.
        public bool MaySave => this.unknownKey is null || this.named is null;

        // Progress can be had while the API won't say whose it is. With no account known there's nothing to mix it up with. Otherwise only
        // once the quick retries are used up (AchievementService.LoadForKeyAsync).
        public bool MayDoWithout => this.named is null || this.failures >= FailuresBeforeDoingWithout;

        public int NewKey()
        {
            this.failures = 0;
            return ++this.Key;
        }

        public void FromFile(string account, bool severalAccounts)
        {
            this.named = account;
            this.SeveralAccounts = severalAccounts;
        }

        public void AskingFailed(int key)
        {
            if (key == this.Key)
            {
                this.failures++;
            }
        }

        // Progress came in with a key nobody knows the account of. True when it takes the place of a known account's, and then it counts as
        // another one's: it may well be.
        public bool TakeUnknown(int key)
        {
            if (this.unknownKey == key)
            {
                return false;
            }

            this.unknownKey = key;

            if (this.named is null)
            {
                return false;
            }

            this.Switches++;
            return true;
        }

        // key: Key as it was when the API was asked.
        public WhoseProgress Answered(int key, string account)
        {
            if (key != this.Key)
            {
                return WhoseProgress.OldKey;
            }

            var other = this.named != null && this.named != account;

            // Progress of nobody knows who is this account's if this very key brought it, and can't be told to be if an older one did.
            var another = this.unknownKey is null ? other : this.unknownKey != key;

            this.knownKey = key;
            this.unknownKey = null;
            this.named = account;
            this.SeveralAccounts |= other;
            this.Switches += another ? 1 : 0;
            return another ? WhoseProgress.Another : WhoseProgress.Same;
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
