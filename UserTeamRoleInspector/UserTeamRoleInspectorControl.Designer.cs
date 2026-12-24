using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AddonLook;

namespace UserTeamRoleInspector
{
    partial class UserTeamRoleInspectorControl
    {
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        // What the list leaves out. Only those of the current list are shown.
        private CheckBox chkHideDisabled;
        private CheckBox chkHideUnused;
        private CheckBox chkIgnoreAgentTeams;
        private CheckBox chkIgnoreAccessTeams;
        private ToolStripControlHost tshHideDisabled;
        private ToolStripControlHost tshHideUnused;
        private ToolStripControlHost tshIgnoreAgentTeams;
        private ToolStripControlHost tshIgnoreAccessTeams;
        private ToolStripLabel tslEnvironment;
        private MessageLine lineResult;
        private LookButton btnShowResult;

        private TableLayoutPanel mainLayout;

        // Left: users, teams or roles.
        private ToolStrip stripList;
        private ToolStripButton tsbUsers;
        private ToolStripButton tsbTeams;
        private ToolStripButton tsbRoles;
        private TextBox txtUserFilter;
        private ListView lbUsers;
        private Label lblEmpty;

        // Right: what the selected one has.
        private ToolStrip stripView;
        private ToolStripButton tsbCards;
        private ToolStripButton tsbGrid;
        private ToolStripButton tsbHierarchy;
        private Panel detailHead;
        private Label lblName;
        private Label lblDisabledBadge;
        private Label lblFacts;

        private SplitContainer gridsSplit;
        private Label lblDirectHeader;
        private DataGridView dgvDirect;
        private Label lblGridNote;
        private Label lblTeamHeader;
        private DataGridView dgvTeam;
        private CardListView cardList;
        private CardListView hierarchyList;

        // Bottom: what is shown and what can be done with it.
        private ActionBar bar;
        private LookButton btnExport;
        private LookButton btnGiveRoles;
        private ContextMenuStrip exportMenu;
        private ToolTip toolTip;

        private void InitializeComponent()
        {
            this.SuspendLayout();
            this.toolTip = new ToolTip();

            // ---- Toolbar ----
            this.tsbLoad = NewButton("Load / Refresh", "Load the users, teams or roles (F5).", this.tsbLoad_Click);
            this.chkHideDisabled = NewCheckBox("Hide disabled users", this.chkHideDisabled_CheckedChanged);
            this.chkHideUnused = NewCheckBox("Hide roles that nobody has", this.chkHideUnused_CheckedChanged);
            this.chkIgnoreAgentTeams = NewCheckBox("Ignore agent teams", this.chkIgnoreAgentTeams_CheckedChanged);
            this.chkIgnoreAccessTeams = NewCheckBox("Ignore access teams", this.chkIgnoreAccessTeams_CheckedChanged);
            this.tshHideDisabled = new ToolStripControlHost(this.chkHideDisabled);
            this.tshHideUnused = new ToolStripControlHost(this.chkHideUnused);
            this.tshIgnoreAgentTeams = new ToolStripControlHost(this.chkIgnoreAgentTeams);
            this.tshIgnoreAccessTeams = new ToolStripControlHost(this.chkIgnoreAccessTeams);
            this.tslEnvironment = new ToolStripLabel { Alignment = ToolStripItemAlignment.Right };
            this.toolStrip = new ToolStrip();
            this.toolStrip.Items.AddRange(new ToolStripItem[]
            {
                this.tsbLoad, this.tshHideDisabled, this.tshHideUnused, this.tshIgnoreAgentTeams, this.tshIgnoreAccessTeams, this.tslEnvironment
            });

            this.btnShowResult = new LookButton { Text = "&Show result" };
            this.lineResult = new MessageLine(this.btnShowResult);

            // ---- Left ----
            this.tsbUsers = NewButton("Users", "Show users and the roles they have.", this.tsbUsers_Click);
            this.tsbTeams = NewButton("Teams", "Show teams, their roles and their members.", this.tsbTeams_Click);
            this.tsbRoles = NewButton("Roles", "Show roles and who has them.", this.tsbRoles_Click);
            this.stripList = NewStrip(this.tsbUsers, this.tsbTeams, this.tsbRoles);

            this.txtUserFilter = new TextBox();
            this.txtUserFilter.TextChanged += this.txtUserFilter_TextChanged;
            SetCueBanner(this.txtUserFilter, "Search...");
            var search = new SearchBox(this.txtUserFilter);

            this.lbUsers = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true
            };
            this.lbUsers.SelectedIndexChanged += this.lbUsers_SelectedIndexChanged;
            this.lbUsers.SizeChanged += (s, e) => SizeListColumns();
            Look.Style(this.lbUsers, index => index > 0 && this.lbUsers.Items[index].Text == this.lbUsers.Items[index - 1].Text);

