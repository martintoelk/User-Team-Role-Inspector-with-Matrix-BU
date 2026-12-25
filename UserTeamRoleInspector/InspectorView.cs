using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AddonLook;
using AddonMirror;
using UserTeamRoleInspector.Core;
using Count = AddonMirror.Text;
using Menu = AddonLook.Menu;

namespace UserTeamRoleInspector
{
    /// <summary>
    /// The screen: the answer in one sentence on top, the list to pick from on the left, and on the right every role or
    /// person with where it comes from. A row there turns the question around. What it shows is in <see cref="Desk"/>. It is
    /// made of the parts of the shared Mirror design, which are the same in every tool.
    /// </summary>
    internal sealed class InspectorView : Panel
    {
        private readonly Desk _desk;
        private readonly Headline _headline = new Headline();
        private readonly LookButton[] _buttons;
        private readonly RecordPane _records;
        private readonly AnswerPane _answer;
        private readonly Panel _blank = new Panel { Visible = false };
        private readonly Headline _blankText = new Headline { IsCentred = true };
        private readonly LookButton _load;
        private MessageLine[] _messages = new MessageLine[0];

        /// <param name="load">In the middle of the screen as long as nothing is loaded.</param>
        /// <param name="buttons">For the answer, from left to right.</param>
        public InspectorView(Desk desk, LookButton load, params LookButton[] buttons)
        {
            _desk = desk;
            _load = load;
            _buttons = buttons;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            Look.Follow(this, () => BackColor = Look.IsOn ? Look.Ground : SystemColors.Control);
            _records = new RecordPane(desk);
            _records.Opened += mode => Opened?.Invoke(mode);
            _records.Picked += record => Picked?.Invoke(record);
            _answer = new AnswerPane(desk);
            _answer.Asked += target => Asked?.Invoke(target);
            _blank.Controls.Add(_blankText);
            _blank.Controls.Add(load);
            Controls.Add(_headline);
            Controls.AddRange(buttons);
            Controls.Add(_records);
            Controls.Add(_answer);
            Controls.Add(_blank);
            for (var i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
        }

        /// <summary>The user opens another list.</summary>
        public event Action<Mode> Opened;

        /// <summary>The user picks a record of the list, or the same one again.</summary>
        public event Action<IRecord> Picked;

        /// <summary>A row of the answer turns the question around.</summary>
        public event Action<Target> Asked;

        /// <summary>Results and errors stand below the sentence.</summary>
        public void SetMessageLines(params MessageLine[] lines)
        {
            _messages = lines;
            foreach (var line in lines)
            {
                line.Dock = DockStyle.None;
                Controls.Add(line);
                line.TabIndex = _buttons.Length;
                line.VisibleChanged += (s, e) => PerformLayout();
                line.SizeChanged += (s, e) => PerformLayout();
            }
        }

        /// <summary>Before anything is loaded, or after a switch: takes the place of everything.</summary>
        public void ShowBlank(string title, string text)
        {
            _blankText.Say(new[] { new Run(title) }, null, new[] { new Run(text) });
            SetBlank(true);
        }

        private void SetBlank(bool isBlank)
        {
            _blank.Visible = isBlank;
            _headline.Visible = _records.Visible = _answer.Visible = !isBlank;
            foreach (var button in _buttons) button.Visible = !isBlank;
            PerformLayout();
        }

        /// <summary>Shows everything again.</summary>
        public void Reload()
        {
            SetBlank(false);
            _records.ShowRows();
            ShowAnswer();
        }

        /// <summary>Another checkbox: only the list on the left changes.</summary>
        public void ShowRecords() => _records.ShowRows();

        private void ShowAnswer()
        {
            _headline.Say(new[] { new Run(_desk.Sentence) }, null, new[] { new Run(_desk.Facts) });
            _answer.Reload();
            PerformLayout();
        }

        /// <summary>The keys of the whole tool. Call it first in its ProcessCmdKey, so that they also work from the toolbar.</summary>
        public bool HandleKey(Keys keys)
        {
            if (_blank.Visible || !Enabled) return false;
            var zone = _records.ContainsFocus ? 0 : _answer.ContainsFocus ? 1 : 2;
            switch (keys)
            {
                case Keys.Control | Keys.F:
                    if (zone != 1 || !_answer.FocusFind()) _records.FocusFind();
                    return true;
                case Keys.F6:
                case Keys.F6 | Keys.Shift:
                    var next = (zone + (keys == Keys.F6 ? 1 : 2)) % 3;
                    if (next == 0) _records.FocusList();
                    else if (next == 1) _answer.FocusList();
                    else _buttons.Last().Focus();
                    return true;
                case Keys.Escape:
                    return zone == 0 ? _records.ClearFind() : zone == 1 && _answer.ClearFind();
                default:
                    return false;
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_load == null || Width < 50 || Height < 50) return;
            int edge = this.Px(Width < this.Px(900) ? 14 : 22), gap = this.Px(8), row = this.Px(34), top = this.Px(12);
            if (_blank.Visible)
            {
                _blank.SetBounds(0, 0, Width, Height);
                var line = PlaceMessages(edge, top);
                var width = Math.Min(Width - 2 * edge, this.Px(620));
                var high = _blankText.FixedHeight + this.Px(14);
                var at = Math.Max(line, (Height - high - row) * 2 / 5);
                _blankText.SetBounds((Width - width) / 2, at, width, high);
                _load.SetBounds((Width - _load.Wanted.Width) / 2, at + high + gap, _load.Wanted.Width, row);
                return;
            }

            var wanted = _buttons.Sum(button => button.Wanted.Width + gap);
            var isStacked = Width - 2 * edge - wanted < Math.Max(this.Px(330), Width * 38 / 100);
            // The facts about a role can be long. A narrow window keeps one line more free for them, so that nothing jumps.
            var height = _headline.FixedHeight + (Width < this.Px(1080) ? Look.Body.Height : 0);
            _headline.SetBounds(edge, top, Width - 2 * edge - (isStacked ? 0 : wanted + this.Px(12)), height);
            var right = Width - edge;
            var buttonTop = isStacked ? top + height + this.Px(2) : top + this.Px(1);
            foreach (var button in _buttons.AsEnumerable().Reverse())
            {
                var width = Math.Min(button.Wanted.Width, right - edge);
                right -= width;
                button.SetBounds(right, buttonTop, width, row);
                right -= gap;
            }
            top = PlaceMessages(edge, (isStacked ? buttonTop + row : top + height) + this.Px(12));

            int space = this.Px(12), room = Width - 2 * edge - space, high2 = Math.Max(this.Px(60), Height - this.Px(16) - top);
            // The list has four columns, the answer two.
            var left = room * (Width < this.Px(1080) ? 46 : 41) / 100;
            _records.SetBounds(edge, top, left, high2);
            _answer.SetBounds(edge + left + space, top, room - left, high2);
        }

        private int PlaceMessages(int edge, int top)
        {
            // Not Visible: that is false as long as the tool itself is hidden.
            foreach (var line in _messages.Where(line => line.IsShown))
            {
                line.SetBounds(edge, top, Width - 2 * edge, line.Height);
                line.BringToFront();
                top += line.Height + this.Px(10);
            }
            return top;
        }
    }

