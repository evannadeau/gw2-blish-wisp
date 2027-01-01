using System;
using System.Linq;
using Wisp.Services;

namespace Wisp.Guide
{
    // 0.32.0: which of the two wisps' options the Settings tab's Guide page shows: always one set (0.32.1), the one of the wisp
    // that shows. Pure.
    //
    // Live positions come and go, and rows mustn't move under the mouse. So the page is only decided anew when it's opened and
    // when the style changes. In between nothing changes.
    public sealed class GuideOptions
    {
        private readonly Func<GuideStyle> readStyle;
        private readonly Func<bool> readLive;
        private GuideStyle style;
        private bool showWorld;

        // readLive: whether the 3D wisp can show. Give it the answer that rides out short drops (LiveHold).
        public GuideOptions(Func<GuideStyle> readStyle, Func<bool> readLive)
        {
            this.readStyle = readStyle;
            this.readLive = readLive;
        }

        // Whether there's room under the status dots for the note that says why it's the 2D wisp. It's above the options, so it
        // doesn't come or go while the page is open either.
        public bool HasNoteRoom { get; private set; }

        // The page is opened, or its window is.
        public void Look() => this.Look(this.readStyle());

        // Every frame while the page is open.
        public void Update()
        {
            var now = this.readStyle();
            if (now != this.style)
            {
                this.Look(now);
            }
        }

        public bool Shows(string key)
            => GuideSettingKeys.World.Contains(key, StringComparer.Ordinal) ? this.showWorld
            : !GuideSettingKeys.Screen.Contains(key, StringComparer.Ordinal) || !this.showWorld;

        private void Look(GuideStyle now)
        {
            this.style = now;
            this.showWorld = now == GuideStyle.World && this.readLive();
            this.HasNoteRoom = now == GuideStyle.World && !this.showWorld;
        }
    }
}
