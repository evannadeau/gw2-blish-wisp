using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models.Persistence;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): the Pathing half of the Profiles settings page. Redone in 0.28.0
    // (docs/PROFILES-PAGE-DESIGN.md): the checkbox with the characters under it, the Hide and Restore buttons, and the profile, of
    // which only New profile shows while there's one. PathingProfilePage decides what shows. Reads the service twice a second, since
    // a character switch or Pathing loading can change it at any time.
    public class PathingProfilePanel : Panel
    {
        private const string LoadedTooltip = "The set of markers and trails that's on in Pathing. Pick another to load it. What you turn on or off in Pathing is saved in the loaded one, or with Pathing per character on, for the character you're on.";
        private const string NewTooltip = "Make a profile from what's on in Pathing now, and go on with that one. The one you have now stays as it is, so make a new one before you try things out.";
        private const string RenameTooltip = "Give the loaded profile another name.";
        private const string DeleteTooltip = "Delete the loaded profile and load the first of the others, for every character that used it.";
        private const string PerCharacterText = "Pathing per character";
        private const string PerCharacterTooltip = "Characters share a profile, and what you turn on or off in Pathing is only for the character you're on. Wisp switches when you do, and each character comes back to the profile it last used.\nTurn off to use the loaded profile, with this character's changes, for every character. The other characters' changes are kept, and come back when you turn it on again.";
        private const string NewCharactersText = "New characters start with";
        private const string NewCharactersTooltip = "The profile for a character Wisp hasn't seen yet.";
        private const string KeepTooltip = "It stays on too if you don't answer.";
        private const string Working = "Working...";

        private const int RowHeight = 27;
        private const int RowGap = 6;
        private const int LabelWidth = 130;

        // Blish draws the checkbox of a setting this far in, and the first one on the page is that.
        private const int CheckboxIndent = 5;
        private const double RefreshSeconds = 0.5;

        private readonly PathingProfileService service;
        private readonly IPathingHideService hideService;
        private readonly PathingProfilePage.LastLine line = new PathingProfilePage.LastLine();

        private readonly Checkbox perCharacter;
        private readonly Label question;
        private readonly StandardButton turnOff;
        private readonly StandardButton keepOn;
        private readonly Label waiting;
        private readonly Label you;
        private readonly Label yourProfile;
        private readonly ConfirmButton add;
        private readonly ConfirmButton back;

        // The other characters' rows, made again when they change.
        private readonly Panel others;
        private readonly Label newCharactersLabel;
        private readonly Dropdown newCharacters;
        private readonly PathingHideRow hideRow;
        private readonly Label loadedLabel;
        private readonly Dropdown loaded;
        private readonly TextBox nameBox;
        private readonly StandardButton newProfile;
        private readonly StandardButton rename;
        private readonly ConfirmButton delete;
        private readonly StandardButton saveName;
        private readonly StandardButton cancelName;
        private readonly Label result;

        // Set while the controls are filled in, so that doesn't count as a pick.
        private bool filling;
        private string renamingId;
        private bool working;
        private bool asking;
        private double sinceRefresh;
        private string shownOthers = string.Empty;

        // The profile and character the page shows, which is what a question is about.
        private (string Profile, string Character) shown;

        // From a click's own task, which can end on a background thread; the next update takes them.
        private volatile bool finished;
        private volatile string hideResult;

        // Once that's done, on the main thread.
        private Action afterwards;

        public PathingProfilePanel(PathingProfileService service, IPathingHideService hideService, int width)
        {
            const int Indent = PathingProfilePage.Indent;
            const int Gap = PathingProfilePage.Gap;
            this.service = service;
            this.hideService = hideService;
            this.Width = width;
            var columns = PathingProfilePage.Columns(width);

            // Place puts each at its height.
            this.perCharacter = new Checkbox { Parent = this, Text = PerCharacterText, Location = new Point(CheckboxIndent, 0), Height = RowHeight };
            this.question = this.AddLabel(this, Indent, width - Indent, UiStyle.TextPrimary);
            this.turnOff = this.AddButton(new StandardButton { Text = "Turn off" }, Indent, 100);
            this.keepOn = this.AddButton(new StandardButton { Text = "Keep it on" }, Indent + 100 + Gap, 110);
            this.waiting = this.AddLabel(this, Indent, width - Indent, UiStyle.TextPrimary);
            this.waiting.Text = PathingProfilePage.Waiting;

            this.you = this.AddLabel(this, Indent, columns.Profile - Indent, UiStyle.TextPrimary);
            this.yourProfile = this.AddLabel(this, columns.Profile, columns.ProfileWidth, UiStyle.TextPrimary);
            this.add = this.AddButton(new ConfirmButton(string.Empty, "Sure? Add", () => this.Confirmed(this.service.AddLayerToProfileAsync)), columns.Add, columns.ButtonWidth);
            this.back = this.AddButton(new ConfirmButton(string.Empty, "Sure? Go back", () => this.Confirmed(this.service.DropLayerAsync)), columns.Back, columns.ButtonWidth);
            this.others = new Panel { Parent = this, Width = width, Height = 0 };

            var newCharactersWidth = (int)UiStyle.BodyFont.MeasureString(NewCharactersText).Width + 12;
            this.newCharactersLabel = this.AddLabel(this, Indent, newCharactersWidth, UiStyle.TextPrimary);
            this.newCharactersLabel.Text = NewCharactersText;
            this.newCharacters = this.AddDropdown(Indent + newCharactersWidth, width);

            if (hideService != null)
            {
                this.hideRow = new PathingHideRow(hideService, width, text => this.hideResult = text) { Parent = this };
            }

            this.loadedLabel = this.AddLabel(this, 0, LabelWidth, UiStyle.TextPrimary);
            this.loadedLabel.Text = "Pathing profile";
            this.loaded = this.AddDropdown(LabelWidth, width);
            this.nameBox = new TextBox { Parent = this, Left = LabelWidth, Width = this.loaded.Width, MaxLength = PathingChoices.MaxName };
            this.newProfile = this.AddButton(new StandardButton { Text = "New profile" }, 0, 110);
            this.rename = this.AddButton(new StandardButton { Text = "Rename" }, 110 + Gap, 94);
            this.delete = this.AddButton(new ConfirmButton("Delete", "Sure? Delete", () => this.Confirmed(this.service.DeleteAsync)), 204 + (2 * Gap), 120);
            this.saveName = this.AddButton(new StandardButton { Text = "Save name" }, 0, 110);
            this.cancelName = this.AddButton(new StandardButton { Text = "Cancel" }, 110 + Gap, 94);

            this.result = this.AddLabel(this, 0, width, UiStyle.TextSecondary);
            this.result.WrapText = true;
            this.result.Height = 40;

            this.newProfile.Click += (s, e) => this.NewProfile();
            this.rename.Click += (s, e) => this.StartRenaming(this.service.Loaded);
            this.cancelName.Click += (s, e) => this.StopRenaming();
            this.saveName.Click += (s, e) => this.SaveName();
            this.nameBox.EnterPressed += (s, e) => this.SaveName();
            this.turnOff.Click += (s, e) => this.Answered(true);
            this.keepOn.Click += (s, e) => this.Answered(false);
            this.loaded.ValueChanged += (s, e) => this.Picked(this.loaded, id => this.service.LoadProfileAsync(id));
            this.newCharacters.ValueChanged += (s, e) => this.Picked(this.newCharacters, id => this.service.SetNewCharactersAsync(id));
            this.perCharacter.CheckedChanged += (s, e) => this.PerCharacterChanged();

            this.Refresh();
        }

        // From the top down; what isn't there now takes no room.
        private void Place(PathingProfilePage.Parts show)
        {
            var y = 0;
            var renaming = this.renamingId != null;

            void Row(bool there, int height, params Control[] controls)
            {
                foreach (var control in controls)
                {
                    control.Visible = there;
                    control.Top = y;
                }

                y += there ? height : 0;
            }

            Row(true, RowHeight, this.perCharacter);
            Row(this.asking, RowHeight, this.question);
            Row(this.asking, RowHeight + RowGap, this.turnOff, this.keepOn);
            Row(show.Waiting, RowHeight, this.waiting);
            Row(show.Characters, RowHeight + 2, this.you, this.yourProfile, this.add, this.back);
            Row(show.Characters, this.others.Height, this.others);
            Row(show.NewCharacters, RowHeight, this.newCharactersLabel, this.newCharacters);
            y += RowGap;

            if (this.hideRow != null)
            {
                Row(true, this.hideRow.Height + RowGap, this.hideRow);
            }

            Row(show.Picker && !renaming, 0, this.loaded);
            Row(renaming, 0, this.nameBox);
            Row(show.Picker || renaming, RowHeight + RowGap, this.loadedLabel);
            Row(show.Picker && !renaming, 0, this.rename, this.delete);
            Row(renaming, 0, this.saveName, this.cancelName);
            Row(!renaming, 0, this.newProfile);
            y += RowHeight + RowGap;
            Row(this.result.Text.Length > 0, this.result.Height, this.result);
            this.Height = y;
        }

        private Label AddLabel(Container parent, int x, int width, Color color) => new Label
        {
            Parent = parent,
            Left = x,
            Width = Math.Max(width, 0),
            Height = RowHeight,
            Font = UiStyle.BodyFont,
            TextColor = color,
        };

        private Dropdown AddDropdown(int x, int width) => new Dropdown { Parent = this, Left = x, Width = Math.Max(Math.Min(width - x - PathingProfilePage.RightMargin, 260), 80) };

        private T AddButton<T>(T button, int x, int width)
            where T : StandardButton
        {
            button.Parent = this;
            button.Left = x;
            button.Width = width;
            button.Height = 26;
            return button;
        }

        private void Picked(Dropdown dropdown, Func<string, Task<string>> run)
        {
            if (!this.filling)
            {
                var name = dropdown.SelectedItem;
                this.Run(() => run(this.service.Profiles.FirstOrDefault(p => p.Name == name)?.Id));
            }
        }

        private void PerCharacterChanged()
        {
            if (this.filling)
            {
                return;
            }

            // Off makes this character's changes everyone's, so that's asked when there are any (or Wisp can't tell yet).
            if (!this.perCharacter.Checked && this.service.LiveCharacter != null && this.service.LayerCount != 0)
            {
                this.asking = true;
                this.Refresh();
                return;
            }

            var on = this.perCharacter.Checked;
            this.asking = false;
            this.Run(() => this.service.SetPerCharacterAsync(on));
        }

        private void Answered(bool off)
        {
            this.asking = false;

            if (off)
            {
                this.Confirmed(() => this.service.SetPerCharacterAsync(false));
            }
            else
            {
                this.Refresh();
            }
        }

        // And the box for its name; Cancel leaves it with the one it got.
        private void NewProfile()
        {
            var before = this.service.Profiles.Select(p => p.Id).ToList();
            this.Run(this.service.CopyAsync, () =>
            {
                var made = this.service.Profiles.FirstOrDefault(p => !before.Contains(p.Id));
                if (made != null)
                {
                    this.StartRenaming(made);
                }
            });
        }

        private void StartRenaming(PathingProfileEntry profile)
        {
            this.renamingId = profile.Id;
            this.nameBox.Text = profile.Name;
            this.Refresh();
            this.nameBox.Focused = true;
        }

        private void StopRenaming()
        {
            this.renamingId = null;
            this.nameBox.Focused = false;
            this.Refresh();
        }

        private void SaveName()
        {
            var (id, name) = (this.renamingId, this.nameBox.Text);

            if (id != null && !this.working)
            {
                this.StopRenaming();
                this.Run(() => this.service.RenameAsync(id, name));
            }
        }

        // Not when the character or profile changed since the question.
        private void Confirmed(Func<Task<string>> change)
        {
            if (this.shown == this.Live)
            {
                this.Run(change);
            }
            else
            {
                this.Refresh();
            }
        }

        private (string Profile, string Character) Live => (this.service.Loaded.Id, this.service.LiveCharacter);

        private async void Run(Func<Task<string>> change, Action afterwards = null)
        {
            if (this.working)
            {
                return;
            }

            this.working = true;
            this.afterwards = afterwards;
            this.Refresh();

            try
            {
                _ = await change();
            }
            catch (Exception ex)
            {
                Logger.GetLogger<PathingProfilePanel>().Warn(ex, "Pathing profiles: a change from the settings page failed.");
            }
            finally
            {
                // Nothing is drawn from here: this can be a background thread, and the page can be gone.
                this.finished = true;
            }
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            this.sinceRefresh += gameTime.ElapsedGameTime.TotalSeconds;

            if (this.hideResult != null)
            {
                this.line.See(this.service.LastResult, this.hideService.LastResult);
                this.line.Say(this.hideResult);
                this.hideResult = null;
                this.sinceRefresh = RefreshSeconds;
            }

            if (this.finished)
            {
                this.finished = false;
                this.working = false;
                this.line.See(this.service.LastResult, this.hideService?.LastResult);
                this.line.Say(this.service.LastResult);
                this.Refresh();

                var next = this.afterwards;
                this.afterwards = null;
                next?.Invoke();
            }
            else if (this.sinceRefresh >= RefreshSeconds)
            {
                this.Refresh();
            }
        }

        protected override void DisposeControl()
        {
            // Or the game doesn't get the keyboard back when the page closes while a name is typed.
            this.nameBox.Focused = false;
            base.DisposeControl();
        }

        private void Refresh()
        {
            this.sinceRefresh = 0;
            this.service.PollLayerCount();

            if (this.shown != this.Live)
            {
                this.shown = this.Live;
                this.asking = false;
                this.delete.Reset();
                this.add.Reset();
                this.back.Reset();
            }

            // The turn-off question also ends when it was turned off some other way.
            this.asking &= this.service.PerCharacter;

            var busy = this.working || (this.hideService?.Busy ?? false);
            var why = busy ? Working : this.service.Unavailable;
            var can = why is null;
            var names = this.service.Profiles.Select(p => p.Name).ToList();
            var loadedName = this.service.Loaded.Name;
            var count = this.service.LayerCount;
            var show = PathingProfilePage.Show(this.service.PerCharacter, this.service.LiveCharacter != null, names.Count);
            var textColor = can || busy ? UiStyle.TextPrimary : UiStyle.TextMuted;

            this.filling = true;

            try
            {
                Fill(this.loaded, names, loadedName);
                Fill(this.newCharacters, new[] { PathingChoices.LoadedOne }.Concat(names).ToList(), this.service.Profiles.FirstOrDefault(p => p.Id == this.service.NewCharacters)?.Name ?? PathingChoices.LoadedOne);
                this.perCharacter.Checked = this.service.PerCharacter;
            }
            finally
            {
                this.filling = false;
            }

            var (before, after) = PathingProfilePage.TurnOffQuestion(count);
            SetText(this.question, before, loadedName, after, textColor);

            // Wisp hasn't switched to the character that's played (Leave alone): the changes aren't its own then.
            var rows = PathingProfilePage.Rows(this.service.Playing, this.service.LiveCharacter, this.service.Characters);
            var yours = rows[0].Character == this.service.LiveCharacter;
            SetText(this.you, string.Empty, rows[0].Character ?? string.Empty, " (you)", textColor);
            SetText(this.yourProfile, string.Empty, rows[0].Profile ?? string.Empty, yours ? PathingProfilePage.Changes(count) : string.Empty, textColor);
            this.ShowOthers(rows.Where(r => !r.IsYou).ToList(), textColor);

            this.waiting.TextColor = this.newCharactersLabel.TextColor = this.loadedLabel.TextColor = textColor;
            this.add.SetText(Fit("Add to " + loadedName, this.add.Width));
            this.back.SetText(Fit("Back to " + loadedName, this.back.Width));

            Set(this.perCharacter, can, PerCharacterTooltip, why);
            Set(this.turnOff, can, null, why);
            Set(this.keepOn, can, KeepTooltip, why);
            Set(this.add, can && yours && count > 0, $"Make this character's changes part of {loadedName}, for every character that uses it. Where a character has its own change, that stays.", why);
            Set(this.back, can && yours && count > 0, $"Forget this character's changes and go back to {loadedName}.", why);
            Set(this.newCharacters, can, $"{this.newCharacters.SelectedItem}\n{NewCharactersTooltip}", why);
            Set(this.loaded, can, $"{loadedName}\n{LoadedTooltip}", why);
            Set(this.newProfile, can, NewTooltip, why);
            Set(this.rename, can, RenameTooltip, why);
            Set(this.delete, can, DeleteTooltip, why);
            Set(this.saveName, can, null, why);

            this.line.See(this.service.LastResult, this.hideService?.LastResult);
            this.result.Text = why ?? this.line.Text ?? string.Empty;
            this.Place(show);
        }

        private void ShowOthers(IReadOnlyList<PathingProfilePage.Row> rows, Color color)
        {
            var now = string.Join("\n", rows.Select(r => $"{r.Character}\t{r.Profile}").Concat(new[] { color.PackedValue.ToString() }));
            if (now == this.shownOthers)
            {
                return;
            }

            this.shownOthers = now;
            this.others.ClearChildren();
            var columns = PathingProfilePage.Columns(this.Width);
            var y = 0;

            foreach (var row in rows)
            {
                var name = this.AddLabel(this.others, PathingProfilePage.Indent, columns.Profile - PathingProfilePage.Indent, color);
                var profile = this.AddLabel(this.others, columns.Profile, this.Width - columns.Profile, color);
                name.Top = profile.Top = y;
                SetText(name, string.Empty, row.Label, string.Empty, color);
                SetText(profile, string.Empty, row.Profile ?? string.Empty, string.Empty, color);
                y += RowHeight;
            }

            this.others.Height = y;
        }

        // The name in the middle is trimmed when it doesn't fit; the tooltip has it whole then.
        private static void SetText(Label label, string before, string name, string after, Color color)
        {
            var room = label.Width - 10 - (int)UiStyle.BodyFont.MeasureString(before).Width - (int)UiStyle.BodyFont.MeasureString(after).Width;
            var fits = StringUtils.TrimNameToWidth(name, Math.Max(room, 20), UiStyle.BodyFont);
            label.Text = before + fits + after;
            label.TextColor = color;
            label.BasicTooltipText = fits == name ? null : before + name + after;
        }

        private static string Fit(string text, int buttonWidth) => StringUtils.TrimNameToWidth(text, Math.Max(buttonWidth - 12, 20));

        // Left as it is while its list is open.
        private static void Fill(Dropdown dropdown, IReadOnlyList<string> items, string selected)
        {
            if (dropdown.PanelOpen)
            {
                return;
            }

            if (!dropdown.Items.SequenceEqual(items))
            {
                dropdown.Items.Clear();
                foreach (var item in items)
                {
                    dropdown.Items.Add(item);
                }
            }

            dropdown.SelectedItem = selected;
        }

        private static void Set(Control control, bool enabled, string tooltip, string why)
        {
            control.Enabled = enabled;
            control.BasicTooltipText = why is null ? tooltip : tooltip is null ? why : $"{tooltip}\n{why}";
        }
    }
}
