// 1.1.0 (docs/USAGE-STATS.md): where the windows say what the player just did, for the usage stats. Only from the player's own clicks and
// typing, never for what Wisp does by itself. It keeps nothing: UsageStats listens, and drops it without a yes. Which achievement, text or
// page it was stays here. No Blish in it, so the tests compile it.
using System;
using Wisp.Models;

namespace Wisp.Services
{
    public sealed class PlayerActions
    {
        // On the thread of the click, which is the main one.
        public event Action<UsageAction> Used;

        // True: a search was carried out. False: the player typed on, or emptied the box.
        public event Action<bool> Searching;

        public void Did(UsageAction action) => this.Used?.Invoke(action);

        public void Searched() => this.Searching?.Invoke(true);

        public void Typed() => this.Searching?.Invoke(false);

        // Everything is no filter, so going back to it isn't a use.
        public void Filtered(BadgeFilterPlace place, BadgeFilter filter)
        {
            if (filter != BadgeFilter.Everything)
            {
                this.Did(place == BadgeFilterPlace.Here ? UsageAction.BadgeFilterHere : UsageAction.BadgeFilterAll);
            }
        }

        // A right-click on a step, or its box. Unticking isn't counted, and neither is only stopping the guiding to it.
        public void ClickedStep(StepProgress.Click click)
        {
            if (click == StepProgress.Click.Tick || click == StepProgress.Click.TickAndDrop)
            {
                this.Did(UsageAction.StepByHand);
            }
        }

        // A link in the wiki's text that copies a code. Points of interest and vistas have the same type as waypoints, so it goes by the name:
        // every waypoint's has the word.
        public void CopiedCode(string type, string name)
        {
            if (string.Equals(type?.Trim(), "map", StringComparison.OrdinalIgnoreCase) && name?.IndexOf("waypoint", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                this.Did(UsageAction.WaypointCopy);
            }
        }

        // The wiki's text can link to other sites too.
        public void OpenedLink(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.Equals(uri.Host, WikiLink.Host, StringComparison.OrdinalIgnoreCase))
            {
                this.Did(UsageAction.WikiLink);
            }
        }

        // page: one of SettingGroups.
        public void OpenedSettings(string page)
        {
            switch (page)
            {
                case SettingGroups.GuideGroup: this.Did(UsageAction.SettingsGuide); break;
                case SettingGroups.TargetListGroup: this.Did(UsageAction.SettingsTargetList); break;
                case SettingGroups.InspectorGroup: this.Did(UsageAction.SettingsInspector); break;
                case SettingGroups.GeneralGroup: this.Did(UsageAction.SettingsGeneral); break;
                case SettingGroups.HuntEscGroup: this.Did(UsageAction.SettingsHuntEsc); break;
                case SettingGroups.ProfilesGroup: this.Did(UsageAction.SettingsProfiles); break;
                case SettingGroups.SupportGroup: this.Did(UsageAction.SettingsSupport); break;
            }
        }
    }
}
