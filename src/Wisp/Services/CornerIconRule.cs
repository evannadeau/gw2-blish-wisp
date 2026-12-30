namespace Wisp.Services
{
    // 0.24.1: when Wisp's corner icon is made and when it goes. Blish hides the icons outside gameplay if its own setting says so, but
    // it only looks at the moment gameplay stops or starts: an icon made during a loading screen shows until the next one (fixed in
    // Blish's main branch, not released as of 1.3.2). So making it waits until Blish would show it. Pure.
    public static class CornerIconRule
    {
        public enum Step
        {
            None,
            Create,
            Remove,
        }

        // Asked every frame and when the setting changes. wanted: Wisp's own "Show corner icon". blishHidesOutsideGameplay: Blish's
        // menu bar icons are set to never show on loading screens.
        public static Step Next(bool wanted, bool exists, bool blishHidesOutsideGameplay, bool inGame)
        {
            if (!wanted)
            {
                return exists ? Step.Remove : Step.None;
            }

            // Once it exists, Blish hides and shows it like any other.
            return exists || (blishHidesOutsideGameplay && !inGame) ? Step.None : Step.Create;
        }
    }
}
