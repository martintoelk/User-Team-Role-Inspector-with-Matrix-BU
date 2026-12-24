using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using AddonLook;
using McTools.Xrm.Connection;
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
        private enum PickerMode { Users, Teams, Roles }
        private PickerMode _mode = PickerMode.Users;

        // Full, unfiltered caches. lbUsers is populated from whichever one matches _mode (with the
        // text filter, and for Users, the hide-disabled checkbox, applied).
        private List<UserItem> _allUsers = new List<UserItem>();
        private List<TeamItem> _allTeams = new List<TeamItem>();
        private List<RoleItem> _allRoles = new List<RoleItem>();
        // In the order of the tree. Read again with every list.
        private List<BusinessUnitItem> _businessUnits = new List<BusinessUnitItem>();
        // Why there are none. The roles are there without them.
        private string _businessUnitsError;

        // Parallel to lbUsers.Items for the active mode: which item each visible row maps to.
        private List<UserItem> _filteredUsers = new List<UserItem>();
        private List<TeamItem> _filteredTeams = new List<TeamItem>();
        private List<RoleItem> _filteredRoles = new List<RoleItem>();

        // Which lists have been read from the current connection. Not the same as "has rows".
        private readonly HashSet<PickerMode> _loaded = new HashSet<PickerMode>();

        // Which connection the lists belong to and what is running. Only touched on the UI thread.
        private readonly ToolSession _session = new ToolSession();

        // A load was asked for while another one was running.
        private bool _loadNext;

        // The new connection's name after a switch, until something was loaded from it.
        private string _changedTo;

        /// <summary>What the line below the toolbar says.</summary>
        private readonly Notice _notice;

        // The line says why a detail could not be read, which is over with the next one.
        private bool _saysDetailError;

        public UserTeamRoleInspectorControl()
        {
            InitializeComponent();
            _notice = new Notice(lineResult, btnShowResult);
            ShowView(tsbCards);
            ConfigureMode();
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            ClearDetail();
            ConnectionUpdated += OnConnectionSwitched;
            // The connection outlives this tool and would keep it in memory.
            Disposed += (s, e) => { if (_watched != null) _watched.OnImpersonate -= OnImpersonate; };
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

            if (_watched != null) _watched.OnImpersonate -= OnImpersonate;
            _watched = ConnectionDetail;
            if (_watched != null) _watched.OnImpersonate += OnImpersonate;

            if (_connected) _changedTo = EnvironmentName;
            _connected = true;
            Reset();
        }

        private ConnectionDetail _watched;

        /// <summary>
        /// Everything on screen is what the previous user may read, and a read that is running would mix both.
        /// The host only raises this event, and the connection stays the same object.
        /// </summary>
        private void OnImpersonate(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(() => OnImpersonate(sender, e)));
                return;
            }
            _changedTo = EnvironmentName;
            Reset();
        }

        private void Reset()
        {
            _session.ConnectionSwitched();
            _stop.Cancel();
            exportMenu.Close();
            _notice.Clear();
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            _loaded.Clear();
            _allUsers = new List<UserItem>();
            _allTeams = new List<TeamItem>();
            _allRoles = new List<RoleItem>();
            _businessUnits = new List<BusinessUnitItem>();
            PopulateList();
        }

        private bool _connected;

        /// <summary>Also says as whom, because that decides what can be read.</summary>
        private string EnvironmentName =>
            (string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "(no name)" : ConnectionDetail.ConnectionName)
            + (string.IsNullOrEmpty(ConnectionDetail?.ImpersonatedUserName) ? "" : $" as {ConnectionDetail.ImpersonatedUserName}");

        // F5 as in a browser. The host has no use for it.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.F5) return base.ProcessCmdKey(ref msg, keyData);
            if (toolStrip.Enabled) tsbLoad.PerformClick();
            return true;
        }

        // ------------------------------------------------------------------ UI events

        private void tsbLoad_Click(object sender, EventArgs e)
        {
            // A handoff whose connection dialog was cancelled would still wait, and open its record instead.
            _pendingHandoff = null;
            ExecuteMethod(LoadList);
        }

        // The bar is at the bottom of the window, so the menu opens upwards.
        private void btnExport_Click(object sender, EventArgs e) =>
            exportMenu.Show(btnExport, Point.Empty, ToolStripDropDownDirection.AboveRight);

        private void ExportUsers_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportUsers);

        private void ExportTeams_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportTeams);

        private void ExportBusinessUnits_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportBusinessUnits);

        private void ExportDrawio_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportDrawio);

        private void ExportMermaid_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportMermaid);

        private void txtUserFilter_TextChanged(object sender, EventArgs e) => PopulateList();

        private void chkHideDisabled_CheckedChanged(object sender, EventArgs e) => PopulateList();

        private void chkHideUnused_CheckedChanged(object sender, EventArgs e) => PopulateList();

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
            _notice.EndHint();
            if (_mode == PickerMode.Users)
            {
                var selected = GetSelectedUser();
                if (selected == null) { ClearDetail(); return; }
                LoadAssignments(selected);
            }
            else if (_mode == PickerMode.Teams)
            {
                var selected = GetSelectedTeam();
                if (selected == null) { ClearDetail(); return; }
                LoadTeamDetail(selected);
            }
            else
            {
                var selected = GetSelectedRole();
                if (selected == null) { ClearDetail(); return; }
                LoadRoleDetail(selected);
            }
        }

        private void tsbUsers_Click(object sender, EventArgs e) => OpenList(PickerMode.Users);

        private void tsbTeams_Click(object sender, EventArgs e) => OpenList(PickerMode.Teams);

        private void tsbRoles_Click(object sender, EventArgs e) => OpenList(PickerMode.Roles);

        /// <summary>
        /// Reads a list the first time it is opened. Not before anything was loaded from this connection:
        /// then the user hasn't said yet that this is the environment they want.
        /// </summary>
        private void OpenList(PickerMode mode)
        {
            if (_mode == mode) return;
            SwitchMode(mode);
            if (_session.Phase == SessionPhase.Ready && !_loaded.Contains(mode)) LoadList();
        }

        // Switching the view shows what is already there; it never re-queries Dataverse.
        private void tsbCards_Click(object sender, EventArgs e) => ShowView(tsbCards);

        private void tsbGrid_Click(object sender, EventArgs e) => ShowView(tsbGrid);

        private void tsbHierarchy_Click(object sender, EventArgs e) => ShowView(tsbHierarchy);

        private void ShowView(ToolStripButton view)
        {
            foreach (var tab in new[] { tsbCards, tsbGrid, tsbHierarchy })
            {
                tab.Checked = tab == view;
                Look.Tab(tab, tab.AccessibleName ?? tab.Text, "");
            }
            cardList.Visible = view == tsbCards;
            gridsSplit.Visible = view == tsbGrid;
            hierarchyList.Visible = view == tsbHierarchy;
        }

        // ------------------------------------------------------------------ Mode switch

        private void SwitchMode(PickerMode mode)
        {
            if (_mode == mode) return;
            _mode = mode;
            ConfigureMode();

            // Every mode has sections the cards can band up, so the toggle stays available. The business
            // units are the same for all, so the hierarchy may stay.
            if (!tsbHierarchy.Checked) ShowView(tsbCards);

            ClearDetail();
            PopulateList();
        }

        /// <summary>What to show for the current mode.</summary>
        private T ByMode<T>(T users, T teams, T roles) =>
            _mode == PickerMode.Users ? users : _mode == PickerMode.Teams ? teams : roles;

        private void ConfigureMode()
        {
            tsbUsers.Checked = _mode == PickerMode.Users;
            tsbTeams.Checked = _mode == PickerMode.Teams;
            tsbRoles.Checked = _mode == PickerMode.Roles;

            tshHideDisabled.Visible = _mode == PickerMode.Users;
            tshIgnoreAgentTeams.Visible = tshIgnoreAccessTeams.Visible = _mode == PickerMode.Teams;
            tshHideUnused.Visible = _mode == PickerMode.Roles;

            txtUserFilter.AccessibleName = "Search " + ByMode("users", "teams", "roles");
            lbUsers.AccessibleName = ByMode("Users", "Teams", "Roles");
            dgvDirect.AccessibleName = DirectTitle;
            dgvTeam.AccessibleName = TeamTitle;

            switch (_mode)
            {
                case PickerMode.Users:
                    ConfigureListView(("Full Name", 0, false), ("Business Unit", 0, false), ("Direct", 60, true), ("Through Teams", 110, true));
                    SetColumns(dgvDirect, "Role", "Role Business Unit");
                    SetColumns(dgvTeam, "Role", "Role Business Unit", "Team", "Team Business Unit");
                    break;
                case PickerMode.Teams:
                    ConfigureListView(("Team Name", 0, false), ("Business Unit", 0, false), ("Team Type", 105, false), ("Roles", 55, true), ("Members", 75, true));
                    SetColumns(dgvDirect, "Role", "Role Business Unit");
                    SetColumns(dgvTeam, "Member");
                    break;
                default:
                    ConfigureListView(("Role", 0, false), ("Business Unit", 0, false), ("Direct Users", 95, true), ("Teams", 60, true));
                    SetColumns(dgvDirect, "User", "User Business Unit", "Assigned");
                    SetColumns(dgvTeam, "Team", "Team Business Unit", "Team Type", "Members");
                    break;
            }
        }

        private string DirectTitle => ByMode("Direct roles", "Roles of the team", "Users with this role");

        private string TeamTitle => ByMode("Roles through teams", "Members", "Teams with this role");

        // ------------------------------------------------------------------ Message-bus handoff

        // Set by OnIncomingMessage, consumed by OpenHandoff. It has to survive the trip because
        // the handoff can arrive before this control can act on it: the host delivers the message
        // right after showing the tool, which on a cold launch is before there is a connection to
        // query with, and possibly before anything is loaded to select from.
        private RoleHandoff _pendingHandoff;

        /// <summary>Asks the host to open another tool with a message. The host listens to every tool it shows.</summary>
        public event EventHandler<MessageBusEventArgs> OnOutgoingMessage;

        /// <summary>The Role Assigner's name in its export metadata, which is how the host finds it.</summary>
        private const string AssignerPluginName = "Modernized BU Security Role Assigner";

        /// <summary>Its name up to version 1.0.19, which ignores what this tool sends.</summary>
        private const string OldAssignerPluginName = "BU Matrix Security Role Assigner";

        /// <summary>The roles on screen that somebody else can get. Null without any, so also after a switch.</summary>
        private RoleHandoff _giveable;

        private void SetGiveable(string entity, Guid id, string name, IEnumerable<Guid> roleIds)
        {
            var ids = roleIds.Distinct().ToList();
            _giveable = ids.Count == 0 ? null : new RoleHandoff { Entity = entity, Id = id, Name = name, RoleIds = ids };
            btnGiveRoles.IsReady = _giveable != null;
            // A user can also have roles through teams, which are not given on.
            var kind = entity == "systemuser" ? "direct role" : "role";
            btnGiveRoles.Text = ids.Count == 0 ? "&Give roles to others"
                : ids.Count == 1 ? $"&Give the {kind} to others"
                : $"&Give the {ids.Count:N0} {kind}s to others";
            bar.Arrange();
        }

        /// <summary>
        /// Opens the Role Assigner with these roles checked. Who gets them, and the confirmation, stay with the
        /// user there. This tool still only reads.
        /// </summary>
        private void btnGiveRoles_Click(object sender, EventArgs e)
        {
            if (_giveable == null)
            {
                _notice.Hint(_mode == PickerMode.Roles ? "Click Users or Teams and select who has the roles that you want to give to others."
                    : SelectedListViewIndex < 0 ? $"Select the {Noun} whose roles you want to give to others."
                    : _session.Job == SessionJob.Detail ? "Wait until the roles have been read."
                    : _mode == PickerMode.Users ? $"{lblName.Text} has no direct roles. Roles through a team belong to the team, so select it under Teams."
                    : $"{lblName.Text} has no roles.");
                return;
            }
            if (OtherTool.InstalledName(AssignerPluginName, OldAssignerPluginName) == OldAssignerPluginName)
            {
                _notice.Say(Tone.Warning, $"The installed Role Assigner is too old to take roles over. Update it in the Tool Library. It is then called \"{AssignerPluginName}\".");
                return;
            }
            if (OnOutgoingMessage == null)
            {
                _notice.Say(Tone.Warning, "This copy of XrmToolBox did not connect the tool-to-tool message bus, so the Role Assigner can't be opened from here. Open it from the tool list instead.");
                return;
            }
            // If it isn't installed, the host says so.
            OnOutgoingMessage(this, new MessageBusEventArgs(AssignerPluginName) { TargetArgument = _giveable.ToPayload() });
        }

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

            if (_session.Job == SessionJob.Load || _session.Job == SessionJob.Read) return;   // comes back here when it ends

            SwitchMode(mode);   // no-op when already in that mode

            if (!_loaded.Contains(mode))
            {
                LoadList();
                return;
            }

            _pendingHandoff = null;
            _notice.Clear();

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
                _notice.Say(Tone.Warning, $"The {noun} '{handoff.Name}' was not found in this environment. It may have been deleted, " +
                    "or the sending tool may be connected to a different environment.");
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
                Run(SessionJob.Load, "users", service => (service.RetrieveUsers(), ReadBusinessUnits(service)), read =>
                {
                    (_allUsers, (_businessUnits, _businessUnitsError)) = read;
                    _loaded.Add(PickerMode.Users);
                    _changedTo = null;
                    PopulateList();
                });
            }
            else if (_mode == PickerMode.Teams)
            {
                var ignoreAgentTeams = chkIgnoreAgentTeams.Checked;
                var ignoreAccessTeams = chkIgnoreAccessTeams.Checked;
                Run(SessionJob.Load, "teams", service => (service.RetrieveTeams(ignoreAgentTeams, ignoreAccessTeams), ReadBusinessUnits(service)), read =>
                {
                    (_allTeams, (_businessUnits, _businessUnitsError)) = read;
                    _loaded.Add(PickerMode.Teams);
                    _changedTo = null;
                    PopulateList();
                });
            }
            else
            {
                Run(SessionJob.Load, "roles", service => (service.RetrieveRoles(), ReadBusinessUnits(service)), read =>
                {
                    (_allRoles, (_businessUnits, _businessUnitsError)) = read;
                    _loaded.Add(PickerMode.Roles);
                    _changedTo = null;
                    PopulateList();
                });
            }
        }

        // The lists don't need the business units, so they must not fail with them.
        private static (List<BusinessUnitItem>, string) ReadBusinessUnits(TeamRoleInspectionService service)
        {
            try
            {
                return (service.RetrieveBusinessUnits(), null);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                return (new List<BusinessUnitItem>(), "The business units could not be read: " + e.Message);
            }
        }

        private void LoadAssignments(UserItem user)
        {
            if (!_session.MayStart(SessionJob.Detail)) return;
            ShowHeader(user.Name, user.BusinessUnitName, user.IsDisabled, "Reading roles...");
            Run(SessionJob.Detail, $"roles of {user.Name}", service => service.GetAssignments(user.Id), PopulateDetail);
        }

        private void LoadTeamDetail(TeamItem team)
        {
            if (!_session.MayStart(SessionJob.Detail)) return;
            ShowHeader(team.Name, team.BusinessUnitName, false, "Reading roles and members...");
            Run(SessionJob.Detail, $"roles of {team.Name}", service => service.GetTeamDetail(team.Id), PopulateTeamDetail);
        }

        private void LoadRoleDetail(RoleItem role)
        {
            if (!_session.MayStart(SessionJob.Detail)) return;
            ShowHeader(role.Name, role.BusinessUnitName, false, "Reading users and teams...");
            Run(SessionJob.Detail, $"users and teams with {role.Name}", service => service.GetRoleDetail(role.Id), PopulateRoleDetail);
        }

        // Each reads everything again, because the lists can be old and don't hold the roles. Passed to
        // ExecuteMethod, so none may get an overload.

        private void ExportUsers() => Export("Roles of all users", service => service.ExportUsers(),
            table => $"{table.RecordCount:N0} users with {table.AssignmentCount:N0} role assignments",
            " Members of Microsoft Entra group teams only appear once they have used this environment.");

        private void ExportTeams() => Export("Roles of all teams", service => service.ExportTeams(),
            table => $"{table.RecordCount:N0} teams with {table.AssignmentCount:N0} role assignments");

        private void ExportBusinessUnits() => Export("Business unit hierarchy", service => service.ExportBusinessUnits(),
            table => $"{table.RecordCount:N0} business units");

        private void ExportDrawio() => ExportDiagram("drawio", diagram => diagram.ToDrawio(),
            _ => " Open it with diagrams.net or draw.io Desktop.");

        private void ExportMermaid() => ExportDiagram("mmd", diagram => diagram.ToMermaid(),
            text => BusinessUnitDiagram.IsTooBigForMermaid(text)
                ? " It is too big for the usual limits of Mermaid, so many viewers will refuse it. Take draw.io instead."
                : " Paste the text into any page that shows Mermaid.");

        private void ExportDiagram(string extension, Func<BusinessUnitDiagram, string> draw, Func<string, string> note)
        {
            var environment = EnvironmentName;
            Run(SessionJob.Read, "business unit hierarchy", service => service.ExportBusinessUnits(), table =>
            {
                var text = draw(new BusinessUnitDiagram(table));
                Save(text, new UTF8Encoding(false), ExportTable.FileName("Business unit hierarchy", environment, DateTime.Now, extension),
                    $"{table.RecordCount:N0} business units", note(text));
            });
        }

        private void Export(string name, Func<TeamRoleInspectionService, ExportTable> read, Func<ExportTable, string> count, string note = "")
        {
            var environment = EnvironmentName;
            // With the mark at the start, because Excel takes the file for ANSI without it.
            Run(SessionJob.Read, char.ToLowerInvariant(name[0]) + name.Substring(1), read, table => Save(
                table.ToCsv(CultureInfo.CurrentCulture.TextInfo.ListSeparator), new UTF8Encoding(true),
                ExportTable.FileName(name, environment, DateTime.Now),
                count(table), note));
        }

        private void Save(string content, Encoding encoding, string fileName, string saved, string note)
        {
            var path = AskWhereToSave(this, fileName);
            while (path != null)
            {
                try
                {
                    File.WriteAllText(path, content, encoding);
                    if (!IsDisposed) _notice.Say(Tone.Done, $"{saved} saved to {path}. Only what you may read is in the file.{note}");
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (IsDisposed) return;
                    // Usually the last export, still open in Excel.
                    if (MessageBox.Show(this, $"The file could not be saved.\r\n\r\n{e.Message}", "Export failed",
                            MessageBoxButtons.RetryCancel, MessageBoxIcon.Error) != DialogResult.Retry) return;
                    path = AskWhereToSave(this, Path.GetFileName(path));
                }
            }
        }

        /// <summary>The chosen path, or null if the user cancels. A field, because a test rig can't answer a file dialog.</summary>
        private Func<IWin32Window, string, string> AskWhereToSave = (owner, fileName) =>
        {
            var extension = Path.GetExtension(fileName).TrimStart('.');
            using (var dialog = new SaveFileDialog { FileName = fileName, Filter = $"{FileType(extension)} (*.{extension})|*.{extension}", DefaultExt = extension })
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
        };

        private static string FileType(string extension) =>
            extension == "drawio" ? "draw.io diagram" : extension == "mmd" ? "Mermaid text" : "CSV file";

        private CancellationTokenSource _stop = new CancellationTokenSource();

        /// <summary>
        /// Every read goes through here. <paramref name="show"/> only runs if the connection is still
        /// the same and, for a detail, nothing newer was started. <paramref name="what"/> is what is
        /// read, for the messages.
        /// </summary>
        private void Run<T>(SessionJob job, string what, Func<TeamRoleInspectionService, T> read, Action<T> show)
        {
            if (!_session.MayStart(job))
            {
                // While connecting, the host lets the user click Load twice. The second connection makes
                // the first load worthless, so the second load has to follow.
                if (job == SessionJob.Load) _loadNext = true;
                return;
            }

            // Taken here and not in Work: by the time the worker runs, Service may be another one.
            // A switch makes the read worthless, and it would keep the tool locked until its last page.
            // Only a detail can still be running here, and nobody waits for that one any more.
            _stop.Cancel();
            _stop = new CancellationTokenSource();
            var service = new TeamRoleInspectionService(Service, _stop.Token);

            // The others lock the screen, and drop a detail that is still being read.
            var locks = job != SessionJob.Detail;
            if (_session.Job == SessionJob.Detail && locks) Deselect();
            _session.TryStart(job, out var ticket);
            if (locks || _saysDetailError) _notice.Clear();
            _saysDetailError = false;
            var mode = _mode;
            var environment = string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "" : " from " + ConnectionDetail.ConnectionName;
            if (locks) SetLocked(true);

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Loading {what}{environment}...",
                Work = (worker, args) => args.Result = read(service),
                PostWorkCallBack = args =>
                {
                    if (IsDisposed || !_session.IsCurrent(ticket)) return;

                    var switched = !_session.IsValid(ticket);
                    var usable = _session.End(ticket, succeeded: args.Error == null);
                    if (locks) SetLocked(false);

                    if (usable)
                    {
                        try
                        {
                            show((T)args.Result);
                        }
                        catch (Exception e)
                        {
                            // What follows has to run in any case: another load or a handoff may be waiting.
                            _notice.Say(Tone.Error, $"The {what} could not be {(job == SessionJob.Read ? "saved" : "shown")}. {e.Message}");
                        }
                    }
                    else if (!switched)
                    {
                        // Deselecting lets a click on the same row try again.
                        if (job == SessionJob.Detail)
                        {
                            var name = lblName.Text;
                            Deselect();
                            ShowNote($"The {what} could not be read. Select the row again to retry.");
                            Say("Could not read " + name);
                            _saysDetailError = true;
                        }
                        // Another list failing says nothing about the one the handoff needs.
                        else if (job == SessionJob.Load && _pendingHandoff != null && ModeFor(_pendingHandoff) == mode) _pendingHandoff = null;
                        _notice.Say(Tone.Error, $"The {what} could not be loaded{environment}. {args.Error.Message}");
                    }
                    else if (job == SessionJob.Read)
                    {
                        _notice.Say(Tone.Warning, "The connection or the user was switched while the export was being read, so nothing was saved.");
                    }

                    if (!locks) return;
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
            if (locked) _focused = ActiveControl;
            toolStrip.Enabled = !locked;
            mainLayout.Enabled = !locked;
            bar.Enabled = !locked;
            // Disabling the panel took the focus from the list or button that had it. Another tool keeps it.
            if (!locked && _focused?.CanFocus == true && FindForm()?.ContainsFocus == true) _focused.Focus();
            UpdateStatus();
        }

        private Control _focused;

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
            // Before the list it points into is replaced.
            var selected = GetSelectedUser()?.Id ?? GetSelectedTeam()?.Id ?? GetSelectedRole()?.Id;
            switch (_mode)
            {
                case PickerMode.Users:
                    _filteredUsers = _allUsers
                        .Where(u => Match(Filter, u.Name, u.BusinessUnitName))
                        .Where(u => !chkHideDisabled.Checked || !u.IsDisabled)
                        .ToList();
                    ShowRows(_filteredUsers.Select(UserRow), _filteredUsers.FindIndex(u => u.Id == selected));
                    break;
                case PickerMode.Teams:
                    _filteredTeams = _allTeams.Where(t => Match(Filter, t.Name, t.BusinessUnitName)).ToList();
                    ShowRows(_filteredTeams.Select(TeamRow), _filteredTeams.FindIndex(t => t.Id == selected));
                    break;
                default:
                    _filteredRoles = _allRoles
                        .Where(r => Match(Filter, r.Name, r.BusinessUnitName))
                        .Where(r => !chkHideUnused.Checked || r.UserCount + r.TeamCount > 0)
                        .ToList();
                    ShowRows(_filteredRoles.Select(RoleRow), _filteredRoles.FindIndex(r => r.Id == selected));
                    break;
            }
        }

        private string Filter => txtUserFilter.Text?.Trim();

        private void ShowRows(IEnumerable<ListViewItem> rows, int selected)
        {
            lbUsers.BeginUpdate();
            lbUsers.Items.Clear();
            lbUsers.Items.AddRange(rows.ToArray());
            lbUsers.EndUpdate();

            if (selected >= 0)
            {
                SelectListViewIndex(selected);
                UpdateStatus();
            }
            else
            {
                // The detail may still be of a row that is no longer in the list.
                ClearDetail();
            }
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
            }) { ToolTipText = $"{name}\r\n{u.BusinessUnitName}" };
        }

        private static ListViewItem TeamRow(TeamItem t) =>
            new ListViewItem(new[] { t.Name, t.BusinessUnitName, t.TeamType, t.RoleCount.ToString(), t.MemberCount.ToString() })
            {
                ToolTipText = $"{t.Name}\r\n{t.BusinessUnitName}\r\n{t.TeamType}"
            };

        private static ListViewItem RoleRow(RoleItem r) =>
            new ListViewItem(new[] { r.Name, r.BusinessUnitName, r.UserCount.ToString(), r.TeamCount.ToString() })
            {
                ToolTipText = $"{r.Name}\r\n{r.BusinessUnitName}"
            };

        /// <summary>For when no row is selected. A detail still being read would belong to none.</summary>
        private void ClearDetail()
        {
            _session.CancelDetail();
            var isLoaded = _loaded.Contains(_mode);
            ShowHeader(null, "", false, isLoaded
                ? ByMode("Select a user to see its roles.", "Select a team to see its roles.", "Select a role to see who has it.")
                : WhyEmpty());
            Say(isLoaded ? $"Select a {Noun} on the left" : "Nothing loaded");
            UpdateStatus();
        }

        /// <summary>
        /// The header without counts and without rows, as long as there is nothing read to count. A zero
        /// would say that somebody has no roles. Without a name there is no header.
        /// </summary>
        private void ShowHeader(string name, string businessUnit, bool isDisabled, string note)
        {
            dgvDirect.Rows.Clear();
            dgvTeam.Rows.Clear();
            ShowNote(note);
            cardList.AccessibleName = name ?? "Roles";
            hierarchyList.AccessibleName = name == null ? "Business units" : "Business units, " + name;

            lblName.Text = name ?? "";
            lblFacts.Text = string.IsNullOrEmpty(businessUnit) ? "" : $"Business unit {businessUnit}.";
            lblDisabledBadge.Visible = isDisabled;
            detailHead.Visible = name != null;
            ArrangeHead();
            lblDirectHeader.Text = DirectTitle;
            lblTeamHeader.Text = TeamTitle;
            SetGiveable(null, Guid.Empty, null, new Guid[0]);
            Say(note);
        }

        /// <summary>Instead of rows, in the cards and in the grid. The hierarchy is there without a selection too.</summary>
        private void ShowNote(string note)
        {
            hierarchyList.SetRows(new[] { CardRow.Note(note) }.Concat(!_loaded.Contains(_mode) ? new List<CardRow>()
                : _businessUnitsError != null ? new List<CardRow> { CardRow.Note(_businessUnitsError) }
                : CardRows.Hierarchy(_businessUnits)));
            cardList.SetRows(new[] { CardRow.Note(note) });
            lblGridNote.Text = note;
            lblGridNote.Visible = note.Length > 0;
            dgvDirect.AccessibleDescription = note;
        }

        /// <summary>How many there are, now that it is known.</summary>
        private void ShowCounts(string headline, string facts, int own, int derived)
        {
            lblFacts.Text = $"{lblFacts.Text} {facts}".TrimStart();
            ArrangeHead();
            lblDirectHeader.Text = $"{DirectTitle}  {own:N0}";
            lblTeamHeader.Text = $"{TeamTitle}  {derived:N0}";
            Say(headline);
        }

        /// <summary>What the action bar says is on screen.</summary>
        private void Say(string headline)
        {
            var name = ConnectionDetail == null ? "" : ConnectionDetail.ConnectionName + ". ";
            // Never red: nothing in Production can be changed here.
            bar.Say(headline, $"{name}This tool only reads.", isProduction: false);
        }

        private void PopulateDetail(UserRoleInspectionResult result)
        {
            ShowHeader(result.UserName, result.HomeBusinessUnitName, result.IsDisabled, "");

            var direct = result.Assignments.Where(a => a.Source == AssignmentSource.Direct).ToList();
            var team = result.Assignments.Where(a => a.Source == AssignmentSource.Team).ToList();

            foreach (var a in direct)
                dgvDirect.Rows.Add(a.RoleName, Unit(a.RoleBusinessUnitName, a.RoleBusinessUnitId, result.HomeBusinessUnitId));
            foreach (var a in team)
                dgvTeam.Rows.Add(a.RoleName, Unit(a.RoleBusinessUnitName, a.RoleBusinessUnitId, result.HomeBusinessUnitId), a.SourceTeamName, a.TeamBusinessUnitName);
            ShowCounts($"{CountOf(direct.Count + team.Count, "role")} of {result.UserName}",
                $"{CountOf(direct.Count, "direct role")}, {team.Count:N0} through teams.", direct.Count, team.Count);

            cardList.SetRows(CardRows.ForUser(result));
            ShowHierarchy(CardRows.HierarchyForUser(_businessUnits, result), result.HomeBusinessUnitId);
            // Those through teams come with the team, so they are not given on.
            SetGiveable("systemuser", result.UserId, result.UserName, direct.Select(a => a.RoleId));
        }

        private void PopulateTeamDetail(TeamDetailResult result)
        {
            ShowHeader(result.TeamName, result.BusinessUnitName, false, "");
            string roles = CountOf(result.Roles.Count, "role"), members = CountOf(result.Members.Count, "member");
            foreach (var r in result.Roles)
                dgvDirect.Rows.Add(r.RoleName, Unit(r.RoleBusinessUnitName, r.RoleBusinessUnitId, result.BusinessUnitId));
            foreach (var m in result.Members)
                dgvTeam.Rows.Add(m.IsDisabled ? $"{m.Name}  (disabled)" : m.Name);
            ShowCounts($"{roles} and {members} of {result.TeamName}", $"{roles}, {members}.", result.Roles.Count, result.Members.Count);

            cardList.SetRows(CardRows.ForTeam(result));
            ShowHierarchy(CardRows.HierarchyForTeam(_businessUnits, result), result.BusinessUnitId);
            SetGiveable("team", result.TeamId, result.TeamName, result.Roles.Select(r => r.RoleId));
        }

        private void PopulateRoleDetail(RoleDetailResult result)
        {
            ShowHeader(result.RoleName, result.BusinessUnitName, false, "");
            // One row per way to have the role, so that nobody through two teams looks like an error.
            dgvDirect.Rows.AddRange(result.Users.Select(u => UserCells(u, "Direct"))
                .Concat(result.Teams.SelectMany(t => t.Members.Select(m => UserCells(m, "Through team " + t.Name)))).ToArray());
            foreach (var t in result.Teams)
                dgvTeam.Rows.Add(t.Name, t.BusinessUnitName, t.TeamType, t.Members.Count);
            ShowCounts($"{CountOf(result.AllUsers().Count, "user")} and {CountOf(result.Teams.Count, "team")} with {result.RoleName}",
                $"{CardRows.Holders(result)} {CardRows.OtherCopies(_allRoles, result.RoleId)}".TrimEnd(), result.Users.Count + result.Teams.Sum(t => t.Members.Count), result.Teams.Count);

            cardList.SetRows(CardRows.ForRole(result));
            ShowHierarchy(CardRows.HierarchyForRole(_businessUnits, result), result.BusinessUnitId);

            DataGridViewRow UserCells(TeamMemberItem user, string assigned)
            {
                var row = new DataGridViewRow();
                row.CreateCells(dgvDirect, user.IsDisabled ? $"{user.Name}  (disabled)" : user.Name, user.BusinessUnitName, assigned);
                return row;
            }
        }

        /// <summary>Scrolled to the record's own business unit. The tree ends the rows, a note can come before it.</summary>
        private void ShowHierarchy(List<CardRow> rows, Guid homeId)
        {
            if (_businessUnitsError != null)
            {
                hierarchyList.SetRows(new[] { CardRow.Note(_businessUnitsError) });
                return;
            }
            var home = _businessUnits.FindIndex(u => u.Id == homeId);
            hierarchyList.SetRows(rows, home < 0 ? -1 : rows.Count - _businessUnits.Count + home);
        }

        /// <summary>Marks the record's own business unit in words, like the cards.</summary>
        private static string Unit(string name, Guid id, Guid ownId) => id == ownId ? name + " (own)" : name;

        private static string CountOf(int count, string noun) => CardRows.Count(count, noun, noun + "s");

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

        /// <summary>
        /// Says how many rows are shown, or why there are none. The same sentence stands in the empty list.
        /// The numbers of the selected record are only in its header and the bar, and only once they were read.
        /// </summary>
        private void UpdateStatus()
        {
            var total = ByMode(_allUsers.Count, _allTeams.Count, _allRoles.Count);
            var empty = lbUsers.Items.Count > 0 || _session.Job == SessionJob.Load ? "" : WhyEmpty();

            btnExport.Enabled = btnGiveRoles.Enabled = _session.Phase == SessionPhase.Ready;
            lblEmpty.Text = empty;
            lblEmpty.Visible = empty.Length > 0;
            lbUsers.AccessibleDescription = empty;
            var count = !_loaded.Contains(_mode) ? ""
                : lbUsers.Items.Count == total ? $"{total:N0}" : $"{lbUsers.Items.Count:N0} of {total:N0}";
            Look.Tab(tsbUsers, "Users", count);
            Look.Tab(tsbTeams, "Teams", count);
            Look.Tab(tsbRoles, "Roles", count);
        }

        private string WhyEmpty()
        {
            var isUsers = _mode == PickerMode.Users;
            if (!_loaded.Contains(_mode))
                return (_changedTo == null ? "" : $"The connection changed to {_changedTo}. ") + $"Click Load / Refresh to read the roles.";
            if (isUsers && chkHideDisabled.Checked && !string.IsNullOrWhiteSpace(txtUserFilter.Text) &&
                _allUsers.Any(u => Match(txtUserFilter.Text.Trim(), u.Name, u.BusinessUnitName)))
                return "Only disabled users match the search, and disabled users are hidden.";
            if (_mode == PickerMode.Roles && chkHideUnused.Checked && _allRoles.Any(r => Match(Filter, r.Name, r.BusinessUnitName)))
                return $"Only roles that nobody has {(string.IsNullOrEmpty(Filter) ? "are here" : "match the search")}, and those are hidden.";
            if (!string.IsNullOrWhiteSpace(txtUserFilter.Text))
                return $"No {Noun} matches the search.";
            if (isUsers && _allUsers.Count > 0)
                return "All users are disabled, and disabled users are hidden.";
            return ByMode("No users found.", "No teams found. Some kinds of teams are ignored, see the checkboxes in the toolbar.", "No roles found.");
        }

        private string Noun => ByMode("user", "team", "role");

        private int SelectedListViewIndex => lbUsers.SelectedIndices.Count > 0 ? lbUsers.SelectedIndices[0] : -1;

        private UserItem GetSelectedUser() =>
            _mode == PickerMode.Users && SelectedListViewIndex >= 0 && SelectedListViewIndex < _filteredUsers.Count
                ? _filteredUsers[SelectedListViewIndex]
                : null;

        private TeamItem GetSelectedTeam() =>
            _mode == PickerMode.Teams && SelectedListViewIndex >= 0 && SelectedListViewIndex < _filteredTeams.Count
                ? _filteredTeams[SelectedListViewIndex]
                : null;

        private RoleItem GetSelectedRole() =>
            _mode == PickerMode.Roles && SelectedListViewIndex >= 0 && SelectedListViewIndex < _filteredRoles.Count
                ? _filteredRoles[SelectedListViewIndex]
                : null;
    }
}
