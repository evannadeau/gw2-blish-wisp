using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;

namespace Wisp.Models
{
    public class HereResult
    {
        public HereResultReason Reason { get; set; }

        public IReadOnlyList<HereCandidate> Candidates { get; set; } = Array.Empty<HereCandidate>();

        // Phase 56 (review item 18): the same ranking before the cap. The Here tab shows Candidates (the
        // bounded list is the product); the Target List's strip takes its three from here after dropping
        // what's already tracked, so tracking the top N doesn't empty it.
        public IReadOnlyList<HereCandidate> RankedUncapped { get; set; } = Array.Empty<HereCandidate>();

        // True when at least one achievement-details batch failed to fetch -- Candidates is a partial
        // (or empty) answer for this pass, not "there's genuinely nothing here."
        public bool Partial { get; set; }

        // False when the current map has no category link at all (e.g. core Tyria) and every candidate
        // came from the pack index -- HereView uses this to pick "guided achievement(s) here" over the
        // usual "close to done" header. Meaningless when Reason != Ok.
        public bool CategorySupported { get; set; } = true;

        // Phase 27: how many candidates the guidance threshold removed on this pass. Non-zero with an
        // empty Candidates list is the difference between "nothing here" and "nothing here that clears
        // your filter" -- the product rule says say which.
        public int FilteredByGuidance => this.UnderGuidance.Count;

        public IReadOnlyList<HereCandidate> UnderGuidance { get; set; } = Array.Empty<HereCandidate>();

        // Phase 31: how many of *this map's* candidates were withheld because they're hidden or snoozed.
        // Feeds the header ("... 2 hidden") -- the product rule says say what was withheld rather than
        // just showing less. The cards themselves come from IHereService.GetHiddenAsync instead, which is
        // account-wide: the load-test found that a map-scoped hidden list left something hidden from the
        // Anywhere block with no way to ever reach it again.
        public int HiddenCount => this.Hidden.Count;

        public IReadOnlyList<HereCandidate> Hidden { get; set; } = Array.Empty<HereCandidate>();

        // Phase 34: achievements with no bits, pulled out of the ranked list *before* the cap so a slot
        // refills, and surfaced as a single "While you're here" line instead. Ordered by progress
        // fraction; the view names the first few and puts the rest in the tooltip.
        public IReadOnlyList<HereCandidate> Opportunistic { get; set; } = Array.Empty<HereCandidate>();

        // True when the marker-pack index has finished its first build. Only meaningful when
        // Reason == NoCategoryForMap -- lets HereView soften "not supported yet" once guided coverage
        // exists, even on a run with 0 guided candidates on this particular map.
        public bool IndexReady { get; set; }

        // 0.12.18: whether any path pack is installed (IMarkerPackIndexService.HasPacks). Only meaningful when
        // Reason == NoCategoryForMap and IndexReady.
        public bool PacksInstalled { get; set; }

        // 0.8.8: this map's achievements that can't be started yet (expansion not owned, prerequisites unmet,
        // or locked), ranked like the rest and listed below Candidates. Deliberately apart from Candidates and
        // RankedUncapped, which feed the toast, the Target List strip and "Track these": nothing locked is
        // counted or suggested there, and these never take one of the capped startable slots.
        public IReadOnlyList<HereCandidate> Locked { get; set; } = Array.Empty<HereCandidate>();

        // 1.1.0: Locked before its cap, in the same order.
        public IReadOnlyList<HereCandidate> LockedUncapped { get; set; } = Array.Empty<HereCandidate>();

        // 1.1.0: this map's answer for the badge filter: only what matches, and capped after that. A new one, since the Target List and the
        // notification share this one.
        public HereResult Only(Func<int, bool> matches, int max)
        {
            bool Matches(HereCandidate c) => matches(c.Achievement.Id);

            return new HereResult
            {
                Reason = this.Reason,
                Candidates = BadgeFilterRule.Pick(this.RankedUncapped, Matches, max),
                RankedUncapped = this.RankedUncapped.Where(Matches).ToList(),
                Partial = this.Partial,
                CategorySupported = this.CategorySupported,
                UnderGuidance = this.UnderGuidance.Where(Matches).ToList(),
                Hidden = this.Hidden.Where(Matches).ToList(),
                Opportunistic = this.Opportunistic.Where(Matches).ToList(),
                IndexReady = this.IndexReady,
                PacksInstalled = this.PacksInstalled,
                Locked = BadgeFilterRule.Pick(this.LockedUncapped, Matches, max),
                LockedUncapped = this.LockedUncapped.Where(Matches).ToList(),
            };
        }

        // Every achievement in this answer, capped, hidden or not.
        public IEnumerable<int> AllIds()
            => this.RankedUncapped.Concat(this.UnderGuidance).Concat(this.Opportunistic).Concat(this.LockedUncapped).Concat(this.Hidden).Select(c => c.Achievement.Id);
    }
}
