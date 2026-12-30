using System;
using Blish_HUD;
using Blish_HUD.Controls;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.24.1: the right-click menu of a row with one eye (Story, the Inspector's child list), with Target List per character on: track
    // for all characters, or only on this one. One menu for the whole list, built when it opens. Main thread only.
    public sealed class TrackMenu : IDisposable
    {
        private readonly CharacterSwitchService service;
        private ContextMenuStrip menu;

        public TrackMenu(CharacterSwitchService service) => this.service = service;

        public void Show(int achievementId)
        {
            if (!this.service.IsOn)
            {
                return;
            }

            var where = this.service.Where(achievementId);
            this.menu?.Dispose();
            this.menu = new ContextMenuStrip();

            if (where != TrackedOn.AllCharacters)
            {
                this.Add(achievementId, all: true);
            }

            if (where != TrackedOn.ThisCharacter)
            {
                this.Add(achievementId, all: false);
            }

            this.menu.Show(GameService.Input.Mouse.Position);
        }

        public void Dispose()
        {
            this.menu?.Dispose();
            this.menu = null;
        }

        private void Add(int achievementId, bool all)
            => this.menu.AddMenuItem(all ? CharacterLists.TrackForAll : CharacterLists.TrackOnlyHere).Click += (s, e) => this.service.Track(achievementId, all);
    }
}
