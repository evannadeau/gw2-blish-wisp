using Wisp.Models.Persistence;
using Wisp.Services;

namespace Wisp.Interfaces
{
    public enum StoreRead
    {
        Found,

        Missing,

        // It was there but can't be used. It's kept as .bak.
        Unreadable,

        // It can't be read right now, say because another program has it open. Nothing may be decided from this.
        Failed,
    }

    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): wisp/profiles/. Never throws. character is null for the profile itself, and the
    // character's id for its layer.
    public interface IPathingProfileStore
    {
        // Missing when no profile was ever saved. Unreadable comes with a list put together from the profiles' own files.
        StoreRead LoadIndex(out PathingProfileIndex index);

        bool SaveIndex(PathingProfileIndex index);

        StoreRead Load(string profile, string character, out PathingChoices choices);

        bool Save(string profile, string character, PathingChoices choices);

        bool Delete(string profile, string character);
    }
}
