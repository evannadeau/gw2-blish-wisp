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

        private bool inGame;
        private State state;

        // Once per frame.
        public Step Update(bool settingOn, bool nowInGame, bool visible)
        {
            var stopped = this.inGame && !nowInGame;
            this.inGame = nowInGame;

            if (stopped)
            {
                this.state = settingOn && visible ? State.Closing : State.Free;
                return this.state == State.Closing ? Step.Hide : Step.None;
            }

            if (this.state == State.Free)
            {
                return Step.None;
            }

            if (nowInGame)
            {
                this.state = State.Free;
                return Step.Show;
            }

            if (this.state == State.Closing && !visible)
            {
                this.state = State.Hidden;
            }
            else if (this.state == State.Hidden && visible)
            {
                this.state = State.Free; // the player opened it: it is theirs again
            }

            return Step.None;
        }
    }
}