            var listHost = new Panel { Dock = DockStyle.Fill };
            // Says inside the empty list why it is empty.
            this.lblEmpty = NewEmptyLabel(listHost);
            listHost.Controls.Add(this.lbUsers);

            // Fill first, then the Top items from the bottom up.
            var left = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            left.Controls.Add(listHost);
            left.Controls.Add(search);
            left.Controls.Add(this.stripList);
            SetTabOrder(this.stripList, search, listHost);

            // ---- Right ----
            this.tsbCards = NewButton("Cards", "One row per role, with its business units.", this.tsbCards_Click);
            this.tsbGrid = NewButton("Grid", "One row per role and business unit, to sort and copy.", this.tsbGrid_Click);
            this.tsbHierarchy = NewButton("Hierarchy", "The business units as a tree, and what belongs to each.", this.tsbHierarchy_Click);
            this.stripView = NewStrip(this.tsbCards, this.tsbGrid, this.tsbHierarchy);

            // Whose roles these are, and the counts in one sentence.
            this.lblName = new Label { Font = Look.Title, UseMnemonic = false, AutoEllipsis = true };
            this.lblFacts = new Label { Font = Look.Body, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
            this.lblDisabledBadge = new Label { Font = Look.Small, Text = "Disabled", TextAlign = ContentAlignment.MiddleCenter, Visible = false };
            this.detailHead = new Panel { Dock = DockStyle.Top };
            this.detailHead.Controls.Add(this.lblName);
            this.detailHead.Controls.Add(this.lblDisabledBadge);
            this.detailHead.Controls.Add(this.lblFacts);
            this.detailHead.SizeChanged += (s, e) => ArrangeHead();

            this.lblDirectHeader = NewGroupLabel();
            this.dgvDirect = NewGrid();
            var directHost = new Panel { Dock = DockStyle.Fill };
            // Says what the cards say in a row: that roles are being read, or why there are none.
            this.lblGridNote = NewEmptyLabel(directHost);
            directHost.Controls.Add(this.dgvDirect);
            this.lblTeamHeader = NewGroupLabel();
            this.dgvTeam = NewGrid();
            this.gridsSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Visible = false };
            this.gridsSplit.Panel1.Controls.Add(directHost);
            this.gridsSplit.Panel1.Controls.Add(this.lblDirectHeader);
            this.gridsSplit.Panel2.Controls.Add(this.dgvTeam);
            this.gridsSplit.Panel2.Controls.Add(this.lblTeamHeader);

            // Cards come first: the grid needs a row per business unit of a role.
            this.cardList = new CardListView { Dock = DockStyle.Fill };
            this.hierarchyList = new CardListView { Dock = DockStyle.Fill, Visible = false };

            var right = new Panel { Dock = DockStyle.Fill, Margin = new Padding(1, 0, 0, 0) };
            right.Controls.Add(this.cardList);
            right.Controls.Add(this.hierarchyList);
            right.Controls.Add(this.gridsSplit);
            right.Controls.Add(this.detailHead);
            right.Controls.Add(this.stripView);
            SetTabOrder(this.stripView, this.detailHead, this.cardList, this.gridsSplit, this.hierarchyList);

            // Percent-sized columns keep both sides responsive as the host is resized.
            this.mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            this.mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            this.mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
            this.mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.mainLayout.Controls.Add(left, 0, 0);
            this.mainLayout.Controls.Add(right, 1, 0);
            SetTabOrder(left, right);

