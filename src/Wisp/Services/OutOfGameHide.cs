namespace Wisp.Services
{
    // 0.18.1: hides the main Wisp window when gameplay stops (a cutscene, a loading screen, character select) and brings it
    // back when it resumes. It acts on the change only, so the window can still be opened while gameplay is stopped, and one
    // the player opened and closed in the meantime stays closed. Pure.
    public sealed class OutOfGameHide
    {
        public enum Step
        {
            None,
            Hide,
            Show,
        }

        private enum State
        {
            Free,
            Closing, // asked to hide, still fading out
            Hidden,
        }

        // Blish fades a window out over 0.2 s, and ignores Show() while it is still fading. One still visible after this long
        // isn't fading (it was asked to hide while fading in, which Blish also ignores).
        private const double FadeSeconds = 0.5;

        private bool inGame;
        private State state;
        private double fading;

        // Once per frame.
        public Step Update(double elapsedSeconds, bool settingOn, bool nowInGame, bool visible)
        {
            var stopped = this.inGame && !nowInGame;
            this.inGame = nowInGame;

            if (this.state == State.Closing)
            {
                this.fading += elapsedSeconds;
                if (!visible)
                {
                    this.state = State.Hidden;
                }
                else if (this.fading < FadeSeconds)
                {
                    return Step.None; // even if gameplay is back: it can only be shown once it is gone
                }
                else if (nowInGame)
                {
                    this.state = State.Free;
                    return Step.None;
                }
                else
                {
                    this.fading = 0;
                    return Step.Hide;
                }
            }

            if (stopped && this.state == State.Free && settingOn && visible)
            {
                this.state = State.Closing;
                this.fading = 0;
                return Step.Hide;
            }

            if (this.state == State.Hidden && (nowInGame || visible))
            {
                // Bring it back, unless the player already opened it: then it is theirs again.
                this.state = State.Free;
                return visible ? Step.None : Step.Show;
            }

            return Step.None;
        }
    }
}