    /// <summary>One side: a switch on top, a search, and a list with a place for a sentence instead of rows.</summary>
    internal abstract class SidePane : Panel
    {
        protected readonly FindBox Find = new FindBox();
        private readonly Label _none = new Label { AutoSize = false, UseMnemonic = false, Font = Look.Body, Visible = false };
        private Segments _switch;
        private readonly Color _ground;
        private bool _isShowing;

        protected SidePane(Color ground)
        {
            _ground = ground;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Find.TextChanged += (s, e) =>
            {
                if (!_isShowing) OnFind(Find.Text);
            };
            Find.Box.KeyDown += (s, e) =>
            {
                if (e.KeyData != Keys.Down && e.KeyData != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                FocusList();
            };
        }

        /// <param name="parts">Everything between the search and the list, in the order of the Tab key.</param>
        protected void Build(Segments top, params Control[] parts)
        {
            _switch = top;
            Controls.Add(top);
            Controls.Add(Find);
            // In front of the empty list.
            Controls.Add(_none);
            Controls.AddRange(parts);
            for (var i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
            Look.Follow(this, () =>
            {
                BackColor = Look.IsOn ? Look.Ground : SystemColors.Control;
                var ground = Look.IsOn ? _ground : SystemColors.Control;
                foreach (var part in Controls.OfType<IGrounded>()) part.Ground = ground;
                foreach (var list in Controls.OfType<RowList>()) list.Ground = ground;
                foreach (var label in Controls.OfType<Label>())
                {
                    label.BackColor = ground;
                    label.ForeColor = Look.IsOn ? Look.InkMuted : SystemColors.ControlText;
                }
            });
        }

        protected abstract Control List { get; }

        protected abstract void OnFind(string text);

        /// <summary>Without telling <see cref="OnFind"/>.</summary>
        protected void SetFind(string text)
        {
            _isShowing = true;
            if (Find.Text != text) Find.Text = text;
            _isShowing = false;
        }

        /// <summary>Instead of rows. Empty: there are some.</summary>
        protected void SayNone(string text)
        {
            _none.Text = text;
            _none.Visible = text.Length > 0;
            List.AccessibleDescription = text.Length > 0 ? text : null;
        }

        public void FocusList() => List.Focus();

        /// <summary>False if there is nothing to search now.</summary>
        public bool FocusFind()
        {
            if (!Find.Visible) return false;
            Find.Start();
            return true;
        }

        /// <summary>False if there was nothing to clear.</summary>
        public bool ClearFind()
        {
            if (!Find.Visible || Find.Text.Length == 0) return false;
            Find.Text = "";
            return true;
        }

        /// <summary>Places the switch, and the sentence at the top of <paramref name="list"/>. Returns where the next line starts.</summary>
        protected int PlaceTop()
        {
            var edge = this.Px(12);
            _switch.SetBounds(edge, this.Px(10), Math.Min(_switch.Wanted, Width - 2 * edge), this.Px(30));
            return this.Px(48);
        }

        protected void PlaceNone(int top) => _none.SetBounds(this.Px(16), top + this.Px(8), Width - this.Px(28), this.Px(80));

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Look.IsOn) e.Graphics.DrawRectangle(SystemPens.WindowText, 0, 0, Width - 1, Height - 1);
            else if (_ground == Look.Surface) Look.Shape(e.Graphics, ClientRectangle, this.Px(11), Look.Surface, Look.Line);
        }
    }