            // ---- Action bar ----
            this.exportMenu = new ContextMenuStrip { Font = Look.Body, ShowImageMargin = false };
            this.exportMenu.Items.Add("Roles of all users (CSV)...", null, this.ExportUsers_Click);
            this.exportMenu.Items.Add("Roles of all teams (CSV)...", null, this.ExportTeams_Click);
            this.exportMenu.Items.Add("Business unit hierarchy (CSV)...", null, this.ExportBusinessUnits_Click);
            this.exportMenu.Items.Add("Business unit diagram for draw.io...", null, this.ExportDrawio_Click);
            this.exportMenu.Items.Add("Business unit diagram for Mermaid...", null, this.ExportMermaid_Click);

            this.btnExport = new LookButton { Text = "&Export", IsQuiet = true, Enabled = false, AccessibleRole = AccessibleRole.ButtonDropDown };
            this.btnExport.Click += this.btnExport_Click;
            this.toolTip.SetToolTip(this.btnExport, "Saves a CSV file for Excel, or a diagram. It holds everything you may read, also what is hidden or ignored here.");
            this.btnGiveRoles = new LookButton { Text = "&Give roles to others", Enabled = false };
            this.btnGiveRoles.Click += this.btnGiveRoles_Click;
            this.toolTip.SetToolTip(this.btnGiveRoles,
                "Opens the Role Assigner with the direct roles of the selected user, or the roles of the selected team, checked.\r\n" +
                "You choose there who gets them. This tool changes nothing.");
            this.bar = new ActionBar();
            this.bar.SetActions(this.btnExport, this.btnGiveRoles);
            SetTabOrder(this.btnExport, this.btnGiveRoles);

            Look.Primary(this.tsbLoad);
            Look.Style(this.toolStrip, isToolbar: true);
            if (Look.IsOn)
            {
                this.BackColor = Look.Ground;
                this.lblName.ForeColor = Look.Ink;
                this.lblFacts.ForeColor = Look.InkMuted;
                this.lblDisabledBadge.BackColor = Look.ErrorTint;
                this.lblDisabledBadge.ForeColor = Look.Error;
                // The line between the two sides.
                this.mainLayout.Paint += (s, e) => Look.Fill(e.Graphics, Look.Line, new Rectangle(right.Left - 1, 0, 1, this.mainLayout.Height));
            }

            // Docked controls added last sit outermost.
            this.Controls.Add(this.mainLayout);
            this.Controls.Add(this.bar);
            this.Controls.Add(this.lineResult);
            this.Controls.Add(this.toolStrip);
            SetTabOrder(this.toolStrip, this.lineResult, this.mainLayout, this.bar);
            this.Name = "UserTeamRoleInspectorControl";
            this.Size = new Size(820, 560);

            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private static ToolStripButton NewButton(string text, string toolTip, EventHandler click) =>
            new ToolStripButton(text, null, click) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = toolTip };

        private static ToolStrip NewStrip(params ToolStripItem[] items)
        {
            var strip = new ToolStrip { Dock = DockStyle.Top };
            strip.Items.AddRange(items);
            Look.Style(strip);
            return strip;
        }

        private static CheckBox NewCheckBox(string text, EventHandler changed)
        {
            var box = new CheckBox { Text = text, AutoSize = true, Checked = true };
            box.CheckedChanged += changed;
            return box;
        }

