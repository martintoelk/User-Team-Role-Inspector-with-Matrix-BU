using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AddonLook;
using UserTeamRoleInspector.Core;
using Menu = AddonLook.Menu;

namespace UserTeamRoleInspector
{
    /// <summary>The business units as a tree, with what the selected record has in each. The rules are in <see cref="UnitTree"/>.</summary>
    internal sealed class UnitList : RowList
    {
        private const int NameColumn = 0, NoteColumn = 1, TurnColumn = 2, ColumnCount = 3;
        /// <summary>From this level on the row says it, because the steps get smaller in a deep tree.</summary>
        private const int DeepLevel = 8;

        private UnitTree _tree = new UnitTree(new BusinessUnitItem[0]);
        private List<TreeRow> _rows = new List<TreeRow>();
        private int _deepest = 1;
        private bool _isBlank;
        private bool _isSyncing;
        /// <summary>The key of the row that somebody went to.</summary>
        private string _active;

        public UnitList()
        {
            MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.None;
            foreach (var head in new[] { "Name", "What is in it", "Other way round" }) Columns.Add(head);
            Look.Follow(this, Redraw);
        }

        /// <summary>A role, user or team was clicked, or Enter was pressed on it.</summary>
        public event Action<Target> Asked;

        /// <summary>Something was opened or closed.</summary>
        public event EventHandler Changed;

        /// <summary>The line above the tree.</summary>
        public string Places => _tree.Places;

        public int UnitCount => _tree.Count;

        /// <summary>What "all" does now: open (true) or close (false). Null: nothing.</summary>
        public bool? OpensAll => _tree.IsSearch ? null : UnitTree.OpensAll(_rows);

        /// <summary>Shows no rows, while something is read or if it could not be.</summary>
        public bool IsBlank
        {
            set
            {
                if (_isBlank == value) return;
                _isBlank = value;
                Show(_tree, false);
                GoTo(_tree.HomeKey);
            }
        }

        protected override int RowCount => _rows.Count;

        /// <summary>Another record or other business units. Starts at the record's own one.</summary>
        public void Start(UnitTree tree)
        {
            _active = null;
            Show(tree, false);
            GoTo(tree.HomeKey);
        }

        public void Search(string text)
        {
            var tree = _tree.Search(text, _active);
            Show(tree, false);
            // The first hits, or back to the row that somebody went to.
            if (tree.IsSearch) _active = null;
            else GoTo(_active ?? tree.HomeKey);
        }