    /// <summary>The users, teams or roles to pick from.</summary>
    internal sealed class RecordPane : SidePane
    {
        private static readonly Mode[] Modes = { Mode.User, Mode.Team, Mode.Role };
        private readonly Desk _desk;
        private readonly Segments _modes;
        private const string AllSolutions = "All solutions";
        /// <summary>With more solutions than this, the menu becomes a search.</summary>
        private const int MenuLimit = 12;
        private readonly FilterButton _solution = new FilterButton();
        private readonly RecordList _list;

        public RecordPane(Desk desk) : base(Look.Ground)
        {
            _desk = desk;
            _modes = new Segments(new[] { "Users", "Teams", "Roles" }, index => Opened?.Invoke(Modes[index])) { AccessibleName = "What to look at" };
            _list = new RecordList(desk);
            _list.Picked += record => Picked?.Invoke(record);
            _list.Sorted += (s, e) => ShowRows();
            _solution.Click += (s, e) => AskSolution();
            Build(_modes, _solution, _list);
        }

        public event Action<Mode> Opened;

        public event Action<IRecord> Picked;

        protected override Control List => _list;

        private void AskSolution()
        {
            void Pick(SolutionItem solution)
            {
                _desk.Solution = solution;
                ShowRows();
            }
            var all = _desk.Solutions;
            if (all?.Count > MenuLimit)
            {
                var none = new SolutionItem { Name = AllSolutions };
                var found = Finder.Ask(FindForm(), "Search all solutions", query => new[] { none }.Concat(all).Where(one => MirrorModel.WordsIn(query).All(word => MirrorModel.Has(one.Name, word)))
                    .Select(one => new Found(one.Name, one.Id == (_desk.Solution?.Id ?? Guid.Empty) ? "chosen" : "", one)).ToList());
                if (found != null) Pick(found.Value == none ? null : (SolutionItem)found.Value);
                return;
            }
            var menu = new Menu();
            if (all == null) menu.AddTitle("The solutions could not be read.");
            menu.Add(AllSolutions, () => Pick(null), isChecked: _desk.Solution == null);
            foreach (var one in all ?? new SolutionItem[0]) menu.Add(one.Name, () => Pick(one), isChecked: one.Id == _desk.Solution?.Id);
            menu.Show(_solution, new Point(0, _solution.Height + this.Px(2)));
        }

        protected override void OnFind(string text)
        {
            _desk.Find = text;
            ShowRows();
        }

        public void ShowRows()
        {
            var noun = Desk.NounOf(_desk.Mode);
            _modes.Show(Array.IndexOf(Modes, _desk.Mode));
            SetFind(_desk.Find);
            int all = _desk.List.Count, visible = _desk.Visible().Count;
            var hasList = _desk.HasList(_desk.Mode);
            // The business unit of a role stands right beside it.
            var what = noun + (_desk.Mode == Mode.Role ? "s or business units" : "s");
            Find.Say(!hasList ? $"Search {what}" : visible == all ? $"Search {all:N0} {what}" : $"Search {visible:N0} of {all:N0} {what}", $"Search {what}");
            _solution.IsShown = _solution.Visible = hasList && _desk.Solutions?.Count != 0;
            _solution.Say(AllSolutions, _desk.Solution?.Name);
            _list.AccessibleName = noun == "user" ? "Users" : noun == "team" ? "Teams" : "Roles";
            _list.Fill();
            SayNone(_list.VirtualListSize > 0 ? "" : _desk.WhyNoRecords);
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_list == null || Width < 40) return;
            int edge = this.Px(12), gap = this.Px(8), line = this.Px(32), top = PlaceTop();
            var wanted = _solution.IsShown ? _solution.Wanted + gap : 0;
            // Beside the search if there is room, otherwise in a line of its own.
            var isWrapped = Width - 2 * edge - wanted < this.Px(170);
            Find.SetBounds(edge, top, Width - 2 * edge - (isWrapped ? 0 : wanted), line);
            if (isWrapped) top += line + this.Px(6);
            if (_solution.IsShown) _solution.SetBounds(isWrapped ? edge : Find.Right + gap, top, Math.Min(_solution.Wanted, Width - 2 * edge), line);
            top += line + this.Px(6);
            PlaceNone(top);
            _list.SetBounds(this.Px(6), top, Width - this.Px(8), Math.Max(this.Px(30), Height - top - this.Px(4)));
        }
    }

    /// <summary>What is selected in the list is what the answer is about.</summary>
    internal sealed class RecordList : RowList
    {
        private readonly Desk _desk;
        private List<IRecord> _rows = new List<IRecord>();
        private bool _isSyncing;
        private bool _isWaiting;

