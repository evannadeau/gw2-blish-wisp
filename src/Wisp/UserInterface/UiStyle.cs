using Wisp.Models;
using Blish_HUD;
using Microsoft.Xna.Framework;
using MonoGame.Extended.BitmapFonts;

namespace Wisp.UserInterface
{
    // Phase 39. UI-DESIGN.md §2's token table -- one place for every font role and colour so nothing in
    // UserInterface/ carries a literal after this batch. GuidanceStyle (Models/Guidance.cs) stays where
    // it is -- Guidance.cs itself reads it internally -- but is exposed here too (Guidance.*) so new code
    // never has to choose between two places to look.
    public static class UiStyle
    {
        private static BitmapFont numeralFont;
        private static BitmapFont sectionFont;

        public static BitmapFont TitleFont => GameService.Content.DefaultFont16;

        // Bold exists at 11-18, 20, 22, 24, 36 in Blish 1.3.0 (verified from the shipped font files,
        // 2026-09-12) -- 18 is the numeral size UI-DESIGN asks for.
        public static BitmapFont NumeralFont => numeralFont ?? (numeralFont = GameService.Content.GetFont(ContentService.FontFace.Menomonia, ContentService.FontSize.Size18, ContentService.FontStyle.Bold));

        // The floor -- nothing in UserInterface/ goes smaller than this after Phase 39.
        public static BitmapFont BodyFont => GameService.Content.DefaultFont14;

        // 0.12.4: the Target List and Inspector text-size settings. Real Blish sizes only (TextSize.BodyPx).
        public static ContentService.FontSize FontSizeOf(int px)
        {
            switch (px)
            {
                case 12: return ContentService.FontSize.Size12;
                case 16: return ContentService.FontSize.Size16;
                case 18: return ContentService.FontSize.Size18;
                case 20: return ContentService.FontSize.Size20;
                case 22: return ContentService.FontSize.Size22;
                default: return ContentService.FontSize.Size14;
            }
        }

        public static ContentService.FontSize BodyFontSize(Wisp.Services.TextSizeStep step) => FontSizeOf(Wisp.Services.TextSize.BodyPx(step));

        public static BitmapFont BodyFontFor(Wisp.Services.TextSizeStep step)
            => GameService.Content.GetFont(ContentService.FontFace.Menomonia, BodyFontSize(step), ContentService.FontStyle.Regular);

        public static BitmapFont HeadingFontFor(Wisp.Services.TextSizeStep step)
            => GameService.Content.GetFont(ContentService.FontFace.Menomonia, FontSizeOf(Wisp.Services.TextSize.HeadingPx(step)), ContentService.FontStyle.Regular);

        public static BitmapFont SectionFontFor(Wisp.Services.TextSizeStep step)
            => GameService.Content.GetFont(ContentService.FontFace.Menomonia, BodyFontSize(step), ContentService.FontStyle.Bold);

        // 0.12.6: the window title, drawn by the window itself (Blish's own title is a fixed 32 px).
        public static BitmapFont TitleFontFor(Wisp.Services.TextSizeStep step)
            => GameService.Content.GetFont(ContentService.FontFace.Menomonia, FontSizeOf(Wisp.Services.TextSize.TitlePx(step)), ContentService.FontStyle.Bold);

        public static BitmapFont NumeralFontFor(Wisp.Services.TextSizeStep step)
            => GameService.Content.GetFont(ContentService.FontFace.Menomonia, FontSizeOf(Wisp.Services.TextSize.NumeralPx(step)), ContentService.FontStyle.Bold);

        public static BitmapFont HeaderFont => GameService.Content.DefaultFont18;

        public static BitmapFont SectionFont => sectionFont ?? (sectionFont = GameService.Content.GetFont(ContentService.FontFace.Menomonia, ContentService.FontSize.Size14, ContentService.FontStyle.Bold));

        public static readonly Color TextPrimary = Color.White;

        public static readonly Color ShadowColor = Color.Black * 0.8f;

        public static readonly Color TextSecondary = new Color(200, 200, 200);

        public static readonly Color TextMuted = IconStyle.TextMuted;

        public static readonly Color Accent = ContentService.Colors.ColonialWhite;

        public static readonly Color ProgressFill = IconStyle.ProgressFill;

        public static readonly Color NearDone = IconStyle.NearDone;

        // The Target List's guide heading.
        public static readonly Color GuideStrip = ProgressFill * 0.28f;

        // 0.3.2: the Story tab's story in effect (pin, detected or guess). Bright cyan, unused elsewhere in
        // the tab, so the row stands apart from white/grey story rows and the gold of other tabs.
        public static readonly Color InEffect = IconStyle.RouteOn;

        // 0.20.1: a card's points or paths switch while it's on. The same bright cyan as
        // InEffect, which none of the guidance tier colors use.
        public static readonly Color RouteShowing = InEffect;

        // 0.33.0: while it's off, one gray whatever the kind of markers.
        public static readonly Color RouteOff = IconStyle.RouteOff;

        public static readonly Color Complete = new Color(120, 200, 120) * 0.35f;

        public static readonly Color CardBackground = Color.Black * 0.40f;

        public static readonly Color CardBackgroundHover = Color.Black * 0.28f;

        public static readonly Color CardBorder = IconStyle.Border;

        public static readonly Color WindowBody = new Color(12, 11, 9) * 0.84f;

        public static readonly Color Rank = IconStyle.Rank;

        public static readonly Color PipTodo = new Color(238, 233, 217) * 0.16f;

        // 0.33.1: an Inspector step the player ticked. Solid, like a confirmed one.
        public static readonly Color StepDone = IconStyle.StepDone;

        public static readonly Color StepTicked = IconStyle.StepTicked;

        public static readonly Color StepTickedText = IconStyle.StepTickedText;

        public const int Gutter = 8;

        public const int CardPadding = 8;

        // Applies the shadow rule to a label in one call instead of three property sets at every
        // call site. Shadow, never stroke, below 20 px (UI-DESIGN §2).
        public static void ApplyTextPrimary(Blish_HUD.Controls.Label label)
        {
            label.TextColor = TextPrimary;
            label.ShowShadow = true;
            label.ShadowColor = ShadowColor;
        }

        // Same shadow rule for colours other than TextPrimary (the guidance badge, the "no route on
        // this map" line) -- only the fill colour differs.
        public static void ApplyShadow(Blish_HUD.Controls.Label label, Color textColor)
        {
            label.TextColor = textColor;
            label.ShowShadow = true;
            label.ShadowColor = ShadowColor;
        }

        // The GuidanceStyle colours, exposed under UiStyle too so this is the one place to look --
        // Models/Guidance.cs keeps owning the values since GuidanceInfo.Color reads them internally.
        public static class Guidance
        {
            public static Color Tagged => GuidanceStyle.Tagged;

            public static Color Coordinate => GuidanceStyle.Coordinate;

            public static Color Route => GuidanceStyle.Route;

            public static Color Area => GuidanceStyle.Area;
        }
    }
}
