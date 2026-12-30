namespace Wisp.Services
{
    // When the Target List and the Inspector are off the screen whatever the player has open. Pure.
    public static class GameplayRule
    {
        // 0.25.0: out of gameplay (a cutscene, a loading screen, character select) hides them even before the game has sent any
        // position, which is how Blish starts at character select. Whether the map is open is only known once it has.
        public static bool MustHide(bool inGame, bool positionKnown, bool mapOpen) => !inGame || (positionKnown && mapOpen);
    }

    // Takes one window off the screen while it must be hidden, and brings it back after, but only if it was open. Asked every frame.
    public sealed class WindowHold
    {
        public enum Step
        {
            None,
            Hide,
            Show,
        }

        // Open as far as the player is concerned, but hidden for now. A save counts it as open.
        public bool IsHeld { get; private set; }

        // Something opens the window. When it must be hidden it isn't shown at all, so it doesn't flash; it comes up after.
        public Step Open(bool mustHide)
        {
            this.IsHeld |= mustHide;
            return mustHide ? Step.None : Step.Show;
        }

        public Step Update(bool mustHide, bool visible)
        {
            if (mustHide)
            {
                this.IsHeld |= visible;
                return visible ? Step.Hide : Step.None;
            }

            // Still fading out: Blish ignores Show until the fade is done, so this waits for it.
            if (!this.IsHeld || visible)
            {
                return Step.None;
            }

            this.IsHeld = false;
            return Step.Show;
        }
    }
}
