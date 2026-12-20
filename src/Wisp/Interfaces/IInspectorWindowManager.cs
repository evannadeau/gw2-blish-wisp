using Wisp.UserInterface.Windows;
using Wisp.WikiData.Achievement;
using System;

namespace Wisp.Interfaces
{
    // Phase 45. Replaces AchievementDetailsWindow/SubPageInformationWindow as the default detail
    // surface: one window that swaps its content on the next click instead of one window per thing
    // opened. Reached from the Target List's row click (ShowAchievement) and Module.Update / Unload.
    public interface IInspectorWindowManager : IDisposable
    {
        // Opens (or replaces the content of) the default Inspector on the achievement view. A pinned
        // Inspector is untouched -- this always targets the one live "default" instance.
        void ShowAchievement(AchievementTableEntry achievement);

        // 0.12.9: true once an achievement has been shown, so the Inspector can be reopened with no new click.
        bool HasRecent { get; }

        // 0.12.9: the "open the Inspector" action of the corner-icon menu and the Wisp title bar. Closes the default
        // Inspector if it is showing; otherwise reopens it on the achievement shown last. False (and nothing
        // happens) when no achievement has been shown yet.
        bool ToggleDefault();

        // Called by an InspectorWindow's own pin toggle: it stops being the default (so the next Show*
        // opens a fresh one) and keeps living until closed on its own.
        void NotifyPinned(InspectorWindow window);

        // ArranPell, 2026-09-13: the Target List already hides itself while the world map is open (Module.cs's
        // own Update loop) -- same rule extended to every live Inspector (default and pinned). Called
        // from Module.Update().
        void Update();

        // 0.12.4: raised when the default Inspector's saved placement has changed; the module saves the file.
        Action PlacementSettled { get; set; }

        // Applies the "Esc closes Inspector windows" setting to every live Inspector and to any opened later.
        void SetCanCloseWithEscape(bool canCloseWithEscape);
    }
}
