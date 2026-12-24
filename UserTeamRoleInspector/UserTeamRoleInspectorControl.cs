using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using UserTeamRoleInspector.Core;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace UserTeamRoleInspector
{
    // IMessageBusHost is XrmToolBox's host-mediated channel between tools; implementing it is what
    // lets "Modernized BU Security Role Assigner" hand us the team/user it has selected. See
    // OnIncomingMessage for the receiving path.
    public partial class UserTeamRoleInspectorControl : PluginControlBase, IMessageBusHost
    {
        // Which dataset the master list currently shows. The list, filter box, detail card and
        // results grids are all shared controls whose content/labels swap per mode - there is no
        // separate Team screen.
        private enum PickerMode { Users, Teams }
        private PickerMode _mode = PickerMode.Users;

        // Full, unfiltered caches. lbUsers is populated from whichever one matches _mode (with the
        // text filter, and for Users, the hide-disabled checkbox, applied).
        private List<UserItem> _allUsers = new List<UserItem>();
        private List<TeamItem> _allTeams = new List<TeamItem>();

        // Parallel to lbUsers.Items for the active mode: which item each visible row maps to.
        private List<UserItem> _filteredUsers = new List<UserItem>();
        private List<TeamItem> _filteredTeams = new List<TeamItem>();

        // Which lists have been read from the current connection. Not the same as "has rows".
        private readonly HashSet<PickerMode> _loaded = new HashSet<PickerMode>();

        // Which connection the lists belong to and what is running. Only touched on the UI thread.
        private readonly ToolSession _session = new ToolSession();

        // A load was asked for while another one was running.
        private bool _loadNext;

        public UserTeamRoleInspectorControl()
        {
            InitializeComponent();
            ConnectionUpdated += OnConnectionSwitched;
        }

        /// <summary>
        /// Everything on screen came from the old connection, so it goes. XrmToolBox raises this
        /// before it calls back the method that asked for a connection.
        /// </summary>
        private void OnConnectionSwitched(object sender, ConnectionUpdatedEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(() => OnConnectionSwitched(sender, e)));
                return;
            }

            _session.ConnectionSwitched();
            _loaded.Clear();
            _allUsers = new List<UserItem>();
            _allTeams = new List<TeamItem>();
            PopulateList();
        }

        // ------------------------------------------------------------------ UI events

        private void tsbLoad_Click(object sender, EventArgs e) =>
            ExecuteMethod(LoadList);

        private void txtUserFilter_TextChanged(object sender, EventArgs e) => PopulateList();

        private void chkHideDisabled_CheckedChanged(object sender, EventArgs e) => PopulateList();

        private void chkIgnoreAgentTeams_CheckedChanged(object sender, EventArgs e)
        {
            if (_mode != PickerMode.Teams) return;
            ExecuteMethod(LoadList);
        }

        private void chkIgnoreAccessTeams_CheckedChanged(object sender, EventArgs e)
        {
            if (_mode != PickerMode.Teams) return;
            ExecuteMethod(LoadList);
        }

        private void lbUsers_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_mode == PickerMode.Users)
            {
                var selected = GetSelectedUser();
                if (selected == null) { ClearDetail(); return; }
                LoadAssignments(selected);
            }
            else
            {
                var selected = GetSelectedTeam();
                if (selected == null) { ClearDetail(); return; }
                LoadTeamDetail(selected);
            }
        }

        private void btnPillModeUsers_Click(object sender, EventArgs e) => SwitchMode(PickerMode.Users);

        private void btnPillModeTeams_Click(object sender, EventArgs e) => SwitchMode(PickerMode.Teams);

        // Switching the toggle re-renders the already-loaded result; it never re-queries Dataverse.
        private void btnPillGrid_Click(object sender, EventArgs e)
        {
            gridsSplit.Visible = true;
            cardList.Visible = false;
            SetPillActive(btnPillGrid, btnPillCards);
        }

        private void btnPillCards_Click(object sender, EventArgs e)
        {
            cardList.Visible = true;
            gridsSplit.Visible = false;
            SetPillActive(btnPillCards, btnPillGrid);
        }

        // ------------------------------------------------------------------ Mode switch

        private void SwitchMode(PickerMode mode)
        {
            if (_mode == mode) return;
            _mode = mode;

            var isUsers = mode == PickerMode.Users;
            if (isUsers)
                SetPillActive(btnPillModeUsers, btnPillModeTeams);
            else
                SetPillActive(btnPillModeTeams, btnPillModeUsers);

            lblUsers.Text = isUsers ? "Users" : "Teams";
            chkHideDisabled.Visible = isUsers;
            chkIgnoreAgentTeams.Visible = !isUsers;
            chkIgnoreAccessTeams.Visible = !isUsers;
            tsbLoad.Text = isUsers ? "Load / Refresh Users" : "Load / Refresh Teams";

            // Both modes have sections the cards can band up - Direct/per-team in user mode, the
            // team's own roles and its members in team mode - so the toggle stays available in both.
            cardList.Visible = true;
            gridsSplit.Visible = false;
            SetPillActive(btnPillCards, btnPillGrid);

            lblDirectHeader.Text = isUsers ? "Direct Assignments" : "Team Roles";
            lblTeamHeader.Text = isUsers ? "Team-Derived Assignments" : "Team Members";

            ConfigureListView(lbUsers, isUsers
                ? new[] { "Full Name", "Business Unit", "Direct Assignments", "Team-Derived Assignments" }
                : new[] { "Team Name", "Business Unit", "Team Type", "Roles", "Members" });

            dgvTeam.Columns.Clear();
            if (isUsers)
                ConfigureGrid(dgvTeam, "Role", "Role Business Unit", "Team", "Team Business Unit");
            else
                ConfigureGrid(dgvTeam, "Member");

            ClearDetail();
            PopulateList();
        }

        // ------------------------------------------------------------------ Message-bus handoff

        // Set by OnIncomingMessage, consumed by OpenHandoff. It has to survive the trip because
        // the handoff can arrive before this control can act on it: the host delivers the message
        // right after showing the tool, which on a cold launch is before there is a connection to
        // query with, and possibly before anything is loaded to select from.
        private RoleHandoff _pendingHandoff;

        /// <summary>
        /// Required by <see cref="IMessageBusHost"/>. This tool only ever receives - it has no
        /// action that opens another tool - so nothing raises it.
        /// </summary>