        public RecordList(Desk desk)
        {
            _desk = desk;
            MultiSelect = false;
            for (var i = 0; i < ColumnCount; i++) Columns.Add("", 40, i > 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
        }

        private const int ColumnCount = 4;

        /// <summary>By another column. <see cref="Fill"/> then shows it.</summary>
        public event EventHandler Sorted;

        /// <summary>Another row, or the chosen one again: then it is read again.</summary>
        public event Action<IRecord> Picked;

        protected override int RowCount => _rows.Count;

        public void Fill()
        {
            for (var i = 0; i < ColumnCount; i++)
            {
                var header = _desk.Columns[i].Header;
                Columns[i].Text = _desk.SortedBy == i ? $"{header} (sorted {(_desk.IsSortedDown ? "down" : "up")})" : header;
            }
            _isSyncing = true;
            Swap(() => _rows = _desk.Rows(), keepsPlace: false);
            // Without rows the heads would name nothing.
            HeaderStyle = _rows.Count == 0 ? ColumnHeaderStyle.None : ColumnHeaderStyle.Clickable;
            _isSyncing = false;
            Fit();
            ShowChosen();
        }

        /// <summary>Selects what the desk says is chosen.</summary>
        private void ShowChosen()
        {
            if (!IsHandleCreated) return;
            _isSyncing = true;
            SelectedIndices.Clear();
            var index = _rows.FindIndex(IsChosen);
            if (index >= 0) SelectedIndices.Add(index);
            if (_rows.Count > 0) Items[Math.Max(0, index)].Focused = true;
            if (index >= 0) EnsureVisible(index);
            _isSyncing = false;
            Invalidate();
        }

        private bool IsChosen(IRecord record) => record.Id == _desk.Chosen?.Id;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ShowChosen();
        }

        // Windows reports that nothing is selected before it reports the new row.
        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            if (_isSyncing || _isWaiting) return;
            _isWaiting = true;
            BeginInvoke(new MethodInvoker(() =>
            {
                _isWaiting = false;
                if (IsDisposed) return;
                var index = SelectedIndices.Count > 0 ? SelectedIndices[0] : -1;
                // A click beside the rows would throw away what the whole screen is about.
                if (index < 0 || index >= _rows.Count) ShowChosen();
                else if (!IsChosen(_rows[index])) Picked?.Invoke(_rows[index]);
            }));
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            var index = RowAt(e.Location);
            var isAgain = e.Button == MouseButtons.Left && index >= 0 && index < _rows.Count && IsChosen(_rows[index]) && !_desk.IsReading;
            base.OnMouseClick(e);
            if (isAgain) Picked?.Invoke(_rows[index]);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var index = FocusedIndex;
            if (e.Handled || index < 0 || index >= _rows.Count) return;
            var isEnter = e.KeyData == Keys.Enter || e.KeyData == Keys.Space;
            // At first a row has the keyboard, but nothing is chosen. Windows would go to the second one, or nowhere in a list of one.
            if (SelectedIndices.Count == 0 && (isEnter || e.KeyData == Keys.Down || e.KeyData == Keys.Up)) FocusRow(index);
            else if (isEnter && IsChosen(_rows[index]) && !_desk.IsReading) Picked?.Invoke(_rows[index]);
            else if (!isEnter) return;
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override string NameOf(int index) => _rows[index].Name ?? "";

        protected override string FullText(int index) => string.Join("\n", new[] { NameOf(index) }.Concat(_desk.RemarksOf(_rows[index]).Select(remark => remark.Text)).Concat(new[] { _desk.CellOf(_rows[index], 1) }).Where(text => text.Length > 0));

        protected override ListViewItem MakeItem(int index) => new ListViewItem(new[] { _desk.Spoken(_rows[index]) }.Concat(Enumerable.Range(1, ColumnCount - 1).Select(i => _desk.CellOf(_rows[index], i))).ToArray());

        protected override bool IsCut(int index)
        {
            return Draw.WidthOf(NameOf(index), Look.Strong) + _desk.RemarksOf(_rows[index]).Sum(remark => Draw.WidthOf(remark.Text, Look.Small) + this.Px(8)) + this.Px(22) > Columns[0].Width
                || Draw.WidthOf(_desk.CellOf(_rows[index], 1), Look.Small) + this.Px(14) > Columns[1].Width;
        }

        protected override void OnColumnClick(ColumnClickEventArgs e)
        {
            base.OnColumnClick(e);
            _desk.Sort(e.Column);
            Sorted?.Invoke(this, EventArgs.Empty);
        }

