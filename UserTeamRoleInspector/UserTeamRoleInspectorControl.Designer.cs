using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace UserTeamRoleInspector
{
    partial class UserTeamRoleInspectorControl
    {
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        private ToolStripDropDownButton tsbExport;
        private ToolStripButton tsbGiveRoles;
        private ToolStripMenuItem tsmExportUsers;
        private ToolStripMenuItem tsmExportTeams;
        private ToolStripMenuItem tsmExportBusinessUnits;
        private ToolStripMenuItem tsmExportDrawio;
        private ToolStripMenuItem tsmExportMermaid;

        private TableLayoutPanel mainLayout;

        private Panel pickerModePill;
        private PillButton btnPillModeUsers;
        private PillButton btnPillModeTeams;
        private PillButton btnPillModeRoles;

        private Label lblUsers;
        private TextBox txtUserFilter;
        private CheckBox chkHideDisabled;
        private CheckBox chkHideUnused;
        private CheckBox chkIgnoreAgentTeams;
        private CheckBox chkIgnoreAccessTeams;
        private ListView lbUsers;
        private Label lblEmpty;
        private Label lblGridNote;

        private Panel detailCard;
        private Label lblName;
        private Label lblBusinessUnit;
        private Label lblDisabledBadge;
        private Label lblDirectTile;
        private Label lblTeamTile;

        private Panel viewTogglePill;
        private PillButton btnPillGrid;
        private PillButton btnPillCards;
        private PillButton btnPillHierarchy;

        private SplitContainer gridsSplit;
        private Label lblDirectHeader;
        private DataGridView dgvDirect;
        private Label lblTeamHeader;
        private DataGridView dgvTeam;
        private CardListView cardList;
        private CardListView hierarchyList;

        private StatusStrip statusStrip;
        private ToolStripStatusLabel lblStatus;
        private ToolStripStatusLabel lblEnvironment;

        private void InitializeComponent()
        {
            this.toolStrip = new ToolStrip();
            this.tsbLoad = new ToolStripButton();
            this.tsbExport = new ToolStripDropDownButton();
            this.tsbGiveRoles = new ToolStripButton();
            this.tsmExportUsers = new ToolStripMenuItem();
            this.tsmExportTeams = new ToolStripMenuItem();
            this.tsmExportBusinessUnits = new ToolStripMenuItem();
            this.tsmExportDrawio = new ToolStripMenuItem();
            this.tsmExportMermaid = new ToolStripMenuItem();

            this.mainLayout = new TableLayoutPanel();

            this.pickerModePill = new Panel();
            this.btnPillModeUsers = new PillButton();
            this.btnPillModeTeams = new PillButton();
            this.btnPillModeRoles = new PillButton();

            this.lblUsers = new Label();
            this.txtUserFilter = new TextBox();
            this.chkHideDisabled = new CheckBox();
            this.chkHideUnused = new CheckBox();
            this.chkIgnoreAgentTeams = new CheckBox();
            this.chkIgnoreAccessTeams = new CheckBox();
            this.lbUsers = new ListView();
            this.lblEmpty = new Label();
            this.lblGridNote = new Label();

            this.detailCard = new Panel();
            this.lblName = new Label();
            this.lblBusinessUnit = new Label();
            this.lblDisabledBadge = new Label();
            this.lblDirectTile = CountLabel();
            this.lblTeamTile = CountLabel();

            this.viewTogglePill = new Panel();
            this.btnPillGrid = new PillButton();
            this.btnPillCards = new PillButton();
            this.btnPillHierarchy = new PillButton();

            this.gridsSplit = new SplitContainer();
            this.lblDirectHeader = new Label();
            this.dgvDirect = new DataGridView();
            this.lblTeamHeader = new Label();
            this.dgvTeam = new DataGridView();
            this.cardList = new CardListView();
            this.hierarchyList = new CardListView();

            this.statusStrip = new StatusStrip();
            this.lblStatus = new ToolStripStatusLabel();
            this.lblEnvironment = new ToolStripStatusLabel();

            ((System.ComponentModel.ISupportInitialize)(this.dgvDirect)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.dgvTeam)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.gridsSplit)).BeginInit();
            this.SuspendLayout();

            // ---- ToolStrip ----
            this.tsbLoad.Text = "Load / Refresh Users";
            this.tsbLoad.Image = CreateRefreshIcon();
            this.tsbLoad.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbLoad.Click += new System.EventHandler(this.tsbLoad_Click);

            this.tsbExport.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbExport.Enabled = false;
            this.tsbExport.Text = "Export";
            this.tsbExport.ToolTipText = "Saves a CSV file for Excel, or a diagram. It holds everything you may read, also what is hidden or ignored here.";
            this.tsmExportUsers.Text = "Roles of all users (CSV)...";
            this.tsmExportUsers.Click += new System.EventHandler(this.tsmExportUsers_Click);
            this.tsmExportTeams.Text = "Roles of all teams (CSV)...";
            this.tsmExportTeams.Click += new System.EventHandler(this.tsmExportTeams_Click);
            this.tsmExportBusinessUnits.Text = "Business unit hierarchy (CSV)...";
            this.tsmExportBusinessUnits.Click += new System.EventHandler(this.tsmExportBusinessUnits_Click);
            this.tsmExportDrawio.Text = "Business unit diagram for draw.io...";
            this.tsmExportDrawio.Click += new System.EventHandler(this.tsmExportDrawio_Click);
            this.tsmExportMermaid.Text = "Business unit diagram for Mermaid...";
            this.tsmExportMermaid.Click += new System.EventHandler(this.tsmExportMermaid_Click);
            this.tsbExport.DropDownItems.AddRange(new ToolStripItem[] { this.tsmExportUsers, this.tsmExportTeams, this.tsmExportBusinessUnits, this.tsmExportDrawio, this.tsmExportMermaid });

            this.tsbGiveRoles.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbGiveRoles.Enabled = false;
            this.tsbGiveRoles.Text = "Give these roles to others...";
            this.tsbGiveRoles.ToolTipText = "Opens the Role Assigner with the direct roles of the selected user, or the roles of the selected team, checked.\r\nYou choose there who gets them. This tool changes nothing.";
            this.tsbGiveRoles.Click += new System.EventHandler(this.tsbGiveRoles_Click);

            this.toolStrip.Items.AddRange(new ToolStripItem[] { this.tsbLoad, this.tsbExport, this.tsbGiveRoles });
            this.toolStrip.Location = new System.Drawing.Point(0, 0);
            this.toolStrip.GripStyle = ToolStripGripStyle.Hidden;
            this.toolStrip.TabStop = true;
            this.toolStrip.TabIndex = 0;

            // ---- Main 2-pane layout: master list | detail + results ----
            // Percent-sized columns keep both panes responsive as the XrmToolBox host is resized.
            this.mainLayout.Dock = DockStyle.Fill;
            this.mainLayout.ColumnCount = 2;
            this.mainLayout.RowCount = 1;
            this.mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            this.mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
            this.mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.mainLayout.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
            this.mainLayout.TabIndex = 1;

            // Left: master list
            // ---- Users|Teams segmented toggle, above the master list ----
            this.pickerModePill.Location = new Point(2, 4);
            this.pickerModePill.Size = new Size(240, 26);

            ConfigurePill(this.btnPillModeUsers, "Users", new Rectangle(0, 0, 80, 26));
            this.btnPillModeUsers.Click += new System.EventHandler(this.btnPillModeUsers_Click);

            ConfigurePill(this.btnPillModeTeams, "Teams", new Rectangle(80, 0, 80, 26));
            this.btnPillModeTeams.Click += new System.EventHandler(this.btnPillModeTeams_Click);

            ConfigurePill(this.btnPillModeRoles, "Roles", new Rectangle(160, 0, 80, 26));
            this.btnPillModeRoles.Click += new System.EventHandler(this.btnPillModeRoles_Click);

            this.pickerModePill.Controls.Add(this.btnPillModeUsers);
            this.pickerModePill.Controls.Add(this.btnPillModeTeams);
            this.pickerModePill.Controls.Add(this.btnPillModeRoles);

            var modeHost = new Panel { Dock = DockStyle.Top, Height = 34, TabIndex = 0 };
            modeHost.Controls.Add(this.pickerModePill);

            this.lblUsers.Text = "Users";
            this.lblUsers.Dock = DockStyle.Top;
            this.lblUsers.Height = 20;
            this.lblUsers.Padding = new Padding(2, 3, 0, 0);

            this.txtUserFilter.Dock = DockStyle.Fill;
            this.txtUserFilter.BorderStyle = BorderStyle.None;
            this.txtUserFilter.TextChanged += new System.EventHandler(this.txtUserFilter_TextChanged);
            var userFilterBox = CreateSearchBox(this.txtUserFilter);
            userFilterBox.TabIndex = 1;

            this.chkHideDisabled.Text = "Hide disabled users";
            this.chkHideDisabled.Dock = DockStyle.Top;
            this.chkHideDisabled.AutoSize = true;
            this.chkHideDisabled.Padding = new Padding(2, 4, 0, 4);
            this.chkHideDisabled.Checked = true;
            this.chkHideDisabled.TabIndex = 2;
            this.chkHideDisabled.CheckedChanged += new System.EventHandler(this.chkHideDisabled_CheckedChanged);

            this.chkHideUnused.Text = "Hide roles that nobody has";
            this.chkHideUnused.Dock = DockStyle.Top;
            this.chkHideUnused.AutoSize = true;
            this.chkHideUnused.Padding = new Padding(2, 4, 0, 4);
            this.chkHideUnused.Checked = true;
            this.chkHideUnused.TabIndex = 2;
            this.chkHideUnused.Visible = false;
            this.chkHideUnused.CheckedChanged += new System.EventHandler(this.chkHideUnused_CheckedChanged);

            this.chkIgnoreAgentTeams.Text = "Ignore Agent Teams";
            this.chkIgnoreAgentTeams.Dock = DockStyle.Top;
            this.chkIgnoreAgentTeams.AutoSize = true;
            this.chkIgnoreAgentTeams.Padding = new Padding(2, 4, 0, 4);
            this.chkIgnoreAgentTeams.Checked = true;
            this.chkIgnoreAgentTeams.TabIndex = 4;
            this.chkIgnoreAgentTeams.Visible = false;
            this.chkIgnoreAgentTeams.CheckedChanged += new System.EventHandler(this.chkIgnoreAgentTeams_CheckedChanged);

            this.chkIgnoreAccessTeams.Text = "Ignore Access Teams";
            this.chkIgnoreAccessTeams.Dock = DockStyle.Top;
            this.chkIgnoreAccessTeams.AutoSize = true;
            this.chkIgnoreAccessTeams.Padding = new Padding(2, 4, 0, 4);
            this.chkIgnoreAccessTeams.Checked = true;
            this.chkIgnoreAccessTeams.TabIndex = 3;
            this.chkIgnoreAccessTeams.Visible = false;
            this.chkIgnoreAccessTeams.CheckedChanged += new System.EventHandler(this.chkIgnoreAccessTeams_CheckedChanged);

            this.lbUsers.Dock = DockStyle.Fill;
            this.lbUsers.View = View.Details;
            this.lbUsers.FullRowSelect = true;
            this.lbUsers.GridLines = true;
            this.lbUsers.HideSelection = false;
            this.lbUsers.MultiSelect = false;
            this.lbUsers.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            this.lbUsers.Font = new Font("Segoe UI", 10f);
            this.lbUsers.ShowItemToolTips = true;
            this.lbUsers.SelectedIndexChanged += new System.EventHandler(this.lbUsers_SelectedIndexChanged);
            this.lbUsers.SizeChanged += (s, e) => SizeListColumns();

            // Says inside the empty list why it is empty. The status bar says it too, for screen readers.
            var listHost = new Panel { Dock = DockStyle.Fill, TabIndex = 5 };
            ConfigureEmptyLabel(this.lblEmpty, listHost);
            listHost.Controls.Add(this.lbUsers);

            var listPanel = new Panel { Dock = DockStyle.Fill, TabIndex = 0 };
            // NOTE: add order = docked controls draw top-most last, so add Fill first, then the Top items.
            listPanel.Controls.Add(listHost);
            listPanel.Controls.Add(this.chkHideDisabled);
            listPanel.Controls.Add(this.chkHideUnused);
            listPanel.Controls.Add(this.chkIgnoreAgentTeams);
            listPanel.Controls.Add(this.chkIgnoreAccessTeams);
            listPanel.Controls.Add(userFilterBox);
            listPanel.Controls.Add(this.lblUsers);
            listPanel.Controls.Add(modeHost);
            this.mainLayout.Controls.Add(listPanel, 0, 0);

            // Right: detail header + split results grids
            // Two rows, each with the part that may be shortened filling what the right side leaves.
            // The view toggle and the counts so stay in place however long the names are.
            this.detailCard.Dock = DockStyle.Top;
            this.detailCard.Height = 78;
            this.detailCard.Padding = new Padding(10, 8, 10, 8);
            this.detailCard.TabIndex = 0;

            var nameRow = new Panel { Dock = DockStyle.Fill };
            var factsRow = new Panel { Dock = DockStyle.Bottom, Height = 26 };

            this.lblName.Dock = DockStyle.Fill;
            this.lblName.AutoEllipsis = true;
            this.lblName.TextAlign = ContentAlignment.MiddleLeft;
            this.lblName.Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
            this.lblName.Text = "Select a user";

            this.lblDisabledBadge.AutoSize = true;
            this.lblDisabledBadge.Dock = DockStyle.Right;
            this.lblDisabledBadge.Padding = new Padding(8, 5, 8, 5);
            this.lblDisabledBadge.Text = "DISABLED";
            this.lblDisabledBadge.Visible = false;

            this.lblBusinessUnit.Dock = DockStyle.Fill;
            this.lblBusinessUnit.AutoEllipsis = true;
            this.lblBusinessUnit.TextAlign = ContentAlignment.MiddleLeft;

            // ---- Grid|Cards|Hierarchy segmented toggle, by the detail card / stat tiles ----
            this.viewTogglePill.Size = new Size(225, 28);
            this.viewTogglePill.Dock = DockStyle.Right;

            ConfigurePill(this.btnPillGrid, "Grid", new Rectangle(0, 0, 70, 28));
            this.btnPillGrid.Click += new System.EventHandler(this.btnPillGrid_Click);

            ConfigurePill(this.btnPillCards, "Cards", new Rectangle(70, 0, 70, 28));
            this.btnPillCards.Click += new System.EventHandler(this.btnPillCards_Click);

            ConfigurePill(this.btnPillHierarchy, "Hierarchy", new Rectangle(140, 0, 85, 28));
            this.btnPillHierarchy.Click += new System.EventHandler(this.btnPillHierarchy_Click);

            this.viewTogglePill.Controls.Add(this.btnPillGrid);
            this.viewTogglePill.Controls.Add(this.btnPillCards);
            this.viewTogglePill.Controls.Add(this.btnPillHierarchy);

            // Add order again: Fill first, then from the inner to the outer docked control.
            nameRow.Controls.Add(this.lblName);
            nameRow.Controls.Add(this.viewTogglePill);
            factsRow.Controls.Add(this.lblBusinessUnit);
            factsRow.Controls.Add(this.lblDisabledBadge);
            factsRow.Controls.Add(this.lblDirectTile);
            factsRow.Controls.Add(this.lblTeamTile);
            this.detailCard.Controls.Add(nameRow);
            this.detailCard.Controls.Add(factsRow);

            this.gridsSplit.Dock = DockStyle.Fill;
            this.gridsSplit.Orientation = Orientation.Horizontal;
            this.gridsSplit.SplitterDistance = 140;
            this.gridsSplit.TabIndex = 2;

            this.lblDirectHeader.Text = "Direct roles";
            this.lblDirectHeader.Dock = DockStyle.Top;
            this.lblDirectHeader.Height = 22;
            this.lblDirectHeader.Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            this.lblDirectHeader.Padding = new Padding(2, 4, 0, 0);

            this.dgvDirect.Dock = DockStyle.Fill;
            ConfigureGrid(this.dgvDirect, "Role", "Role Business Unit");

            // Says what the cards say in a row: that roles are being read, or why there are none.
            var directHost = new Panel { Dock = DockStyle.Fill };
            ConfigureEmptyLabel(this.lblGridNote, directHost);
            directHost.Controls.Add(this.dgvDirect);

            var directPanel = new Panel { Dock = DockStyle.Fill };
            directPanel.Controls.Add(directHost);
            directPanel.Controls.Add(this.lblDirectHeader);
            this.gridsSplit.Panel1.Controls.Add(directPanel);

            this.lblTeamHeader.Text = "Roles through teams";
            this.lblTeamHeader.Dock = DockStyle.Top;
            this.lblTeamHeader.Height = 22;
            this.lblTeamHeader.Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            this.lblTeamHeader.Padding = new Padding(2, 4, 0, 0);

            this.dgvTeam.Dock = DockStyle.Fill;
            ConfigureGrid(this.dgvTeam, "Role", "Role Business Unit", "Team", "Team Business Unit");

            var teamPanel = new Panel { Dock = DockStyle.Fill };
            teamPanel.Controls.Add(this.dgvTeam);
            teamPanel.Controls.Add(this.lblTeamHeader);
            this.gridsSplit.Panel2.Controls.Add(teamPanel);

            this.cardList.Dock = DockStyle.Fill;
            this.cardList.TabIndex = 1;
            this.hierarchyList.Dock = DockStyle.Fill;
            this.hierarchyList.TabIndex = 3;
            this.hierarchyList.Visible = false;

            var detailPanel = new Panel { Dock = DockStyle.Fill, TabIndex = 1 };
            detailPanel.Controls.Add(this.cardList);
            detailPanel.Controls.Add(this.hierarchyList);
            detailPanel.Controls.Add(this.gridsSplit);
            detailPanel.Controls.Add(this.detailCard);
            this.mainLayout.Controls.Add(detailPanel, 1, 0);

            // Default view on load is Cards, not Grid (decided when resolving #6; the tree it
            // replaced spent a whole row per role just to name the role's business unit).
            this.gridsSplit.Visible = false;
            this.cardList.Visible = true;
            this.btnPillModeUsers.Checked = true;
            this.btnPillCards.Checked = true;

            // ---- StatusStrip ----
            this.lblStatus.Spring = true;
            this.lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            this.statusStrip.Items.Add(this.lblStatus);
            this.statusStrip.Items.Add(this.lblEnvironment);
            this.statusStrip.ShowItemToolTips = true;

            // ---- Control ----
            this.Controls.Add(this.mainLayout);
            this.Controls.Add(this.statusStrip);
            this.Controls.Add(this.toolStrip);
            this.Name = "UserTeamRoleInspectorControl";
            this.Size = new System.Drawing.Size(820, 560);
            ApplyColors();

            ((System.ComponentModel.ISupportInitialize)(this.dgvDirect)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.dgvTeam)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.gridsSplit)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        /// <summary>A text inside an empty list. In front of it, not in it: a ListView paints over its own children.</summary>
        private static void ConfigureEmptyLabel(Label label, Panel host)
        {
            label.Bounds = new Rectangle(3, 40, host.ClientSize.Width - 6, 60);
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            label.TextAlign = ContentAlignment.TopCenter;
            label.Padding = new Padding(8, 0, 8, 0);
            label.BackColor = SystemColors.Window;
            label.ForeColor = SystemColors.WindowText;
            host.Controls.Add(label);
        }

        private static void ConfigureGrid(DataGridView grid, params string[] columns)
        {
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.BackgroundColor = SystemColors.Window;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.ColumnHeaderMouseClick -= Grid_ColumnHeaderMouseClick;
            grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;
            foreach (var c in columns)
            {
                var column = grid.Columns[grid.Columns.Add(c, c)];
                // Results are added as unbound text rows. The control handles header clicks and
                // issues the sort command explicitly for these programmatic columns.
                column.SortMode = DataGridViewColumnSortMode.Programmatic;
            }
        }

        /// <summary>
        /// The first two columns are names and share the room that the others leave. If that is not
        /// enough, the third gives way first: the team type, which the tooltip has as well. The names get
        /// what is left then, so that the last column never ends up outside the list.
        /// </summary>
        private void ConfigureListView(params (string Header, int Width)[] columns)
        {
            this.lbUsers.Columns.Clear();
            foreach (var (header, width) in columns)
                this.lbUsers.Columns.Add(header, width).Tag = width;
            SizeListColumns();
        }

        private const int MinNameWidth = 100;
        private const int MinOtherWidth = 50;

        private void SizeListColumns()
        {
            var columns = this.lbUsers.Columns;
            if (columns.Count < 3) return;

            var room = this.lbUsers.Width - SystemInformation.VerticalScrollBarWidth - 4;
            for (var i = 2; i < columns.Count; i++) room -= (int)columns[i].Tag;
            var type = (int)columns[2].Tag;
            var missing = Math.Min(Math.Max(0, 2 * MinNameWidth - room), Math.Max(0, type - MinOtherWidth));
            columns[2].Width = type - missing;
            room += missing;
            columns[0].Width = Math.Max(0, Math.Max(Math.Min(MinNameWidth, room / 2), Math.Min(room * 54 / 100, room - MinNameWidth)));
            columns[1].Width = Math.Max(0, room - columns[0].Width);
        }

        private static void ConfigurePill(PillButton pill, string text, Rectangle bounds)
        {
            pill.Text = text;
            pill.Bounds = bounds;
        }

        private static Label CountLabel() => new Label
        {
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(8, 5, 8, 5),
            Visible = false
        };

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            ApplyColors();
        }

        // Fixed colors would put light text on a light tint in a dark contrast theme.
        private void ApplyColors()
        {
            void Tint(Control control, Color back, Color ink)
            {
                control.BackColor = SystemInformation.HighContrast ? SystemColors.Control : back;
                control.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : ink;
            }
            Tint(this.detailCard, Color.FromArgb(250, 250, 250), SystemColors.ControlText);
            Tint(this.lblBusinessUnit, Color.Transparent, Color.FromArgb(85, 92, 105));
            Tint(this.lblDisabledBadge, Color.FromArgb(250, 230, 230), Color.FromArgb(160, 30, 30));
            Tint(this.lblDirectTile, Color.FromArgb(225, 235, 250), SystemColors.ControlText);
            Tint(this.lblTeamTile, Color.FromArgb(235, 245, 230), SystemColors.ControlText);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private const int EM_SETCUEBANNER = 0x1501;

        // Native "cue banner" placeholder text - shown only while the box is empty and unfocused,
        // and never interferes with the actual Text value used by the filter logic. Deferred to
        // HandleCreated (rather than sent immediately) so it doesn't force premature Win32 handle
        // creation on a still-unparented control, and so it's reapplied if the handle is ever
        // recreated (e.g. by host theming).
        private static void SetCueBanner(TextBox textBox, string text) =>
            textBox.HandleCreated += (s, e) => SendMessage(textBox.Handle, EM_SETCUEBANNER, IntPtr.Zero, text);

        // Wraps a filter TextBox with a magnifying-glass icon and a bordered frame so it reads as
        // a search box rather than a plain, purpose-unclear textbox. The caller must already have
        // set the TextBox's Dock to Fill and BorderStyle to None. Matches the sibling Assigner
        // repo's search box styling exactly.
        private static Panel CreateSearchBox(TextBox textBox)
        {
            var icon = new PictureBox
            {
                Image = CreateSearchIcon(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Dock = DockStyle.Left,
                Cursor = Cursors.IBeam,
                BackColor = SystemColors.Window,
            };
            // Clicking the icon should focus the box, same as clicking the box itself.
            icon.Click += (s, e) => textBox.Focus();

            var container = new Panel
            {
                Dock = DockStyle.Top,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = SystemColors.Window,
            };
            // Add order = docked controls draw top-most last, so add Fill first, then Left.
            container.Controls.Add(textBox);
            container.Controls.Add(icon);

            // TextBox.Font is ambient (falls back to Control.DefaultFont until the control is
            // actually parented into a tree with a real Font, e.g. once the XTB host themes the
            // plugin), so size off FontChanged rather than computing PreferredHeight once here -
            // that would freeze in the wrong height if the host's font differs from the default.
            void SyncToFont(object s, EventArgs e)
            {
                container.Height = textBox.PreferredHeight + 2;
                icon.Width = container.Height;
            }
            textBox.FontChanged += SyncToFont;
            SyncToFont(null, EventArgs.Empty);

            SetCueBanner(textBox, "Search...");

            return container;
        }

        // Monochrome magnifying glass for the search-box icon; deliberately uncolored so it reads
        // as an inline glyph inside a white textbox rather than a toolbar badge.
        internal static Image CreateSearchIcon()
        {
            var bmp = new Bitmap(14, 14);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var pen = new Pen(Color.FromArgb(120, 120, 120), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(pen, 1f, 1f, 7.5f, 7.5f);
                    g.DrawLine(pen, 8.0f, 8.0f, 12.5f, 12.5f);
                }
            }
            return bmp;
        }

        // Toolbar-sized (16x16) circular arrow, matching the sibling Assigner plugin's style.
        internal static Image CreateRefreshIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(0, 110, 190)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                var rect = new RectangleF(3.5f, 3.5f, 9, 9);
                using (var pen = new Pen(Color.White, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, rect, -40, 260);

                const double endAngle = 220 * Math.PI / 180;
                var cx = rect.X + rect.Width / 2;
                var cy = rect.Y + rect.Height / 2;
                var tipX = cx + rect.Width / 2 * Math.Cos(endAngle);
                var tipY = cy + rect.Height / 2 * Math.Sin(endAngle);
                var tip = new PointF((float)tipX, (float)tipY);
                var p1 = new PointF((float)(tipX - 2.6), (float)(tipY - 0.5));
                var p2 = new PointF((float)(tipX + 1.0), (float)(tipY - 2.3));
                using (var whiteBrush = new SolidBrush(Color.White))
                    g.FillPolygon(whiteBrush, new[] { p1, p2, tip });
            }
            return bmp;
        }
    }
}
