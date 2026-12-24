using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AddonLook;
using UserTeamRoleInspector.Core;

namespace UserTeamRoleInspector
{
    /// <summary>
    /// The detail pane's role list: section bands with a count, and one row per role
    /// carrying its business units as pills. A role scoped to three business units is one row
    /// with three pills, not three rows.
    ///
    /// Rows have to grow - when the pills don't fit beside the role name they wrap onto their own
    /// line - and this draws and scrolls itself rather than deriving from ListBox to get that. An
    /// owner-drawn ListBox takes its row heights from WM_MEASUREITEM, which Windows sends to the
    /// *parent* window for the parent to reflect back to the list; hosted inside XrmToolBox that
    /// reflection doesn't arrive, so every row collapsed to one line of text while the painting
    /// still drew 25px-tall rows into it and consecutive rows overlapped. Owning the layout drops
    /// the dependency on that message.
    ///
    /// Drawing itself also means that nothing else tells a screen reader what is here:
    /// <see cref="CreateAccessibilityInstance"/> describes every row, and the keyboard moves a
    /// current row through all of them, bands included.
    /// </summary>
    internal class CardListView : Control
    {
        private static readonly int PadLeft = Look.Px(12);
        private static readonly int PadRight = Look.Px(12);
        private static readonly int EntryHeight = Look.Px(24);
        private static readonly int SectionHeight = Look.Px(28);
        private static readonly int NoteHeight = Look.Px(32);
        private static readonly int PillHeight = Look.Px(20);
        private static readonly int PillPadX = Look.Px(8);
        private static readonly int PillGap = Look.Px(4);
        private static readonly int PillIndent = Look.Px(28);
        private static readonly int PillLineHeight = Look.Px(24);
        private static readonly int NameGap = Look.Px(12);
        private static readonly int TreeIndent = Look.Px(24);
        /// <summary>However deep the tree is, this much of the width stays for the name.</summary>
        private static readonly int MinNameRoom = Look.Px(140);
        private const int FallbackWheelRows = 3;

        private const TextFormatFlags TextFlags =
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;

        private const TextFormatFlags WrapFlags =
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

        private readonly VScrollBar _scroll = new VScrollBar { Dock = DockStyle.Right, Visible = false };
        private readonly List<CardRow> _rows = new List<CardRow>();
        /// <summary>Per row: its top in content coordinates, its height, and - for entries - where
        /// the name and each pill sit relative to that top. Measuring and painting have to agree
        /// on all of it, so both read this instead of working it out twice.</summary>
        private readonly List<RowLayout> _layout = new List<RowLayout>();

        private int _contentWidth;
        private int _contentHeight;
        /// <summary>The client width the current <see cref="_layout"/> was measured against, so a
        /// resize that doesn't change it can skip re-measuring. -1 forces the next measure.</summary>
        private int _measuredAt = -1;
        private int _offset;
        private int _hoverIndex = -1;
        /// <summary>A row to scroll to as soon as the rows are measured, which needs a handle.</summary>
        private int _show = -1;
        /// <summary>The same row, for when the keyboard comes in.</summary>
        private int _first = -1;
        private bool _highContrast = SystemInformation.HighContrast;
        private int _selectedIndex = -1;

        public CardListView()
        {
            BackColor = Look.IsOn ? Look.Surface : SystemColors.Window;
            ForeColor = Look.IsOn ? Look.Ink : SystemColors.WindowText;
            Font = Look.Body;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            _scroll.Scroll += (s, e) => ScrollTo(e.NewValue);
            Controls.Add(_scroll);
        }

        /// <summary>Replaces everything shown. Rows are built by the caller so this control
        /// knows nothing about assignments, teams or business units.</summary>
        /// <param name="show">A row to scroll to, without making it the current one.</param>
        public void SetRows(IEnumerable<CardRow> rows, int show = -1)
        {
            _rows.Clear();
            if (rows != null) _rows.AddRange(rows);
            _hoverIndex = -1;
            _selectedIndex = -1;
            _offset = 0;
            _show = _first = show;
            _measuredAt = -1;
            Relayout();
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        }

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            _highContrast = SystemInformation.HighContrast;
            base.OnSystemColorsChanged(e);
        }