        /* ---- drawing ---- */

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            base.OnDrawColumnHeader(e);
            Look.Rule(e.Graphics, e.Bounds);
            var column = _desk.Columns[e.ColumnIndex];
            bool isSorted = _desk.SortedBy == e.ColumnIndex, isFirst = e.ColumnIndex == 0;
            var room = isSorted ? this.Px(14) : 0;
            var bounds = new Rectangle(e.Bounds.X + this.Px(isFirst ? 14 : 4), e.Bounds.Y, e.Bounds.Width - this.Px(isFirst ? 18 : 8) - room, e.Bounds.Height);
            var font = isSorted || isFirst ? Look.Strong : Look.Body;
            Look.Text(e.Graphics, column.Header, font, isSorted || isFirst ? Look.Ink : Look.InkMuted, bounds, column.IsNumber ? TextFormatFlags.Right : TextFormatFlags.Left);
            if (!isSorted) return;
            var caret = column.IsNumber ? bounds.Right : Math.Min(bounds.Right, bounds.X + Draw.WidthOf(column.Header, font));
            Draw.Caret(e.Graphics, new Point(caret + this.Px(8), bounds.Y + bounds.Height / 2), _desk.IsSortedDown, Look.Ink, !_desk.IsSortedDown);
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.ItemIndex >= _rows.Count) return;
            var g = e.Graphics;
            var record = _rows[e.ItemIndex];
            var isChosen = IsChosen(record);
            var cell = CellBounds(e.ColumnIndex, e.Bounds);
            Draw.Within(g, cell, () => Draw.ChoiceRow(g, RowBounds(e.Bounds), Ground, isChosen, HasRing(e.Item), IsHot(e.ItemIndex)));
            var text = _desk.CellOf(record, e.ColumnIndex);
            var muted = isChosen ? Look.OnLead : Look.InkMuted;
            if (e.ColumnIndex > 0)
            {
                var room = new Rectangle(cell.X + this.Px(4), cell.Y, cell.Width - this.Px(8), cell.Height);
                if (_desk.Columns[e.ColumnIndex].IsNumber) Look.Text(g, text, Look.Small, muted, room, TextFormatFlags.Right);
                // The business unit tells roles of the same name apart, so it is as dark as the name.
                else Draw.Marked(g, text, Look.Small, isChosen ? Look.OnLead : record is RoleItem ? Look.Ink : Look.InkMuted, room, _desk.Find, isOnLead: isChosen);
                return;
            }
            var inner = new Rectangle(cell.X + this.Px(14), cell.Y, cell.Width - this.Px(18), cell.Height);
            var isSame = record is RoleItem && e.ItemIndex > 0 && NameOf(e.ItemIndex - 1) == text;
            var font = isChosen ? Look.Strong : Look.Body;
            var remarks = _desk.RemarksOf(record);
            var gap = this.Px(8);
            // The name only gives way to a warning. The rest is cut off first.
            var beside = remarks.Where(remark => remark.IsBad).Sum(remark => Draw.WidthOf(remark.Text, Look.Small) + 1 + gap);
            var width = Math.Min(Draw.WidthOf(text, font) + 1, inner.Width - beside);
            Draw.Marked(g, text, font, isChosen ? Look.OnLead : isSame ? Look.InkMuted : Look.Ink, new Rectangle(inner.X, inner.Y, width, inner.Height), _desk.Find, isOnLead: isChosen);
            var left = inner.X + width + gap;
            foreach (var remark in remarks)
            {
                var room = Math.Min(Draw.WidthOf(remark.Text, Look.Small) + 1, inner.Right - left);
                if (room < this.Px(20)) break;
                Draw.Marked(g, remark.Text, Look.Small, isChosen ? Look.OnLead : remark.IsBad ? Look.Loss : Look.InkMuted, new Rectangle(left, inner.Y, room, inner.Height), _desk.Find, isOnLead: isChosen);
                left += room + gap;
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Columns.Count == ColumnCount) Fit();
        }

        // The scroll bar comes and goes with the rows, so its place is always kept free.
        private void Fit()
        {
            var room = Math.Max(ColumnCount, Width - SystemInformation.VerticalScrollBarWidth - 4);
            // Room for the head and the sign of the order.
            var numbers = Enumerable.Range(2, 2).Select(i => Math.Min(room / 5, Draw.WidthOf(_desk.Columns[i].Header, Look.Strong) + this.Px(_desk.SortedBy == i ? 24 : 10))).ToArray();
            var rest = room - numbers.Sum();
            var widths = new[] { rest - rest * 42 / 100, rest * 42 / 100, numbers[0], numbers[1] };
            for (var i = 0; i < widths.Length; i++)
                if (Columns[i].Width != widths[i]) Columns[i].Width = widths[i];
        }
    }

    /// <summary>The answer, as a list or as the tree of business units.</summary>
    internal sealed class AnswerPane : SidePane
    {
        private readonly Desk _desk;
        private readonly Segments _views;
        private readonly AnswerList _list = new AnswerList();
        private readonly LinkButton _all = new LinkButton { Visible = false };
        private readonly Label _places = new Label { AutoSize = false, UseMnemonic = false, Font = Look.Small, Visible = false };
        private readonly UnitList _tree = new UnitList { Visible = false };
        private readonly Label _note = new Label { AutoSize = false, UseMnemonic = false, Font = Look.Small };
        private Answer _shown;
        private IList<BusinessUnitItem> _shownUnits;
        private bool _isTree;
        /// <summary>What is searched for in the view that is not open.</summary>
        private string _otherFind = "";

        public AnswerPane(Desk desk) : base(Look.Surface)
        {
            _desk = desk;
            _views = new Segments(new[] { "List", "Hierarchy" }, index =>
            {
                if (_isTree == (index == 1)) return;
                _isTree = !_isTree;
                var find = Find.Text;
                SetFind(_otherFind);
                _otherFind = find;
                ShowRows();
            }) { AccessibleName = "How to show it" };
            _views.Show(0);
            _list.Asked += target => Asked?.Invoke(target);
            _list.Sorted += (s, e) => ShowRows();
            _tree.Asked += target => Asked?.Invoke(target);
            _tree.Changed += (s, e) => ShowRows();
            _all.Click += (s, e) => _tree.TurnAll();
            Build(_views, _all, _places, _list, _tree, _note);
        }

        public event Action<Target> Asked;

        protected override Control List => _isTree ? (Control)_tree : _list;

        protected override void OnFind(string text)
        {
            if (_isTree) _tree.Search(text);
            ShowRows();
        }

        /// <summary>Another answer, or none yet.</summary>
        public void Reload()
        {
            if (_shown != _desk.Answer || _shownUnits != _desk.Units)
            {
                _shown = _desk.Answer;
                _shownUnits = _desk.Units;
                SetFind("");
                _otherFind = "";
                _list.SortByName();
                _tree.Start(new UnitTree(_desk.Units, _shown?.Marks));
            }
            ShowRows();
        }

        private void ShowRows()
        {
            var answer = _desk.Answer;
            _list.Visible = !_isTree;
            _tree.Visible = _isTree;
            var hasTree = _isTree && !_desk.IsReading && _desk.UnitsError == null;
            _tree.IsBlank = !hasTree;
            Find.Visible = _isTree ? hasTree : answer != null;
            _places.Text = hasTree ? _tree.Places : "";
            _places.Visible = _places.Text.Length > 0;
            _all.Visible = hasTree && _tree.OpensAll != null;
            _all.Text = _tree.OpensAll == true ? "Open all" : "Close all";
            _note.Text = answer?.EntraNote ?? "";
            var name = _desk.Mode == Mode.User ? "Roles" : _desk.Mode == Mode.Team ? "Roles and members" : "Who has this role";
            _list.AccessibleName = name;
            _tree.AccessibleName = "Business units";
            if (_isTree)
            {
                Find.Say(answer == null ? $"Search {_tree.UnitCount:N0} business units" : "Search business units and what is in them", "Search the hierarchy");
                SayNone(_desk.IsReading ? _desk.WhyNoRows : _desk.UnitsError ?? (_tree.VirtualListSize > 0 ? "" : Find.Text.Length > 0 ? "Nothing matches the search." : "There are no business units that you may read."));
            }
            else
            {
                var total = answer?.Groups.Sum(group => group.Rows.Count) ?? 0;
                Find.Say("Search " + Count.Plural(total, "row"), "Search " + name.ToLower());
                _list.Fill(answer, Find.Text);
                SayNone(answer == null ? _desk.WhyNoRows : _list.VirtualListSize == 0 ? "Nothing matches the search." : "");
            }
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_note == null || _list == null || Width < 40) return;
            int edge = this.Px(12), line = this.Px(32), top = PlaceTop();
            int HeightOf(Label label) => TextRenderer.MeasureText(label.Text, label.Font, new Size(Width - 2 * edge - this.Px(16), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            // Not Visible: that is false as long as the tool itself is hidden.
            var hasTree = _isTree && !_desk.IsReading && _desk.UnitsError == null;
            if (_isTree ? hasTree : _desk.Answer != null)
            {
                var link = hasTree && _tree.OpensAll != null ? _all.Wanted : 0;
                Find.SetBounds(edge, top, Width - 2 * edge - (link > 0 ? link + this.Px(4) : 0), line);
                _all.SetBounds(Width - edge - link, top, link, line);
                top += line + this.Px(6);
            }
            var foot = _note.Text.Length == 0 ? this.Px(8) : HeightOf(_note) + this.Px(14);
            // A very low window needs the rows more.
            if (Height - top - foot < this.Px(80)) foot = this.Px(8);
            if (_places.Text.Length > 0)
            {
                var high = Math.Min(HeightOf(_places), Math.Max(0, Height - top - foot - this.Px(100)));
                _places.SetBounds(edge + this.Px(1), top, Width - 2 * edge, high);
                top += high + this.Px(6);
            }
            _note.SetBounds(edge + this.Px(1), Height - foot + this.Px(6), Width - 2 * edge, Math.Max(0, foot - this.Px(12)));
            PlaceNone(top);
            var list = new Rectangle(this.Px(6), top, Width - this.Px(8), Math.Max(this.Px(30), Height - foot - top));
            _list.Bounds = list;
            _tree.Bounds = list;
            _foot = _note.Text.Length == 0 ? 0 : foot;
        }

        private int _foot;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Look.IsOn && _foot > 0) Look.Fill(e.Graphics, Look.Line, new Rectangle(1, Height - _foot, Width - 2, 1));
        }
    }

    /// <summary>The answer in groups that say where each row comes from.</summary>
    internal sealed class AnswerList : RowList
    {
        private const int NameColumn = 0, UnitColumn = 1, TurnColumn = 2;
        private static readonly string[] Heads = { "Name", "Business unit", "Other way round" };
        private const string ShowTeam = "Show team";
        private List<AnswerLine> _lines = new List<AnswerLine>();
        private string _find = "";
        private bool _byUnit;
        private bool _isDown;

        public AnswerList()
        {
            MultiSelect = false;
            foreach (var head in Heads) Columns.Add(head);
        }

        /// <summary>A row was clicked, or Enter was pressed on it.</summary>
        public event Action<Target> Asked;

        /// <summary>By another column. <see cref="Fill"/> then sorts.</summary>
        public event EventHandler Sorted;

        protected override int RowCount => _lines.Count;

        public void SortByName() => _byUnit = _isDown = false;

        public void Fill(Answer answer, string find)
        {
            _find = find;
            for (var i = 0; i < TurnColumn; i++) Columns[i].Text = IsSorted(i) ? $"{Heads[i]} (sorted {(_isDown ? "down" : "up")})" : Heads[i];
            // Without rows the heads would name nothing.
            HeaderStyle = answer == null ? ColumnHeaderStyle.None : ColumnHeaderStyle.Clickable;
            Swap(() => _lines = answer?.Lines(find, _byUnit, _isDown) ?? new List<AnswerLine>(), keepsPlace: false);
            Fit();
        }

        private bool IsSorted(int column) => column == (_byUnit ? UnitColumn : NameColumn);

        private void Fit()
        {
            var room = Math.Max(3, Width - SystemInformation.VerticalScrollBarWidth - 4);
            var turn = Math.Min(this.Px(44), room / 3);
            var name = room * 55 / 100;
            var widths = new[] { name, room - name - turn, turn };
            for (var i = 0; i < widths.Length; i++)
                if (Columns[i].Width != widths[i]) Columns[i].Width = widths[i];
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Columns.Count == Heads.Length) Fit();
        }

        protected override string NameOf(int index) => _lines[index].Name;

        private static string Second(AnswerLine line) => line.Row != null ? line.Row.BusinessUnitName : line.IsNone ? "" : line.Group.About;

        protected override string FullText(int index) => !IsCut(index) ? "" : string.Join("\n", new[] { NameOf(index), _lines[index].Row?.Also ?? "", Second(_lines[index]) }.Where(text => text.Length > 0));

        protected override bool IsCut(int index)
        {
            var line = _lines[index];
            int name = Draw.WidthOf(line.Name, Look.Strong), second = Draw.WidthOf(Second(line), Look.Body);
            return line.Row == null ? name + second + this.Px(160) > Columns.Cast<ColumnHeader>().Sum(column => column.Width)
                : name + this.Px(line.Row.IsDisabled ? 100 : 24) + (line.Row.Also.Length > 0 ? Draw.WidthOf(line.Row.Also, Look.Small) + this.Px(12) : 0) > Columns[NameColumn].Width || second + this.Px(14) > Columns[UnitColumn].Width;
        }

        // The first cell is the whole row in words, because that is what a screen reader gets.
        protected override ListViewItem MakeItem(int index) => new ListViewItem(new[] { _lines[index].Spoken, Second(_lines[index]), "" });

        private AnswerLine LineAt(int index) => index >= 0 && index < _lines.Count ? _lines[index] : null;

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var line = LineAt(RowAt(e.Location));
            if (line == null) return;
            if (e.Button == MouseButtons.Right) OpenMenu(line, e.Location);
            else if (e.Button == MouseButtons.Left && ModifierKeys == Keys.None) Ask(line);
        }

        private void Ask(AnswerLine line)
        {
            if (line.Opens != null) Asked?.Invoke(line.Opens);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var line = LineAt(FocusedIndex);
            if (line == null || e.Handled) return;
            if (e.KeyData == Keys.Enter || e.KeyData == Keys.Space) Ask(line);
            else if (e.KeyData == (Keys.Control | Keys.C)) Copy(line);
            else if (e.KeyData == Keys.Apps || e.KeyData == (Keys.F10 | Keys.Shift)) OpenMenu(line, new Point(this.Px(40), GetItemRect(FocusedIndex).Bottom));
            else return;
            // Or Windows beeps, because no row starts with it.
            e.Handled = e.SuppressKeyPress = true;
        }

        private void OpenMenu(AnswerLine line, Point at)
        {
            var menu = new Menu();
            if (line.Opens != null) menu.Add($"Show {Desk.NounOf(line.Opens.Mode)} {line.Opens.Name}", () => Ask(line), "Enter");
            menu.Add("Copy row", () => Copy(line), "Ctrl+C");
            menu.Show(this, at);
        }

        /// <summary>Name, business unit and where it comes from.</summary>
        private static void Copy(AnswerLine line) => Copy(line.Name, Second(line), line.Row == null ? "" : line.Group.Title);

        /// <summary>For a cell each.</summary>
        internal static void Copy(params string[] parts) =>
            // Another program can have the clipboard for a moment.
            Clipboard.SetDataObject(string.Join("\t", parts.Where(part => part.Length > 0)), true, 5, 100);

        protected override void OnColumnClick(ColumnClickEventArgs e)
        {
            base.OnColumnClick(e);
            if (e.Column == TurnColumn) return;
            _isDown = IsSorted(e.Column) && !_isDown;
            _byUnit = e.Column == UnitColumn;
            Sorted?.Invoke(this, EventArgs.Empty);
        }

        /* ---- drawing ---- */

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            base.OnDrawColumnHeader(e);
            Look.Rule(e.Graphics, e.Bounds);
            if (e.ColumnIndex == TurnColumn) return;
            var isSorted = IsSorted(e.ColumnIndex);
            var left = this.Px(e.ColumnIndex == NameColumn ? 14 : 8);
            var bounds = new Rectangle(e.Bounds.X + left, e.Bounds.Y, e.Bounds.Width - left - this.Px(20), e.Bounds.Height);
            var font = isSorted ? Look.Strong : Look.Body;
            Look.Text(e.Graphics, Heads[e.ColumnIndex], font, isSorted ? Look.Ink : Look.InkMuted, bounds);
            if (isSorted) Draw.Caret(e.Graphics, new Point(Math.Min(bounds.Right, bounds.X + Draw.WidthOf(Heads[e.ColumnIndex], font)) + this.Px(9), bounds.Y + bounds.Height / 2), _isDown, Look.Ink, !_isDown);
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            var line = LineAt(e.ItemIndex);
            if (line == null) return;
            // The whole row every time, because Windows can ask for a single cell and a heading goes over all of them.
            Draw.Within(e.Graphics, CellBounds(e.ColumnIndex, e.Bounds), () => DrawLine(e.Graphics, RowBounds(e.Bounds), e.Item, line));
        }

        private void DrawLine(Graphics g, Rectangle row, ListViewItem item, AnswerLine line)
        {
            Look.Fill(g, Ground, row);
            var shape = new Rectangle(row.X + this.Px(2), row.Y, row.Width - this.Px(4), row.Height - 1);
            if (IsHot(item.Index) && line.Opens != null) Look.Shape(g, shape, this.Px(7), Look.Header, Look.Header);
            if (HasRing(item)) Look.Ring(g, shape, this.Px(7), Look.Accent);
            var left = row.X + this.Px(14);
            if (line.Row == null) DrawGroup(g, row, line, left);
            else
            {
                var isLit = IsHot(item.Index) || HasRing(item);
                Rectangle name = CellBounds(NameColumn, row), unit = CellBounds(UnitColumn, row), turn = CellBounds(TurnColumn, row);
                var mark = line.Row.IsDisabled ? Draw.WidthOf("disabled", Look.Body) + this.Px(12) : 0;
                var width = Math.Min(Draw.WidthOf(line.Name, Look.Strong) + 1, name.Right - left - this.Px(6) - mark);
                Draw.Marked(g, line.Name, Look.Strong, Look.Ink, new Rectangle(left, row.Y, width, row.Height), _find);
                if (mark > 0) Look.Text(g, "disabled", Look.Body, Look.Loss, new Rectangle(left + width + this.Px(12), row.Y, mark, row.Height));
                var start = left + width + mark + this.Px(12);
                if (name.Right - this.Px(26) > start) Draw.Marked(g, line.Row.Also, Look.Small, Look.InkMuted, new Rectangle(start, row.Y, name.Right - this.Px(6) - start, row.Height), _find);
                Draw.Marked(g, line.Row.BusinessUnitName, Look.Body, Look.InkMuted, new Rectangle(unit.X + this.Px(8), row.Y, unit.Width - this.Px(12), row.Height), _find);
                Draw.Arrow(g, new Point(turn.X + turn.Width / 2, row.Y + row.Height / 2), false, isLit ? Look.Ink : Look.LineStrong);
            }
        }

        /// <summary>Where the rows below come from, how many there are, and the way to the team.</summary>
        private void DrawGroup(Graphics g, Rectangle row, AnswerLine line, int left)
        {
            if (line.IsNone)
            {
                Look.Text(g, line.Name, Look.Body, Look.InkMuted, new Rectangle(left, row.Y, row.Right - left, row.Height));
                return;
            }
            var right = row.Right - this.Px(14);
            if (line.Opens != null)
            {
                var link = Draw.WidthOf(ShowTeam, Look.Strong) + 1;
                Look.Text(g, ShowTeam, Look.Strong, Look.Accent, new Rectangle(right - link, row.Y, link, row.Height));
                right -= link + this.Px(12);
            }
            foreach (var (text, font, color) in new[] { (line.Name, Look.Section, Look.Ink), (line.Count.ToString("N0"), Look.Body, Look.InkMuted), (line.Group.About, Look.Body, Look.InkMuted) })
            {
                var width = Math.Min(Draw.WidthOf(text, font) + 1, right - left);
                if (width <= 0 || text.Length == 0) continue;
                Draw.Marked(g, text, font, color, new Rectangle(left, row.Y, width, row.Height), color == Look.Ink || text == line.Group.About ? _find : "");
                left += width + this.Px(8);
            }
        }
    }
}
