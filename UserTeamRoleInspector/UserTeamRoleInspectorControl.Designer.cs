using System;
using System.Drawing;
using System.Windows.Forms;
using AddonLook;

namespace UserTeamRoleInspector
{
    partial class UserTeamRoleInspectorControl
    {
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        // What the list leaves out. Only those of the open list are shown.
        private CheckBox chkHideDisabled;
        private CheckBox chkHideUnused;
        private CheckBox chkIgnoreAgentTeams;
        private CheckBox chkIgnoreAccessTeams;
        private ToolStripControlHost tshHideDisabled;
        private ToolStripControlHost tshHideUnused;
        private ToolStripControlHost tshIgnoreAgentTeams;
        private ToolStripControlHost tshIgnoreAccessTeams;
        private ToolStripLabel tslEnvironment;

        /// <summary>Covers the toolbar while a list or an export is read.</summary>
        private StopBar stopBar;

        // Everything below the toolbar.
        private InspectorView view;
        private LookButton btnLoad;
        private LookButton btnExport;
        private LookButton btnGiveRoles;
        private MessageLine lineResult;
        /// <summary>The list and the answer count differently.</summary>
        private MessageLine lineDifferent;
        private ToolTip toolTip;

        private void InitializeComponent()
        {
            this.SuspendLayout();
            this.toolTip = new ToolTip();

            // ---- Toolbar ----
            this.tsbLoad = new ToolStripButton("Load / Refresh", null, this.tsbLoad_Click) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Load the users, teams or roles (F5)." };
            this.chkHideDisabled = NewCheckBox("Hide disabled users");
            this.chkHideUnused = NewCheckBox("Hide roles that nobody has");
            this.chkIgnoreAgentTeams = NewCheckBox("Ignore agent teams");
            this.chkIgnoreAccessTeams = NewCheckBox("Ignore access teams");
            this.tshHideDisabled = new ToolStripControlHost(this.chkHideDisabled);
            this.tshHideUnused = new ToolStripControlHost(this.chkHideUnused);
            this.tshIgnoreAgentTeams = new ToolStripControlHost(this.chkIgnoreAgentTeams);
            this.tshIgnoreAccessTeams = new ToolStripControlHost(this.chkIgnoreAccessTeams);
            this.tslEnvironment = new ToolStripLabel { Alignment = ToolStripItemAlignment.Right };
            this.toolStrip = new ToolStrip { TabStop = true };
            this.toolStrip.Items.AddRange(new ToolStripItem[]
            {
                this.tsbLoad, this.tshHideDisabled, this.tshHideUnused, this.tshIgnoreAgentTeams, this.tshIgnoreAccessTeams, this.tslEnvironment
            });
            Look.Primary(this.tsbLoad);
            Look.Style(this.toolStrip, isToolbar: true);
            this.stopBar = new StopBar(this.toolStrip);

            // ---- Actions ----
            this.btnLoad = new LookButton { Text = "&Load / Refresh", IsPrimary = true };
            this.btnLoad.Click += this.tsbLoad_Click;
            this.btnExport = new LookButton { Text = "&Export", AccessibleRole = AccessibleRole.ButtonDropDown };
            this.btnExport.Click += this.btnExport_Click;
            this.toolTip.SetToolTip(this.btnExport, "Saves a CSV file for Excel, or a diagram. It holds everything you may read, also what is hidden or ignored here.");
            this.btnGiveRoles = new LookButton { Text = "&Give roles to others", IsPrimary = true };
            this.btnGiveRoles.Click += this.btnGiveRoles_Click;
            this.toolTip.SetToolTip(this.btnGiveRoles,
                "Opens the Role Assigner with the direct roles of the selected user, or the roles of the selected team.\r\n" +
                "You choose there who gets them. This tool changes nothing.");

            // ---- Everything else ----
            this.lineResult = new MessageLine();
            this.lineDifferent = new MessageLine();
            this.view = new InspectorView(this._desk, this.btnLoad, this.btnExport, this.btnGiveRoles) { TabIndex = 2 };
            this.view.SetMessageLines(this.lineResult, this.lineDifferent);
            this.view.Opened += this.OpenList;
            this.view.Picked += this.ReadRecord;
            this.view.Asked += this.OpenRecord;

            // The last one docks first.
            this.Controls.Add(this.view);
            this.Controls.Add(this.toolStrip);
            this.Controls.Add(this.stopBar);
            this.toolStrip.TabIndex = 0;
            this.stopBar.TabIndex = 1;
            if (Look.IsOn) this.BackColor = Look.Ground;
            this.Name = "UserTeamRoleInspectorControl";
            this.Size = new Size(1000, 600);

            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private CheckBox NewCheckBox(string text)
        {
            var box = new CheckBox { Text = text, AutoSize = true, Checked = true };
            box.CheckedChanged += this.Filter_CheckedChanged;
            return box;
        }
    }
}