#pragma warning disable 67 // "never used" is the point: the interface requires it, we only receive.
        public event EventHandler<MessageBusEventArgs> OnOutgoingMessage;
#pragma warning restore 67

        /// <summary>
        /// Called by XrmToolBox when another tool targets this one. Today that is "Modernized
        /// BU Security Role Assigner" saying "show me the roles on this team/user"; anything else is
        /// ignored, since a tool that cannot act on a message should say nothing rather than fail
        /// in front of the user.
        /// </summary>
        public void OnIncomingMessage(MessageBusEventArgs message)
        {
            // TargetArgument is dynamic: cast to object first, or the call becomes a dynamic one
            // and the `out` argument won't compile.
            if (!RoleHandoff.TryParse((object)message?.TargetArgument, out var handoff)) return;

            _pendingHandoff = handoff;

            // The host calls this from its own message-broker path, so hop onto this control's
            // message loop before touching any of its state.
            if (IsHandleCreated)
                BeginInvoke(new MethodInvoker(OpenHandoff));
            else
                HandleCreated += HandoffOnHandleCreated;
        }

        private void HandoffOnHandleCreated(object sender, EventArgs e)
        {
            HandleCreated -= HandoffOnHandleCreated;
            BeginInvoke(new MethodInvoker(OpenHandoff));
        }

        /// <summary>
        /// Opens whatever the pending handoff points at, if there is one. Called as the message
        /// arrives and after every load, since the relevant list may have to be loaded first or
        /// another load may be running.
        /// </summary>
        private void OpenHandoff()
        {
            var handoff = _pendingHandoff;
            if (handoff == null) return;

            if (!(ModeFor(handoff) is PickerMode mode))
            {
                _pendingHandoff = null;   // a record kind this build can't show
                return;
            }

            // ExecuteMethod opens the host's connection dialog when there is no service yet,
            // then calls back by name, so this method must not get an overload.
            if (Service == null)
            {
                ExecuteMethod(OpenHandoff);
                return;
            }

            if (_session.Job == SessionJob.Load) return;   // comes back here when it ends

            SwitchMode(mode);   // no-op when already in that mode

            if (!_loaded.Contains(mode))
            {
                LoadList();
                return;
            }

            _pendingHandoff = null;

            // Dropping the selection first means the repopulation below doesn't restore the old
            // one - which would cost a round trip loading a record we're about to replace.
            lbUsers.SelectedIndices.Clear();

            // A leftover filter - or "Hide disabled users", which is on by default - can easily be
            // hiding the very row we were asked to open, and a handoff that lands on an empty list
            // looks like the tool did nothing. Each setter repopulates the list, but only if it
            // actually changes the value, so repopulate by hand when neither of them did.
            var wasFiltered = txtUserFilter.Text.Length > 0;
            var wasHidingDisabled = mode == PickerMode.Users && chkHideDisabled.Checked;
            txtUserFilter.Text = "";
            if (mode == PickerMode.Users) chkHideDisabled.Checked = false;
            if (!wasFiltered && !wasHidingDisabled) PopulateList();

            var index = mode == PickerMode.Users
                ? _filteredUsers.FindIndex(u => u.Id == handoff.Id)
                : _filteredTeams.FindIndex(t => t.Id == handoff.Id);

            if (index < 0)
            {
                var noun = mode == PickerMode.Users ? "user" : "team";
                MessageBox.Show(this,
                    $"The {noun} '{handoff.Name}' was not found in this environment.\r\n\r\n" +
                    $"It may have been deleted, or the sending tool may be connected to a different environment.",
                    "Not found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Selecting it is what loads the detail - lbUsers_SelectedIndexChanged does the rest.
            SelectListViewIndex(index);
        }

        private static PickerMode? ModeFor(RoleHandoff handoff) =>
            handoff.Entity == "systemuser" ? PickerMode.Users
            : handoff.Entity == "team" ? PickerMode.Teams
            : (PickerMode?)null;

        // ------------------------------------------------------------------ Load

        /// <summary>Loads the list of the current mode. Passed to ExecuteMethod, so it must not get an overload.</summary>
        private void LoadList()
        {
            if (_mode == PickerMode.Users)
            {
                Run(SessionJob.Load, "Loading users...", service => service.RetrieveUsers(), users =>
                {
                    _allUsers = users;
                    _loaded.Add(PickerMode.Users);
                    PopulateList();
                });
            }
            else
            {
                var ignoreAgentTeams = chkIgnoreAgentTeams.Checked;
                var ignoreAccessTeams = chkIgnoreAccessTeams.Checked;
                Run(SessionJob.Load, "Loading teams...", service => service.RetrieveTeams(ignoreAgentTeams, ignoreAccessTeams), teams =>
                {
                    _allTeams = teams;
                    _loaded.Add(PickerMode.Teams);
                    PopulateList();
                });
            }
        }

        private void LoadAssignments(UserItem user) =>
            Run(SessionJob.Detail, $"Loading roles for {user.Name}...", service => service.GetAssignments(user.Id), PopulateDetail);

        private void LoadTeamDetail(TeamItem team) =>
            Run(SessionJob.Detail, $"Loading roles for {team.Name}...", service => service.GetTeamDetail(team.Id), PopulateTeamDetail);

        /// <summary>
        /// Every read goes through here. <paramref name="show"/> only runs if the connection is still
        /// the same and, for a detail, nothing newer was started.
        /// </summary>
        private void Run<T>(SessionJob job, string message, Func<TeamRoleInspectionService, T> read, Action<T> show)
        {
            if (!_session.MayStart(job))
            {
                // While connecting, the host lets the user click Load twice. The second connection makes
                // the first load worthless, so the second load has to follow.
                if (job == SessionJob.Load) _loadNext = true;
                return;
            }

            // Taken here and not in Work: by the time the worker runs, Service may be another one.
            var service = new TeamRoleInspectionService(Service);

            if (_session.Job == SessionJob.Detail && job == SessionJob.Load) Deselect();
            _session.TryStart(job, out var ticket);
            var mode = _mode;
            if (job == SessionJob.Load) SetLocked(true);

            WorkAsync(new WorkAsyncInfo
            {
                Message = message,
                Work = (worker, args) => args.Result = read(service),
                PostWorkCallBack = args =>
                {
                    if (!_session.IsCurrent(ticket)) return;

                    var switched = !_session.IsValid(ticket);
                    var usable = _session.End(ticket, succeeded: args.Error == null);
                    if (job == SessionJob.Load) SetLocked(false);

                    if (usable)
                    {
                        show((T)args.Result);
                    }
                    else if (!switched)
                    {
                        // Deselecting lets a click on the same row try again.
                        if (job == SessionJob.Detail) Deselect();
                        // Another list failing says nothing about the one the handoff needs.
                        else if (_pendingHandoff != null && ModeFor(_pendingHandoff) == mode) _pendingHandoff = null;
                        MessageBox.Show(this, args.Error.Message, "Load failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    if (job != SessionJob.Load) return;
                    if (_loadNext)
                    {
                        _loadNext = false;
                        LoadList();
                    }
                    else
                    {
                        OpenHandoff();
                    }
                }
            });
        }

        // WorkAsync shows a message but leaves the controls usable.
        private void SetLocked(bool locked)
        {
            toolStrip.Enabled = !locked;
            mainLayout.Enabled = !locked;
        }

        private void Deselect()
        {
            lbUsers.SelectedIndices.Clear();
            ClearDetail();
        }

        // ------------------------------------------------------------------ List / detail population

        private static bool Match(string filter, params string[] fields)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            return fields.Any(f => !string.IsNullOrEmpty(f) &&
                                   f.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void PopulateList()
        {
            if (_mode == PickerMode.Users)
                PopulateUserList();
            else
                PopulateTeamList();
        }

        private void PopulateUserList()
        {
            var filter = txtUserFilter.Text?.Trim();
            var previouslySelected = GetSelectedUser()?.Id;

            _filteredUsers = _allUsers
                .Where(u => Match(filter, u.Name, u.BusinessUnitName))
                .Where(u => !chkHideDisabled.Checked || !u.IsDisabled)
                .ToList();

            lbUsers.BeginUpdate();
            lbUsers.Items.Clear();
            lbUsers.Items.AddRange(_filteredUsers.Select(UserRow).ToArray());
            lbUsers.EndUpdate();

            if (previouslySelected.HasValue)
            {
                var index = _filteredUsers.FindIndex(u => u.Id == previouslySelected.Value);
                if (index >= 0)
                {
                    SelectListViewIndex(index);
                    UpdateStatus();
                    return;
                }
            }

            // The detail may still be of a row that is no longer in the list.
            ClearDetail();
        }

        private void PopulateTeamList()
        {
            var filter = txtUserFilter.Text?.Trim();
            var previouslySelected = GetSelectedTeam()?.Id;

            _filteredTeams = _allTeams
                .Where(t => Match(filter, t.Name, t.BusinessUnitName))
                .ToList();

            lbUsers.BeginUpdate();
            lbUsers.Items.Clear();
            lbUsers.Items.AddRange(_filteredTeams.Select(TeamRow).ToArray());
            lbUsers.EndUpdate();

            if (previouslySelected.HasValue)
            {
                var index = _filteredTeams.FindIndex(t => t.Id == previouslySelected.Value);
                if (index >= 0)
                {
                    SelectListViewIndex(index);
                    UpdateStatus();
                    return;
                }
            }

            // The detail may still be of a row that is no longer in the list.
            ClearDetail();
        }

        private void SelectListViewIndex(int index)
        {
            lbUsers.Items[index].Selected = true;
            lbUsers.Items[index].EnsureVisible();
        }

        private static ListViewItem UserRow(UserItem u)
        {
            var name = u.IsDisabled ? $"{u.Name}  (disabled)" : u.Name;
            return new ListViewItem(new[]
            {
                name,
                u.BusinessUnitName,
                u.DirectCount.ToString(),
                u.TeamCount.ToString()
            });
        }

        private static ListViewItem TeamRow(TeamItem t) =>
            new ListViewItem(new[] { t.Name, t.BusinessUnitName, t.TeamType, t.RoleCount.ToString(), t.MemberCount.ToString() });

        /// <summary>For when no row is selected. A detail still being read would belong to none.</summary>
        private void ClearDetail()
        {
            _session.CancelDetail();
            dgvDirect.Rows.Clear();
            dgvTeam.Rows.Clear();
            var isUsers = _mode == PickerMode.Users;
            cardList.SetRows(new[]
            {
                CardRow.Note(isUsers
                    ? "Select a user to see the roles they hold."
                    : "Select a team to see its roles and members.")
            });

            lblName.Text = isUsers ? "Select a user" : "Select a team";
            lblBusinessUnit.Text = "";
            lblDisabledBadge.Visible = false;
            lblDirectTile.Text = isUsers ? "Direct\n—" : "Roles\n—";
            lblTeamTile.Text = isUsers ? "Team-Derived\n—" : "Members\n—";

            UpdateStatus();
        }

        private void PopulateDetail(UserRoleInspectionResult result)
        {
            dgvDirect.Rows.Clear();
            dgvTeam.Rows.Clear();

            lblName.Text = result.UserName;
            lblBusinessUnit.Text = result.HomeBusinessUnitName;
            lblDisabledBadge.Visible = result.IsDisabled;

            var direct = result.Assignments.Where(a => a.Source == AssignmentSource.Direct).ToList();
            var team = result.Assignments.Where(a => a.Source == AssignmentSource.Team).ToList();

            lblDirectTile.Text = $"Direct\n{direct.Count}";
            lblTeamTile.Text = $"Team-Derived\n{team.Count}";

            foreach (var a in direct)
                dgvDirect.Rows.Add(a.RoleName, a.RoleBusinessUnitName);
            foreach (var a in team)
                dgvTeam.Rows.Add(a.RoleName, a.RoleBusinessUnitName, a.SourceTeamName, a.TeamBusinessUnitName);

            PopulateCards(result, direct, team);

            UpdateStatus();
        }

        private void PopulateTeamDetail(TeamDetailResult result)
        {
            dgvDirect.Rows.Clear();
            dgvTeam.Rows.Clear();

            lblName.Text = result.TeamName;
            lblBusinessUnit.Text = result.BusinessUnitName;
            lblDisabledBadge.Visible = false;

            lblDirectTile.Text = $"Roles\n{result.Roles.Count}";
            lblTeamTile.Text = $"Members\n{result.Members.Count}";

            foreach (var r in result.Roles)
                dgvDirect.Rows.Add(r.RoleName, r.RoleBusinessUnitName);
            foreach (var m in result.Members)
                dgvTeam.Rows.Add(m.IsDisabled ? $"{m.Name}  (disabled)" : m.Name);

            PopulateTeamCards(result);

            UpdateStatus();
        }

        private static void Grid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            var grid = (DataGridView)sender;
            var newColumn = grid.Columns[e.ColumnIndex];
            var oldColumn = grid.SortedColumn;

            var direction = oldColumn == newColumn && grid.SortOrder == SortOrder.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;

            if (oldColumn != null && oldColumn != newColumn)
                oldColumn.HeaderCell.SortGlyphDirection = SortOrder.None;

            grid.Sort(newColumn, direction);
            newColumn.HeaderCell.SortGlyphDirection = direction == ListSortDirection.Ascending
                ? SortOrder.Ascending
                : SortOrder.Descending;
        }

        // Card rows for user mode: a band per source (Direct, then one per team), each carrying
        // its assignment count, and one entry per *role name* with that role's business units as
        // pills. A role scoped to three BUs is one row with three pills, not three rows.
        private void PopulateCards(UserRoleInspectionResult result, List<Assignment> direct, List<Assignment> team)
        {
            var rows = new List<CardRow>();

            rows.Add(CardRow.Section("DIRECT ROLES", "systemuserroles", direct.Count, CardAccent.Own));
            if (direct.Count == 0)
                rows.Add(CardRow.Note("No roles assigned directly to this user."));
            else
                AddRoleEntries(rows, direct.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName);

            var teamGroups = team
                .GroupBy(a => (a.SourceTeamName, a.TeamBusinessUnitName))
                .ToList();

            if (teamGroups.Count == 0)
            {
                rows.Add(CardRow.Section("TEAM-DERIVED ROLES", "teamroles", 0, CardAccent.Derived));
                rows.Add(CardRow.Note("This user is not a member of any team that holds roles."));
            }

            foreach (var teamGroup in teamGroups)
            {
                rows.Add(CardRow.Section(
                    "TEAM · " + teamGroup.Key.SourceTeamName,
                    "BU: " + teamGroup.Key.TeamBusinessUnitName,
                    teamGroup.Count(),
                    CardAccent.Derived));
                AddRoleEntries(rows, teamGroup.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName);
            }

            cardList.SetRows(rows);
        }

        // Team mode gets the same two-band treatment: the team's own roles, then its members.
        // Members carry no business unit of their own here - only a badge when the user is disabled.
        private void PopulateTeamCards(TeamDetailResult result)
        {
            var rows = new List<CardRow>();

            rows.Add(CardRow.Section("TEAM ROLES", "teamroles", result.Roles.Count, CardAccent.Own));
            if (result.Roles.Count == 0)
                rows.Add(CardRow.Note("No roles are associated with this team."));
            else
                AddRoleEntries(rows, result.Roles.Select(r => (r.RoleName, r.RoleBusinessUnitName)), result.BusinessUnitName);

            rows.Add(CardRow.Section("TEAM MEMBERS", "teammembership", result.Members.Count, CardAccent.Derived));
            if (result.Members.Count == 0)
            {
                rows.Add(CardRow.Note("This team has no members."));
            }
            else
            {
                var alternate = false;
                foreach (var member in result.Members)
                {
                    var pills = member.IsDisabled
                        ? new[] { new CardPill("disabled", CardPillStyle.Alert) }
                        : new CardPill[0];
                    var row = CardRow.Entry(member.Name, pills);
                    row.Alternate = alternate;
                    rows.Add(row);
                    alternate = !alternate;
                }
            }

            cardList.SetRows(rows);
        }

        // One entry per distinct role name, its business units merged into pills. The pill for the
        // selected record's own business unit is tinted, so "scoped to my own BU" reads at a glance
        // against the matrix model's cross-BU grants.
        private static void AddRoleEntries(
            List<CardRow> rows,
            IEnumerable<(string RoleName, string BusinessUnitName)> roles,
            string homeBusinessUnit)
        {
            var alternate = false;
            foreach (var group in roles.GroupBy(r => r.RoleName, StringComparer.OrdinalIgnoreCase))
            {
                var pills = group
                    .Select(r => r.BusinessUnitName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(bu => bu, StringComparer.OrdinalIgnoreCase)
                    .Select(bu => new CardPill(
                        bu,
                        string.Equals(bu, homeBusinessUnit, StringComparison.OrdinalIgnoreCase)
                            ? CardPillStyle.Home
                            : CardPillStyle.Neutral))
                    .ToList();

                var row = CardRow.Entry(group.Key, pills);
                row.Alternate = alternate;
                rows.Add(row);
                alternate = !alternate;
            }
        }

        private void UpdateStatus()
        {
            if (_mode == PickerMode.Users)
            {
                lblStatus.Text = $"Users: {lbUsers.Items.Count} shown ({_allUsers.Count} total)   |   " +
                                 $"Direct: {dgvDirect.Rows.Count}   Team-Derived: {dgvTeam.Rows.Count}";
            }
            else
            {
                lblStatus.Text = $"Teams: {lbUsers.Items.Count} shown ({_allTeams.Count} total)   |   " +
                                 $"Roles: {dgvDirect.Rows.Count}   Members: {dgvTeam.Rows.Count}";
            }
        }

        private int SelectedListViewIndex => lbUsers.SelectedIndices.Count > 0 ? lbUsers.SelectedIndices[0] : -1;

        private UserItem GetSelectedUser() =>
            _mode == PickerMode.Users && SelectedListViewIndex >= 0 && SelectedListViewIndex < _filteredUsers.Count
                ? _filteredUsers[SelectedListViewIndex]
                : null;

        private TeamItem GetSelectedTeam() =>
            _mode == PickerMode.Teams && SelectedListViewIndex >= 0 && SelectedListViewIndex < _filteredTeams.Count
                ? _filteredTeams[SelectedListViewIndex]
                : null;
    }
}