        // ------------------------------------------------------------------ layout

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Relayout();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            _measuredAt = -1; // text metrics changed, so the cached heights can't be reused
            Relayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Rows can arrive before the control has a handle, and without one there is no
            // Graphics to measure text against - so that first layout has to happen here.
            if (_rows.Count > 0) Relayout();
        }

        /// <summary>Measures every row against the current width. The scrollbar takes width away,
        /// and whether it's needed depends on the heights that width decides, so this measures
        /// once without it and re-measures only if it turns out to be needed.</summary>
        private void Relayout()
        {
            // Row heights depend only on the width, so a change that leaves the width alone - and
            // doesn't flip the scrollbar on or off, which would take width away - reuses them.
            if (_measuredAt == ClientSize.Width && _layout.Count == _rows.Count &&
                (_contentHeight > ClientSize.Height) == _scroll.Visible)
            {
                UpdateScrollBar();
                Invalidate();
                return;
            }

            _layout.Clear();
            _measuredAt = -1;
            _contentWidth = Math.Max(0, ClientSize.Width);
            _contentHeight = 0;

            if (_rows.Count > 0 && IsHandleCreated)
            {
                using (var g = CreateGraphics())
                {
                    _contentHeight = Measure(g, _contentWidth);
                    if (_contentHeight > ClientSize.Height)
                    {
                        _contentWidth = Math.Max(0, ClientSize.Width - _scroll.Width);
                        _contentHeight = Measure(g, _contentWidth);
                    }
                }
                _measuredAt = ClientSize.Width;
                if (_show >= 0 && _show < _layout.Count && ClientSize.Height > 0)
                {
                    _offset = Math.Max(0, _layout[_show].Top - ClientSize.Height / 3);
                    _show = -1;
                }
            }

            UpdateScrollBar();
            Invalidate();
        }

        private int Measure(Graphics g, int width)
        {
            _layout.Clear();
            var top = 0;
            foreach (var row in _rows)
            {
                switch (row.Kind)
                {
                    case CardRowKind.Section:
                        _layout.Add(RowLayout.Fixed(top, SectionHeight));
                        top += SectionHeight;
                        break;
                    case CardRowKind.Note:
                        var noteHeight = Math.Max(NoteHeight, WrappedHeight(g, row.Title, Look.Body, width - PadLeft - PadRight) + 18);
                        _layout.Add(RowLayout.Fixed(top, noteHeight));
                        top += noteHeight;
                        break;
                    default:
                        var entry = LayoutEntry(row, width, g);
                        _layout.Add(RowLayout.ForEntry(top, entry));
                        top += entry.Height;
                        break;
                }
            }
            return top;
        }

        private static int WrappedHeight(Graphics g, string text, Font font, int width) =>
            width <= 0 ? 0 : TextRenderer.MeasureText(g, text, font, new Size(width, int.MaxValue), WrapFlags).Height;

        private void UpdateScrollBar()
        {
            var overflow = _contentHeight - ClientSize.Height;
            if (overflow <= 0)
            {
                _offset = 0;
                _scroll.Visible = false;
                return;
            }

            _offset = Math.Min(_offset, overflow);
            _scroll.Visible = true;
            // A scrollbar's thumb covers LargeChange of the range, so its last reachable value is
            // Maximum - LargeChange + 1. Setting Maximum to the full content height is what makes
            // the end of the list reachable rather than stopping one screenful short.
            _scroll.LargeChange = Math.Max(1, ClientSize.Height);
            _scroll.SmallChange = EntryHeight;
            _scroll.Maximum = Math.Max(0, _contentHeight - 1);
            _scroll.Value = Math.Min(_offset, _scroll.Maximum);
        }

        private void ScrollTo(int value)
        {
            var clamped = Math.Max(0, Math.Min(value, Math.Max(0, _contentHeight - ClientSize.Height)));
            if (clamped == _offset) return;
            _offset = clamped;
            if (_scroll.Visible && _scroll.Value != clamped) _scroll.Value = clamped;
            Invalidate();
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var back = new SolidBrush(BackColor))
                g.FillRectangle(back, e.ClipRectangle);

            var viewBottom = _offset + ClientSize.Height;
            for (var i = 0; i < _rows.Count && i < _layout.Count; i++)
            {
                var layout = _layout[i];
                if (layout.Top + layout.Height <= _offset) continue;
                if (layout.Top >= viewBottom) break;

                var bounds = new Rectangle(0, layout.Top - _offset, _contentWidth, layout.Height);
                if (!bounds.IntersectsWith(e.ClipRectangle)) continue;

                var row = _rows[i];
                switch (row.Kind)
                {
                    case CardRowKind.Section:
                        DrawSection(g, row, bounds);
                        break;
                    case CardRowKind.Note:
                        TextRenderer.DrawText(g, row.Title, Look.Body,
                            new Rectangle(bounds.X + PadLeft, bounds.Y + 9, bounds.Width - PadLeft - PadRight, bounds.Height - 9),
                            _highContrast ? ForeColor : Look.InkMuted, WrapFlags);
                        break;
                    default:
                        DrawEntry(g, row, bounds, layout.Entry, i);
                        break;
                }

                if (Focused && i == _selectedIndex)
                    ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -1, -1), ForeColor, BackColor);
            }
        }

        private void DrawSection(Graphics g, CardRow row, Rectangle bounds)
        {
            var ink = _highContrast ? ForeColor : Look.Ink;

            using (var back = new SolidBrush(_highContrast ? BackColor : Look.Header))
                g.FillRectangle(back, bounds);
            using (var rule = new Pen(_highContrast ? ForeColor : Look.Line))
            {
                g.DrawLine(rule, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            }

            var count = row.Count.ToString("N0");
            var countWidth = TextRenderer.MeasureText(g, count, Look.Small, Size.Empty, TextFlags).Width;
            TextRenderer.DrawText(g, count, Look.Small, new Rectangle(bounds.Right - PadRight - countWidth, bounds.Y, countWidth, bounds.Height),
                _highContrast ? ForeColor : Look.InkMuted, TextFlags);

            var x = bounds.Left + PadLeft;
            var titleWidth = TextRenderer.MeasureText(g, row.Title, Look.Strong, Size.Empty, TextFlags).Width;
            var textRoom = bounds.Right - PadRight - countWidth - 10 - x;

            TextRenderer.DrawText(g, row.Title, Look.Strong,
                new Rectangle(x, bounds.Y, Math.Min(titleWidth, Math.Max(0, textRoom)), bounds.Height),
                ink, TextFlags | TextFormatFlags.EndEllipsis);

            if (string.IsNullOrEmpty(row.Meta)) return;

            var metaX = x + titleWidth + 10;
            var metaRoom = bounds.Right - PadRight - countWidth - 10 - metaX;
            if (metaRoom > 20)
            {
                TextRenderer.DrawText(g, row.Meta, Look.Body,
                    new Rectangle(metaX, bounds.Y, metaRoom, bounds.Height),
                    _highContrast ? ForeColor : Look.InkMuted, TextFlags | TextFormatFlags.EndEllipsis);
            }
        }

        private void DrawEntry(Graphics g, CardRow row, Rectangle bounds, EntryLayout layout, int index)
        {
            var back = BackColor;
            var ink = ForeColor;
            if (_highContrast)
            {
                if (index == _selectedIndex)
                {
                    back = SystemColors.Highlight;
                    ink = SystemColors.HighlightText;
                }
            }
            else
            {
                if (index == _hoverIndex) back = Look.Ground;
                if (index == _selectedIndex) back = Look.AccentTint;
            }

            if (back != BackColor)
            {
                using (var brush = new SolidBrush(back))
                    g.FillRectangle(brush, bounds);
            }

            if (!_highContrast) Look.Rule(g, bounds);

            var nameRect = layout.NameRect;
            nameRect.Offset(bounds.X, bounds.Y);
            if (nameRect.Height > EntryHeight)
                TextRenderer.DrawText(g, row.Title, Font, new Rectangle(nameRect.X, nameRect.Y + 4, nameRect.Width, nameRect.Height - 4), ink, WrapFlags);
            else
                TextRenderer.DrawText(g, row.Title, Font, nameRect, ink, TextFlags | TextFormatFlags.EndEllipsis);

            for (var i = 0; i < layout.PillRects.Count; i++)
            {
                var rect = layout.PillRects[i];
                rect.Offset(bounds.X, bounds.Y);
                DrawPill(g, row.Pills[i], rect);
            }
        }

        private void DrawPill(Graphics g, CardPill pill, Rectangle rect)
        {
            Color fill, ink, border;
            if (_highContrast)
            {
                fill = BackColor; ink = ForeColor; border = ForeColor;
            }
            else switch (pill.Style)
            {
                case CardPillStyle.Home:
                    fill = Look.Surface; ink = border = Look.Accent;
                    break;
                case CardPillStyle.Alert:
                    fill = border = Look.ErrorTint; ink = Look.Error;
                    break;
                default:
                    fill = Look.Ground; ink = Look.InkMuted; border = Look.Line;
                    break;
            }

            Look.Shape(g, rect, 4, fill, border);

            TextRenderer.DrawText(g, pill.Text, Look.Small, rect, ink,
                TextFlags | TextFormatFlags.HorizontalCenter);
        }

        // Measuring and painting must agree on where every pill sits, so both go through here.
        private EntryLayout LayoutEntry(CardRow row, int width, Graphics g)
        {
            var left = PadLeft + Math.Min(row.Indent * TreeIndent, Math.Max(0, width - PadLeft - PadRight - MinNameRoom));
            var available = width - left - PadRight;
            var pills = row.Pills;

            // A name that is too long for one line gets more of them. Cut off, it could not be read anywhere.
            var nameWidth = TextRenderer.MeasureText(g, row.Title, Font, Size.Empty, TextFlags).Width;
            var nameHeight = nameWidth <= available ? EntryHeight : Math.Max(EntryHeight, WrappedHeight(g, row.Title, Font, available) + 8);

            if (pills.Count == 0 || available <= 0)
            {
                return new EntryLayout(
                    new Rectangle(left, 0, Math.Max(0, available), nameHeight),
                    new List<Rectangle>(),
                    nameHeight);
            }

            var widths = new int[pills.Count];
            var pillsWidth = 0;
            for (var i = 0; i < pills.Count; i++)
            {
                widths[i] = TextRenderer.MeasureText(g, pills[i].Text, Look.Small, Size.Empty, TextFlags).Width + PillPadX * 2;
                pillsWidth += widths[i] + (i > 0 ? PillGap : 0);
            }

            var rects = new List<Rectangle>(pills.Count);

            // Everything on one line: name left, pills flush right.
            if (nameWidth + NameGap + pillsWidth <= available)
            {
                var x = left + available - pillsWidth;
                var y = (EntryHeight - PillHeight) / 2;
                for (var i = 0; i < pills.Count; i++)
                {
                    rects.Add(new Rectangle(x, y, widths[i], PillHeight));
                    x += widths[i] + PillGap;
                }
                return new EntryLayout(
                    new Rectangle(left, 0, available - pillsWidth - NameGap, EntryHeight),
                    rects,
                    EntryHeight);
            }

            // Otherwise the name keeps the first line and the pills wrap under it, indented.
            var lineLeft = left + PillIndent;
            // A pill wider than the line still gets its own line rather than none at all.
            var lineRoom = Math.Max(widths[0], width - PadRight - lineLeft);
            var lineX = lineLeft;
            var lineY = nameHeight - 3;

            for (var i = 0; i < pills.Count; i++)
            {
                if (lineX > lineLeft && lineX + widths[i] > lineLeft + lineRoom)
                {
                    lineX = lineLeft;
                    lineY += PillLineHeight;
                }
                rects.Add(new Rectangle(lineX, lineY, widths[i], PillHeight));
                lineX += widths[i] + PillGap;
            }

            return new EntryLayout(
                new Rectangle(left, 0, Math.Max(0, available), nameHeight == EntryHeight ? EntryHeight - 3 : nameHeight),
                rects,
                lineY + PillHeight + 6);
        }

        // ------------------------------------------------------------------ input

        /// <summary>Index of the entry row under a client point, or -1 for bands, notes and gaps.</summary>
        private int EntryAt(Point location)
        {
            if (location.X < 0 || location.X > _contentWidth) return -1;

            var y = location.Y + _offset;
            for (var i = 0; i < _layout.Count; i++)
            {
                if (y < _layout[i].Top) return -1;
                if (y >= _layout[i].Top + _layout[i].Height) continue;
                return _rows[i].Kind == CardRowKind.Entry ? i : -1;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var index = EntryAt(e.Location);
            if (index == _hoverIndex) return;

            var previous = _hoverIndex;
            _hoverIndex = index;
            InvalidateRow(previous);
            InvalidateRow(_hoverIndex);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            var previous = _hoverIndex;
            _hoverIndex = -1;
            InvalidateRow(previous);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            // Before the focus comes, which may scroll another row to where the pointer is.
            var index = EntryAt(e.Location);
            if (index >= 0) GoTo(index);
            _focusedByMouse = true;
            Focus();
            _focusedByMouse = false;
        }

        private bool _focusedByMouse;

        /// <summary>Makes a row the current one, scrolls it into view and tells a screen reader.</summary>
        private void GoTo(int index)
        {
            if (index < 0 || index >= _layout.Count) return;

            var layout = _layout[index];
            ScrollTo(RowNavigation.OffsetToShow(layout.Top, layout.Height, ClientSize.Height, _offset));
            if (index == _selectedIndex) return;

            var previous = _selectedIndex;
            _selectedIndex = index;
            InvalidateRow(previous);
            InvalidateRow(_selectedIndex);
            NotifyCurrentRow();
        }

        private void NotifyCurrentRow()
        {
            if (!Focused || _selectedIndex < 0) return;
            AccessibilityNotifyClients(AccessibleEvents.Focus, _selectedIndex);
            AccessibilityNotifyClients(AccessibleEvents.Selection, _selectedIndex);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            // Coming in with Tab has to show where the focus is.
            if (_selectedIndex < 0 && !_focusedByMouse) GoTo(Math.Max(0, _first));
            else NotifyCurrentRow();
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_scroll.Visible) return;

            var lines = SystemInformation.MouseWheelScrollLines;
            if (lines <= 0) lines = FallbackWheelRows;
            ScrollTo(_offset - e.Delta * lines * EntryHeight / 120);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                    return true;
                default:
                    return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var view = ClientSize.Height;
            switch (e.KeyCode)
            {
                case Keys.Up: GoTo(RowNavigation.Step(_layout.Count, _selectedIndex, -1)); break;
                case Keys.Down: GoTo(RowNavigation.Step(_layout.Count, _selectedIndex, 1)); break;
                case Keys.PageUp: GoTo(RowNavigation.Page(Tops(), _selectedIndex, view, down: false)); break;
                case Keys.PageDown: GoTo(RowNavigation.Page(Tops(), _selectedIndex, view, down: true)); break;
                case Keys.Home: GoTo(0); break;
                case Keys.End: GoTo(_layout.Count - 1); break;
                default: return;
            }
            e.Handled = true;
        }

        private IList<int> Tops() => _layout.Select(l => l.Top).ToList();

        private void InvalidateRow(int index)
        {
            if (index < 0 || index >= _layout.Count) return;
            Invalidate(new Rectangle(0, _layout[index].Top - _offset, _contentWidth, _layout[index].Height));
        }

        // ------------------------------------------------------------------ accessibility

        protected override AccessibleObject CreateAccessibilityInstance() => new ListAccessibleObject(this);

        private sealed class ListAccessibleObject : ControlAccessibleObject
        {
            private readonly CardListView _list;

            public ListAccessibleObject(CardListView list) : base(list)
            {
                _list = list;
            }

            public override AccessibleRole Role => AccessibleRole.List;

            public override int GetChildCount() => _list._rows.Count;

            public override AccessibleObject GetChild(int index) =>
                index >= 0 && index < _list._rows.Count ? new RowAccessibleObject(_list, index) : null;

            public override AccessibleObject GetFocused() => _list.Focused ? GetSelected() ?? this : null;

            public override AccessibleObject GetSelected() => GetChild(_list._selectedIndex);

            public override AccessibleObject HitTest(int x, int y)
            {
                var row = Enumerable.Range(0, GetChildCount()).Select(GetChild).FirstOrDefault(r => r.Bounds.Contains(x, y));
                return row ?? (Bounds.Contains(x, y) ? this : null);
            }
        }

        private sealed class RowAccessibleObject : AccessibleObject
        {
            private readonly CardListView _list;
            private readonly int _index;

            public RowAccessibleObject(CardListView list, int index)
            {
                _list = list;
                _index = index;
            }

            // A screen reader may hold on to a row that is no longer there.
            private bool Exists => _index < _list._rows.Count && _index < _list._layout.Count;

            public override string Name => Exists ? _list._rows[_index].Spoken : "";

            public override AccessibleRole Role => AccessibleRole.ListItem;

            public override AccessibleObject Parent => _list.AccessibilityObject;

            public override Rectangle Bounds
            {
                get
                {
                    if (!Exists) return Rectangle.Empty;
                    var row = _list._layout[_index];
                    var shown = Rectangle.Intersect(_list.ClientRectangle,
                        new Rectangle(0, row.Top - _list._offset, _list._contentWidth, row.Height));
                    return shown.IsEmpty ? Rectangle.Empty : _list.RectangleToScreen(shown);
                }
            }

            public override AccessibleStates State
            {
                get
                {
                    if (!Exists) return AccessibleStates.Unavailable;
                    var state = AccessibleStates.ReadOnly | AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (Bounds.IsEmpty) state |= AccessibleStates.Offscreen;
                    if (_index == _list._selectedIndex)
                        state |= AccessibleStates.Selected | (_list.Focused ? AccessibleStates.Focused : AccessibleStates.None);
                    return state;
                }
            }

            public override AccessibleObject Navigate(AccessibleNavigation direction)
            {
                switch (direction)
                {
                    case AccessibleNavigation.Next:
                    case AccessibleNavigation.Down:
                        return Parent.GetChild(_index + 1);
                    case AccessibleNavigation.Previous:
                    case AccessibleNavigation.Up:
                        return Parent.GetChild(_index - 1);
                    default:
                        return null;
                }
            }

            public override void Select(AccessibleSelection flags)
            {
                if (!Exists) return;
                if ((flags & AccessibleSelection.TakeFocus) != 0) _list.Focus();
                _list.GoTo(_index);
            }
        }

        private struct EntryLayout
        {
            public readonly Rectangle NameRect;
            public readonly IList<Rectangle> PillRects;
            public readonly int Height;

            public EntryLayout(Rectangle nameRect, IList<Rectangle> pillRects, int height)
            {
                NameRect = nameRect;
                PillRects = pillRects;
                Height = height;
            }
        }

        private struct RowLayout
        {
            public readonly int Top;
            public readonly int Height;
            /// <summary>Only meaningful when the row is an entry.</summary>
            public readonly EntryLayout Entry;

            private RowLayout(int top, int height, EntryLayout entry)
            {
                Top = top;
                Height = height;
                Entry = entry;
            }

            public static RowLayout Fixed(int top, int height) =>
                new RowLayout(top, height, default(EntryLayout));

            public static RowLayout ForEntry(int top, EntryLayout entry) =>
                new RowLayout(top, entry.Height, entry);
        }
    }
}