        public void TurnAll()
        {
            var key = KeyAt(FocusedIndex);
            if (OpensAll == null) return;
            Show(OpensAll == true ? _tree.OpenAll() : _tree.CloseAll(), false);
            GoTo(_rows.Any(row => row.Key == key) ? key : _tree.HomeKey);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Show(UnitTree tree, bool keepsPlace)
        {
            _isSyncing = true;
            _tree = tree;
            Swap(() => _rows = _isBlank ? new List<TreeRow>() : tree.Rows(), keepsPlace);
            _deepest = Math.Max(1, _rows.Count == 0 ? 1 : _rows.Max(row => row.Depth));
            _isSyncing = false;
            Fit();
        }

        private TreeRow RowOf(int index) => index >= 0 && index < _rows.Count ? _rows[index] : null;

        private string KeyAt(int index) => RowOf(index)?.Key;

        /// <summary>Puts the keyboard on the row, with some rows above and more below it.</summary>
        private void GoTo(string key)
        {
            var index = _rows.FindIndex(row => row.Key == key);
            if (index < 0 || !IsHandleCreated) return;
            _isSyncing = true;
            FocusRow(index);
            var shown = Math.Max(1, ClientSize.Height / Math.Max(1, GetItemRect(index).Height));
            EnsureVisible(Math.Max(0, index - shown / 3));
            EnsureVisible(Math.Min(_rows.Count - 1, index + shown / 2));
            EnsureVisible(index);
            _isSyncing = false;
        }

        // A list that was never on the screen has no place to go to.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke(new MethodInvoker(() =>
            {
                if (!IsDisposed && _active == null && !_tree.IsSearch) GoTo(_tree.HomeKey);
            }));
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            if (!_isSyncing && Focused && KeyAt(FocusedIndex) is string key) _active = key;
        }

        /* ---- what somebody does ---- */

        private void Act(TreeRow row)
        {
            _active = row.Key;
            if (row.Held != null)
            {
                Asked?.Invoke(row.Held.Opens);
                return;
            }
            var known = new HashSet<string>(_rows.Select(one => one.Key));
            Turn(row.Kind == TreeRowKind.Unit ? _tree.Toggle(row.UnitId) : _tree.Fill(row.Key));
            // On to the first of those that were hidden.
            if (row.Kind != TreeRowKind.Unit) Go(_rows.FindIndex(one => !known.Contains(one.Key)));
        }

        private void Turn(UnitTree tree)
        {
            if (tree == _tree) return;
            Show(tree, true);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Go(int index)
        {
            if (RowOf(index) == null) return;
            FocusRow(index);
            _active = KeyAt(index);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var index = RowAt(e.Location);
            var row = RowOf(index);
            if (row == null) return;
            if (e.Button == MouseButtons.Right) OpenMenu(row, e.Location);
            else if (e.Button == MouseButtons.Left && ModifierKeys == Keys.None)
            {
                if (index != FocusedIndex) FocusRow(index, isShown: false);
                Act(row);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var index = FocusedIndex;
            var row = RowOf(index);
            if (row == null || e.Handled) return;
            if (e.KeyData == Keys.Enter || e.KeyData == Keys.Space) Act(row);
            else if (e.KeyData == Keys.Right || e.KeyData == Keys.Left)
            {
                var side = UnitTree.Side(_rows, index, e.KeyData == Keys.Right);
                if (side.Toggle != null) Turn(_tree.Toggle(side.Toggle.Value));
                else if (side.GoTo != null) Go(side.GoTo.Value);
            }
            else if (e.KeyData == (Keys.Control | Keys.C)) Copy(row);
            else if (e.KeyData == Keys.Apps || e.KeyData == (Keys.F10 | Keys.Shift)) OpenMenu(row, new Point(this.Px(40), GetItemRect(index).Bottom));
            else return;
            // Or Windows beeps, because no row starts with it.
            e.Handled = e.SuppressKeyPress = true;
        }

        private void OpenMenu(TreeRow row, Point at)
        {
            var menu = new Menu();
            if (row.Held != null) menu.Add($"Show {Desk.NounOf(row.Held.Opens.Mode)} {row.Name}", () => Act(row), "Enter");
            else if (row.IsOpen != null && !row.IsFixed) menu.Add(row.IsOpen.Value ? "Close" : "Open", () => Act(row), "Enter");
            menu.Add("Copy row", () => Copy(row), "Ctrl+C");
            menu.Show(this, at);
        }

        private static void Copy(TreeRow row) => AnswerList.Copy(row.Name, row.Note, row.Held?.UnitName ?? "");

        /* ---- what a row says ---- */

        protected override string NameOf(int index) => _rows[index].Name;

        // In a contrast theme Windows draws the rows. A picture is one pixel wide, and so is a step.
        protected override ListViewItem MakeItem(int index) =>
            new ListViewItem(new[] { _rows[index].Spoken, _rows[index].Note, "" }) { IndentCount = Look.IsOn ? 0 : _rows[index].Depth * this.Px(16) };

        /// <summary>What stands behind the name.</summary>
        private static IEnumerable<string> Words(TreeRow row)
        {
            foreach (var remark in row.Remarks) yield return remark;
            if (row.Kind == TreeRowKind.Unit && row.Depth + 1 >= DeepLevel) yield return $"level {row.Depth + 1}";
        }

        private int BesideWidth(TreeRow row) => (row.Home.Length > 0 ? Draw.WidthOf(row.Home, Look.Small) + this.Px(24) : 0) + Words(row).Sum(word => Draw.WidthOf(word, Look.Small) + 1 + this.Px(8));

        protected override bool IsCut(int index)
        {
            var row = _rows[index];
            if (row.Count > 0) return false;
            return TextStart(row) + Draw.WidthOf(row.Name, FontOf(row)) + BesideWidth(row) + this.Px(8) > Columns[NameColumn].Width
                || Draw.WidthOf(row.Note, Look.Small) + this.Px(12) > Columns[NoteColumn].Width;
        }

        protected override string FullText(int index) => !IsCut(index) ? ""
            : string.Join("\n", new[] { _rows[index].Name, _rows[index].Home }.Concat(Words(_rows[index])).Concat(new[] { _rows[index].Note }).Where(text => text.Length > 0));

        /* ---- drawing ---- */

        private void Fit()
        {
            if (Columns.Count != ColumnCount) return;
            var room = Math.Max(ColumnCount, Width - SystemInformation.VerticalScrollBarWidth - 4);
            var turn = Math.Min(this.Px(44), room / 3);
            var name = room * 58 / 100;
            var widths = new[] { name, room - name - turn, turn };
            for (var i = 0; i < widths.Length; i++)
                if (Columns[i].Width != widths[i]) Columns[i].Width = widths[i];
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Fit();
        }

        /// <summary>The middle of the sign of a business unit on this level. The line to what is below it starts there.</summary>
        private int KnobAt(int depth) => this.Px(20) + depth * Math.Min(this.Px(22), Math.Max(this.Px(4), Columns[NameColumn].Width * 2 / 5 / _deepest));

        private int TextStart(TreeRow row) => KnobAt(row.Depth) + this.Px(row.Kind == TreeRowKind.Unit ? 13 : 0);

        private static Font FontOf(TreeRow row) => row.Kind == TreeRowKind.Unit && !row.IsQuiet || row.Count > 0 ? Look.Strong : Look.Body;

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            var row = RowOf(e.ItemIndex);
            if (row == null) return;
            // The whole row every time, because Windows can ask for a single cell.
            Draw.Within(e.Graphics, CellBounds(e.ColumnIndex, e.Bounds), () => DrawRow(e.Graphics, RowBounds(e.Bounds), e.Item, row));
        }

        private void DrawRow(Graphics g, Rectangle bounds, ListViewItem item, TreeRow row)
        {
            Look.Fill(g, Ground, bounds);
            bool isHot = IsHot(item.Index), hasRing = HasRing(item);
            var shape = new Rectangle(bounds.X + this.Px(2), bounds.Y, bounds.Width - this.Px(4), bounds.Height - 1);
            if (isHot && (row.Kind != TreeRowKind.Unit || row.IsOpen != null && !row.IsFixed)) Look.Shape(g, shape, this.Px(7), Look.Header, Look.Header);
            if (hasRing) Look.Ring(g, shape, this.Px(7), Look.Accent);
            DrawLines(g, bounds, row);

            var name = CellBounds(NameColumn, bounds);
            var middle = bounds.Y + bounds.Height / 2;
            var left = bounds.X + TextStart(row);
            if (row.Count > 0)
            {
                Look.Text(g, row.Name, Look.Strong, Look.Accent, new Rectangle(left, bounds.Y, bounds.Right - left, bounds.Height));
                return;
            }
            var gap = this.Px(8);
            var width = Math.Max(this.Px(24), Math.Min(Draw.WidthOf(row.Name, FontOf(row)) + 1, name.Right - left - BesideWidth(row) - this.Px(6)));
            Draw.Marked(g, row.Name, FontOf(row), row.IsQuiet ? Look.InkMuted : Look.Ink, new Rectangle(left, bounds.Y, width, bounds.Height), _tree.Find);
            left += width + gap;
            if (row.Home.Length > 0)
            {
                var pill = new Rectangle(left, middle - this.Px(9), Math.Min(Draw.WidthOf(row.Home, Look.Small) + this.Px(16), name.Right - left), this.Px(18));
                if (pill.Width > this.Px(16))
                {
                    Look.Shape(g, pill, pill.Height / 2f, Look.Lead, Look.Lead);
                    Look.Text(g, row.Home, Look.Small, Look.OnLead, new Rectangle(pill.X + this.Px(8), pill.Y, pill.Width - this.Px(14), pill.Height));
                }
                left = pill.Right + gap;
            }
            foreach (var word in Words(row))
            {
                var room = Math.Min(Draw.WidthOf(word, Look.Small) + 1, name.Right - left);
                if (room <= 0) break;
                Look.Text(g, word, Look.Small, row.Remarks.Contains(word) ? Look.Loss : Look.InkMuted, new Rectangle(left, bounds.Y, room, bounds.Height));
                left += room + gap;
            }
            var note = CellBounds(NoteColumn, bounds);
            Draw.Marked(g, row.Note, Look.Small, Look.InkMuted, new Rectangle(note.X + this.Px(4), bounds.Y, note.Width - this.Px(8), bounds.Height), row.Held == null ? "" : _tree.Find);
            if (row.Held == null) return;
            var turn = CellBounds(TurnColumn, bounds);
            Draw.Arrow(g, new Point(turn.X + turn.Width / 2, middle), false, isHot || hasRing ? Look.Ink : Look.LineStrong);
        }

        /// <summary>From every business unit to what is below it.</summary>
        private void DrawLines(Graphics g, Rectangle bounds, TreeRow row)
        {
            var middle = bounds.Y + bounds.Height / 2;
            for (var step = 0; step < row.Depth; step++)
            {
                var isLast = step == row.Depth - 1;
                if (!isLast && !row.Guides[step]) continue;
                var x = bounds.X + KnobAt(step);
                Look.Fill(g, Look.Line, new Rectangle(x, bounds.Y, 1, row.Guides[step] ? bounds.Height : middle - bounds.Y + 1));
                if (!isLast) continue;
                var end = bounds.X + (row.Kind == TreeRowKind.Unit ? KnobAt(row.Depth) - this.Px(8) : TextStart(row) - this.Px(5));
                if (end > x) Look.Fill(g, Look.Line, new Rectangle(x, middle, end - x, 1));
            }
            if (row.Kind != TreeRowKind.Unit) return;
            var knob = new Point(bounds.X + KnobAt(row.Depth), middle);
            if (row.IsOpen == true) Look.Fill(g, Look.Line, new Rectangle(knob.X, middle + this.Px(7), 1, bounds.Bottom - middle - this.Px(7)));
            if (row.IsOpen != null && !row.IsFixed) Draw.Caret(g, knob, row.IsOpen.Value, row.IsQuiet ? Look.InkMuted : Look.Ink);
            else
            {
                var dot = this.Px(6);
                Look.Shape(g, new Rectangle(knob.X - dot / 2, middle - dot / 2, dot, dot), dot / 2f, Look.LineStrong, Look.LineStrong);
            }
        }
    }
}
