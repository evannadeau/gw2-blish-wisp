// 0.31.0 (docs/USAGE-STATS.md): the words of the usage stats. Pure, so the tests compile it.
using System.Collections.Generic;
using System.Text;

namespace Wisp.Services
{
    public static class UsageText
    {
        public const string Question = "Please help me make Wisp better";

        // A line each at the window's smallest width (WhatsNew.MaxLineLength).
        public static readonly IReadOnlyList<string> QuestionLines = new[]
        {
            "Your stats show me which features you use and how much you finish, so I know what to improve.",
            "They're sent once an hour while you play, under a random ID, never your name or account.",
            "You can stop, or delete your stats, in Settings, under Support.",
        };

        // 1.1.0: after a yes to a shorter list.
        public const string QuestionAgain = "The usage stats got longer, so I'm asking again";

        public static readonly IReadOnlyList<string> QuestionAgainLines = new[]
        {
            "You shared them before. The list is longer now: until you say yes, nothing is counted or sent.",
            "New is how often you search, pick a filter, click a wisp icon, copy a waypoint, open a wiki",
            "page, tick a step, and open the Inspector, a \"?\" and each page of the settings.",
            "Only how often: never what you searched for, or which achievement, waypoint or wiki page.",
            "You can stop, or delete your stats, in Settings, under Support.",
        };

        public const string Yes = "Share usage stats";
        public const string No = "No thanks";
        public const string See = "See what's sent";

        public const string Heading = "USAGE STATS";
        public const string About = "With this on, Wisp tells me which features you use and how much you finish, once an hour while you play. It uses a random ID, never your name or account.";
        public const string Keeping = "A report is deleted after 12 months.";
        public const string Delete = "Delete my data";
        public const string DeleteAgain = "Click again to delete";
        public const string DeleteTooltip = "Stops sharing, deletes your usage stats from the server, and forgets the random ID. Totals, which have no ID, stay.";

        public const string Off = "This is off. Nothing is counted or sent.";
        public const string StillStored = "This is off. Nothing is counted or sent. The usage stats you shared before stay on the server for 12 months, or until you delete them.";
        public const string AsksAgain = "The list of what's sent got longer, so this is off until you say yes again. Reports from before the update that haven't gone yet stay on this PC: a yes sends them, a no deletes them.";
        public const string OtherCopy = "Another Wisp is open and takes care of this, so this one counts and sends nothing. When the other closes, this one takes over in about a minute.";
        public const string Unreadable = "Wisp can't open its usage stats file, so nothing is counted or sent. Restart Blish to try again.";
        public const string Gone = "This version of Wisp can't share usage stats any more. Update Wisp to go on.";
        public const string YesNotSaved = "Wisp couldn't save your choice, so nothing is counted or sent. You can try again.";
        public const string NoNotSaved = "Nothing is counted or sent now, but Wisp couldn't save that and keeps trying. If it still can't when Blish closes, your old choice is back at the next start.";
        public const string DeleteNotSaved = "Nothing was deleted yet: Wisp couldn't save that sharing is off, and keeps trying. Nothing is counted or sent now. If it still can't save when Blish closes, your old choice is back at the next start.";
        public const string IdNotForgotten = "Your usage stats are deleted from the server, and sharing stays off. But Wisp couldn't save that, so the random ID is still in its file. It keeps trying.";
        public const string Deleting = "Deleting...";

        private const string StillThere = " What you shared is still there. ";

        public static string DeleteResult(UsageOutcome outcome)
        {
            switch (outcome)
            {
                case UsageOutcome.Deleted: return "Your usage stats have been removed from the server.";
                case UsageOutcome.NoConnection: return "Wisp couldn't reach the server." + StillThere + "You can try again later.";
                case UsageOutcome.TooFast: return "The server is busy." + StillThere + "You can try again in a minute.";
                case UsageOutcome.TooManyToday: return "The server is at its limit for today." + StillThere + "You can try again after 00:00 UTC.";
                case UsageOutcome.Stopped: return string.Empty;
                default: return "The server couldn't delete it." + StillThere + "Please try again later. If it keeps failing, tell me with the form below.";
            }
        }

        // The "See what's sent" window.
        public static string WhatsSent(bool sharing, UsageReport last, int waiting, UsageReport hour)
        {
            var text = new StringBuilder();

            void Part(string heading, string body) => text.Append(heading).Append("\n\n").Append(body.Replace("\r\n", "\n")).Append("\n\n\n");

            if (sharing)
            {
                Part("THE LAST REPORT, EXACTLY AS SENT", last?.ToJson() ?? "None yet.");

                if (waiting > 0)
                {
                    Part("WAITING", waiting == 1 ? "1 report waits to be sent." : $"{waiting} reports wait to be sent.");
                }

                Part("THIS HOUR SO FAR", hour?.ToJson() ?? "Nothing yet.");
            }
            else
            {
                Part("NOTHING IS COUNTED OR SENT", "This is what a report looks like, with made-up numbers.");
                Part("AN EXAMPLE", Example.ToJson());
            }

            Part("WHAT'S IN IT", Fields);
            return text.ToString().TrimEnd();
        }

        public const string Fields =
            "The random ID, Wisp's version, the report's number and the minutes you played.\n"
            + "How many achievements you track, and if the Target List was open.\n"
            + "How long the wisp or an arrow led you.\n"
            + "How often you showed a route or its points, and used the Hide and Restore buttons and the eyes on the cards.\n"
            + "How often you searched, picked a filter on All achievements or Here, clicked a wisp icon, copied a waypoint, opened a wiki page, ticked a step, and opened the Inspector, a \"?\" or each page of the settings.\n"
            + "How many steps and achievements you finished, with and without Wisp leading you there.\n"
            + "How long you looked at each tab and the Inspector.\n"
            + "How many characters you played, and if they have their own Target List and Pathing changes.\n"
            + "If BhudLens and Pathing were on, and how many Pathing profiles you have.\n"
            + "Which features you turned off.\n"
            + "How much of all achievements and of the story you've done, in steps of 5%.\n\n"
            + "Never: account, character or profile names, which achievements, waypoints or wiki pages, what you searched for, your map, marker packs, your API key, files, or anything about your PC.";

        public static readonly UsageReport Example = new UsageHour
        {
            Format = UsageReport.CurrentFormat,
            Wisp = "1.1.0",
            Seconds = 3600,
            TrackedStory = 2,
            TrackedOther = 3,
            TrackedPackItems = 3,
            TargetList = true,
            WorldSeconds = 41 * 60,
            ArrowSeconds = 12 * 60,
            BhudLens = true,
            PointsShown = 4,
            RoutesByHand = 1,
            Pathing = true,
            PackItems = Wisp.Models.PackItemsMode.Tracked,
            HideStory = 1,
            Restore = 1,
            CardEyes = 2,
            Searches = 3,
            BadgeFilterAll = 1,
            WispClicks = 5,
            WaypointCopies = 4,
            WikiLinks = 2,
            InspectorOpened = 1,
            HelpOpened = 1,
            SettingsGuide = 1,
            SettingsGeneral = 1,
            StepsGuided = 5,
            StepsUnguided = 1,
            AchievementsGuided = 1,
            StorySeconds = 6 * 60,
            HereSeconds = 3 * 60,
            AllSeconds = 60,
            InspectorSeconds = 4 * 60,
            Characters = 2,
            PathingProfiles = 1,
            TurnedOff = UsageFeatures.Bit("listArrows"),
            AchievementsDone = 35,
        }.ToReport("00000000-0000-4000-8000-000000000000", 12);
    }
}
