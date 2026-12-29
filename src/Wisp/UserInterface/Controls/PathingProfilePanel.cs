using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): the Pathing part of the Profiles settings page. Since 0.24.0 (docs/PROFILES-PAGE-DESIGN.md)
    // the checkbox comes first, then the Hide and Restore buttons, and the profile below them. Reads the service twice a second,
    // since a character switch or Pathing loading can change it at any time.
    public class PathingProfilePanel : Panel
    {
        private const string LoadedTooltip = "The set of markers and trails that's on in Pathing. Pick another to load it. What you turn on or off in Pathing is saved in the loaded one.";
        private const string CopyTooltip = "Make a new profile from what's on now, and go on with that one. There's no undo, so copy first when you want to try things out.";
        private const string RenameTooltip = "Give the loaded profile another name.";
        private const string DeleteTooltip = "Delete the loaded profile and load the first of the others, for every character that used it.";
        private const string OnlyOneTooltip = "\nThis is the only one.";
        private const string PerCharacterText = "Each character keeps its own changes on top";
        private const string PerCharacterTooltip = "Characters share the profile, and what you turn on or off in Pathing is only for the character you're on. Wisp switches when you do, and each character comes back to the profile it last used.\nTurn off to use the loaded profile, with this character's changes, for every character.";
        private const string AddTooltip = "Make this character's changes part of the profile, for every character that uses it. Where a character has its own change, that stays.";
        private const string DropTooltip = "Forget this character's changes and go back to the profile.";
        private const string NewCharactersText = "New characters use";
        private const string NewCharactersTooltip = "The profile for a character Wisp hasn't seen yet.";

        private const int RowHeight = 27;
        private const int RowGap = 6;
        private const int ButtonWidth = 94;
        private const int LabelWidth = 130;

        // Blish draws the checkbox of a setting this far in, and the first one on the page is that.
        private const int CheckboxIndent = 5;
        private const double RefreshSeconds = 0.5;
        private const double AskSeconds = 8;

        private readonly PathingProfileService service;
        private readonly Dropdown loaded;
        private readonly TextBox nameBox;
        private readonly StandardButton copy;
        private readonly StandardButton rename;
        private readonly ConfirmButton delete;
        private readonly StandardButton saveName;
        private readonly StandardButton cancelName;
        private readonly Checkbox perCharacter;
        private readonly Label question;
        private readonly PathingHideRow hideRow;
        private readonly Label heading;
        private readonly Label loadedLabel;
        private readonly Label changes;
        private readonly ConfirmButton add;
        private readonly ConfirmButton drop;
        private readonly StandardButton turnOff;
        private readonly Label newLabel;
        private readonly Dropdown newCharacters;
        private readonly Label result;

        // Set while the controls are filled in, so that doesn't count as a pick.
        private bool filling;
        private bool renaming;
        private string renamingId;
        private bool working;
        private double askTurnOffLeft;
        private double sinceRefresh;

        // The profile and character the page shows, which is what a question is about.
        private (string Profile, string Character) shown;

        public PathingProfilePanel(PathingProfileService service, IPathingHideService hideService, int width)
        {
            this.service = service;
            this.Width = width;

            // Place puts each at its height.
            this.perCharacter = new Checkbox { Parent = this, Text = PerCharacterText, Location = new Point(CheckboxIndent, 0), Height = RowHeight };
            this.question = this.AddLabel(string.Empty, 25, Math.Max(width - 29, 0), UiStyle.TextSecondary);
            this.turnOff = this.AddButton(new StandardButton { Text = "Turn off", Visible = false }, 25, 150);

            if (hideService != null)
            {
                this.hideRow = new PathingHideRow(hideService, width) { Parent = this };
            }

            this.heading = this.AddLabel("Pathing profile", 0, width, UiStyle.TextPrimary, UiStyle.SectionFont);
            this.loadedLabel = this.AddLabel("Loaded", 0, LabelWidth, UiStyle.TextPrimary);
            this.loaded = this.AddDropdown(LabelWidth, width);
            this.nameBox = new TextBox { Parent = this, Left = LabelWidth, Width = this.loaded.Width, MaxLength = PathingChoices.MaxName, Visible = false };
            this.copy = this.AddButton(new StandardButton { Text = "Copy" }, 0, ButtonWidth);
            this.rename = this.AddButton(new StandardButton { Text = "Rename" }, ButtonWidth + 6, ButtonWidth);
            this.delete = this.AddButton(new ConfirmButton("Delete", "Sure? Delete", () => this.Confirmed(this.service.DeleteAsync)), (ButtonWidth + 6) * 2, 120);
            this.saveName = this.AddButton(new StandardButton { Text = "Save name", Visible = false }, 0, ButtonWidth);
            this.cancelName = this.AddButton(new StandardButton { Text = "Cancel", Visible = false }, ButtonWidth + 6, ButtonWidth);

            this.changes = this.AddLabel(string.Empty, 20, Math.Max(width - 24, 0), UiStyle.TextSecondary);
            this.add = this.AddButton(new ConfirmButton("Add to the profile", "Sure? Add them", () => this.Confirmed(this.service.AddLayerToProfileAsync)), 20, 150);
            this.drop = this.AddButton(new ConfirmButton("Drop", "Sure? Drop them", () => this.Confirmed(this.service.DropLayerAsync)), 176, 130);
            this.newLabel = this.AddLabel(NewCharactersText, 20, LabelWidth, UiStyle.TextPrimary);
            this.newCharacters = this.AddDropdown(20 + LabelWidth, width);

            this.result = this.AddLabel(string.Empty, 0, width, UiStyle.TextSecondary);
            this.result.WrapText = true;
            this.result.Height = 40;

            this.copy.Click += (s, e) => this.Run(this.service.CopyAsync);
            this.rename.Click += (s, e) => this.StartRenaming();
            this.cancelName.Click += (s, e) => this.StopRenaming();
            this.saveName.Click += (s, e) => this.SaveName();
            this.nameBox.EnterPressed += (s, e) => this.SaveName();
            this.turnOff.Click += (s, e) => this.Confirmed(() => this.service.SetPerCharacterAsync(false));
            this.loaded.ValueChanged += (s, e) => this.Picked(this.loaded, id => this.service.LoadProfileAsync(id));
            this.newCharacters.ValueChanged += (s, e) => this.Picked(this.newCharacters, id => this.service.SetNewCharactersAsync(id));
            this.perCharacter.CheckedChanged += (s, e) => this.PerCharacterChanged();

            this.Refresh();
        }

        // From the top down; what isn't there now takes no room.
        private void Place(bool asking, bool perCharacter)
        {
            var y = 0;

            void Row(bool there, int height, params Control[] controls)
            {
                foreach (var control in controls)
                {
                    control.Top = y;
                }

                y += there ? height : 0;
            }

            Row(true, RowHeight + RowGap, this.perCharacter);
            Row(asking, RowHeight, this.question);
            Row(asking, RowHeight + RowGap, this.turnOff);

            if (this.hideRow != null)
            {
                Row(true, this.hideRow.Height + RowGap, this.hideRow);
            }

            Row(true, RowHeight, this.heading);
            Row(true, RowHeight + RowGap, this.loadedLabel, this.loaded, this.nameBox);
            Row(true, RowHeight + RowGap, this.copy, this.rename, this.delete, this.saveName, this.cancelName);
            Row(perCharacter, RowHeight, this.changes);
            Row(perCharacter, RowHeight + RowGap, this.add, this.drop);
            Row(perCharacter, RowHeight + RowGap, this.newLabel, this.newCharacters);
            Row(true, this.result.Height, this.result);
            this.Height = y;
        }

        private Label AddLabel(string text, int x, int width, Color color, MonoGame.Extended.BitmapFonts.BitmapFont font = null) => new Label
        {
            Parent = this,
            Text = text,
            Left = x,
            Width = width,
            Height = RowHeight,
            Font = font ?? UiStyle.BodyFont,
            TextColor = color,
        };

        private Dropdown AddDropdown(int x, int width) => new Dropdown { Parent = this, Left = x, Width = Math.Max(Math.Min(width - x - 4, 260), 80) };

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
            if (!this.perCharacter.Checked && this.service.LayerCount != 0)
            {
                this.askTurnOffLeft = AskSeconds;
                this.Refresh();
                return;
            }

            var on = this.perCharacter.Checked;
            this.Run(() => this.service.SetPerCharacterAsync(on));
        }

        private void StartRenaming()
        {
            this.renaming = true;
            this.renamingId = this.service.Loaded.Id;
            this.nameBox.Text = this.service.Loaded.Name;
            this.nameBox.Focused = true;
            this.Refresh();
        }

        private void StopRenaming()
        {
            this.renaming = false;
            this.nameBox.Focused = false;
            this.Refresh();
        }

        private void SaveName()
        {
            var (id, name) = (this.renamingId, this.nameBox.Text);
            this.StopRenaming();
            this.Run(() => this.service.RenameAsync(id, name));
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

        private async void Run(Func<Task<string>> change)
        {
            if (this.working)
            {
                return;
            }

            this.working = true;
            this.askTurnOffLeft = 0;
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
                this.working = false;
            }

            this.Refresh();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            var seconds = gameTime.ElapsedGameTime.TotalSeconds;
            this.askTurnOffLeft = Math.Max(0, this.askTurnOffLeft - seconds);
            this.sinceRefresh += seconds;

            if (this.sinceRefresh >= RefreshSeconds)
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
                this.askTurnOffLeft = 0;
                this.delete.Reset();
                this.add.Reset();
                this.drop.Reset();
            }

            var why = this.working ? "Working..." : this.service.Unavailable;
            var can = why is null;
            var names = this.service.Profiles.Select(p => p.Name).ToList();
            var asking = this.askTurnOffLeft > 0 && this.service.PerCharacter;
            var count = this.service.LayerCount;

            this.filling = true;

            try
            {
                Fill(this.loaded, names, this.service.Loaded.Name);
                Fill(this.newCharacters, new[] { PathingChoices.LoadedOne }.Concat(names).ToList(), this.service.Profiles.FirstOrDefault(p => p.Id == this.service.NewCharacters)?.Name ?? PathingChoices.LoadedOne);
                this.perCharacter.Checked = this.service.PerCharacter;
            }
            finally
            {
                this.filling = false;
            }

            this.loaded.Visible = this.copy.Visible = this.rename.Visible = this.delete.Visible = !this.renaming;
            this.nameBox.Visible = this.saveName.Visible = this.cancelName.Visible = this.renaming;
            this.changes.Visible = this.newLabel.Visible = this.newCharacters.Visible = this.service.PerCharacter;
            this.add.Visible = this.drop.Visible = this.service.PerCharacter && !asking;
            this.question.Visible = this.turnOff.Visible = asking;
            this.Place(asking, this.service.PerCharacter);

            this.question.Text = $"This character's changes{(count.HasValue ? $" ({count:#,0})" : string.Empty)} become part of {this.service.Loaded.Name}, for everyone.";
            this.changes.Text = count.HasValue ? $"{count:#,0} {(count == 1 ? "change" : "changes")} on this character"
                : "This character's changes are counted when Pathing is ready";

            Set(this.loaded, can, LoadedTooltip, why);
            Set(this.copy, can, CopyTooltip, why);
            Set(this.rename, can, RenameTooltip, why);
            Set(this.saveName, can, null, why);
            Set(this.delete, can && names.Count > 1, DeleteTooltip + (names.Count > 1 ? string.Empty : OnlyOneTooltip), why);
            Set(this.perCharacter, can, PerCharacterTooltip, why);
            Set(this.add, can && count > 0, AddTooltip, why);
            Set(this.drop, can && count > 0, DropTooltip, why);
            Set(this.turnOff, can, null, why);
            Set(this.newCharacters, can, NewCharactersTooltip, why);

            this.result.Text = this.working ? "Working..." : this.service.LastResult ?? why ?? string.Empty;
        }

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