        /// <summary>A text inside an empty list. In front of it, not in it: a ListView paints over its own children.</summary>
        private static Label NewEmptyLabel(Panel host)
        {
            var label = new Label
            {
                Font = Look.Body,
                Bounds = new Rectangle(host.Px(12), host.Px(40), host.Width - host.Px(24), host.Px(80)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false,
                BackColor = Look.IsOn ? Look.Surface : SystemColors.Window,
                ForeColor = Look.IsOn ? Look.InkMuted : SystemColors.WindowText
            };
            host.Controls.Add(label);
            return label;
        }

        /// <summary>The name of a table, in a band like those of the cards.</summary>
        private static Label NewGroupLabel()
        {
            var label = new Label
            {
                Dock = DockStyle.Top,
                Height = Look.Px(28),
                Font = Look.Strong,
                Padding = new Padding(Look.Px(9), 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            if (Look.IsOn) label.ForeColor = Look.Ink;
            return label;
        }

        private static DataGridView NewGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;
            Look.Style(grid);
            return grid;
        }

        private static void SetColumns(DataGridView grid, params string[] columns)
        {
            grid.Columns.Clear();
            foreach (var name in columns)
            {
                var column = grid.Columns[grid.Columns.Add(name, name)];
                // Results are added as unbound text rows. The control handles header clicks and
                // issues the sort command explicitly for these programmatic columns.
                column.SortMode = DataGridViewColumnSortMode.Programmatic;
            }
            if (Look.IsOn) grid.Columns[0].DefaultCellStyle.ForeColor = Look.Ink;
        }

        /// <summary>
        /// The first two columns are names and share the room that the others leave. If that is not
        /// enough, the third gives way first: the team type, which the tooltip has as well. The names get
        /// what is left then, so that the last column never ends up outside the list.
        /// </summary>
        private void ConfigureListView(params (string Header, int Width, bool IsNumber)[] columns)
        {
            this.lbUsers.Columns.Clear();
            foreach (var (header, width, isNumber) in columns)
                this.lbUsers.Columns.Add(header, Look.Px(width), isNumber ? HorizontalAlignment.Right : HorizontalAlignment.Left).Tag = Look.Px(width);
            SizeListColumns();
        }

        private static readonly int MinNameWidth = Look.Px(100);
        private static readonly int MinOtherWidth = Look.Px(50);

        private void SizeListColumns()
        {
            var columns = this.lbUsers.Columns;
            if (columns.Count < 3) return;

            var room = this.lbUsers.Width - SystemInformation.VerticalScrollBarWidth - 4;
            for (var i = 2; i < columns.Count; i++) room -= (int)columns[i].Tag;
            var third = (int)columns[2].Tag;
            var missing = Math.Min(Math.Max(0, 2 * MinNameWidth - room), Math.Max(0, third - MinOtherWidth));
            columns[2].Width = third - missing;
            room += missing;
            columns[0].Width = Math.Max(0, room * 57 / 100);
            columns[1].Width = Math.Max(0, room - columns[0].Width);
        }

        /// <summary>The badge stands beside the name, and the sentence below takes as many lines as it needs.</summary>
        private void ArrangeHead()
        {
            // The labels start a little left of their text.
            int edge = Look.Px(9), room = this.detailHead.Width - 2 * edge;
            if (room <= 0) return;
            var badge = this.lblDisabledBadge.Visible ? TextRenderer.MeasureText(this.lblDisabledBadge.Text, Look.Small).Width + Look.Px(12) : 0;
            var name = TextRenderer.MeasureText(this.lblName.Text, Look.Title, Size.Empty, TextFormatFlags.NoPrefix).Width + Look.Px(8);
            name = Math.Min(name, room - badge);
            this.lblName.SetBounds(edge, Look.Px(4), name, Look.Px(26));
            this.lblDisabledBadge.SetBounds(edge + name, Look.Px(8), badge, Look.Px(20));
            var facts = TextRenderer.MeasureText(this.lblFacts.Text, Look.Body, new Size(room - Look.Px(8), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Look.Px(4);
            this.lblFacts.SetBounds(edge, Look.Px(30), room, facts);
            var height = Look.Px(30) + facts + Look.Px(5);
            if (this.detailHead.Height != height) this.detailHead.Height = height;
        }

        // Docked controls are added from the inside out, which would also be the order of the Tab key.
        // Tool strips are left out of it unless told otherwise.
        private static void SetTabOrder(params Control[] controls)
        {
            for (var i = 0; i < controls.Length; i++) controls[i].TabIndex = i;
            foreach (var strip in controls.OfType<ToolStrip>()) strip.TabStop = true;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private const int EM_SETCUEBANNER = 0x1501;

        // Sent once the handle exists, and again if it is ever recreated.
        private static void SetCueBanner(TextBox textBox, string text) =>
            textBox.HandleCreated += (s, e) => SendMessage(textBox.Handle, EM_SETCUEBANNER, IntPtr.Zero, text);
    }
}
