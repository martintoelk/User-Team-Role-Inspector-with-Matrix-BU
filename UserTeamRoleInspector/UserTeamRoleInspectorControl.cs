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
        private enum PickerMode { Users, Teams }
        private PickerMode _mode = PickerMode.Users;

        // Full, unfiltered caches. lbUsers is populated from whichever one matches _mode (with the
        // text filter, and for Users, the hide-disabled checkbox, applied).
        private List<UserItem> _allUsers = new List<UserItem>();
        private List<TeamItem> _allTeams = new List<TeamItem>();
        // In the order of the tree. Read again with every list.
        private List<BusinessUnitItem> _businessUnits = new List<BusinessUnitItem>();
        // Why there are none. The roles are there without them.
        private string _businessUnitsError;

        // Parallel to lbUsers.Items for the active mode: which item each visible row maps to.
        private List<UserItem> _filteredUsers = new List<UserItem>();
        private List<TeamItem> _filteredTeams = new List<TeamItem>();

        // Which lists have been read from the current connection. Not the same as "has rows".
        private readonly HashSet<PickerMode> _loaded = new HashSet<PickerMode>();

        // Which connection the lists belong to and what is running. Only touched on the UI thread.
        private readonly ToolSession _session = new ToolSession();

        // A load was asked for while another one was running.
        private bool _loadNext;

        // The new connection's name after a switch, until something was loaded from it.
        private string _changedTo;

        public UserTeamRoleInspectorControl()
        {
            InitializeComponent();
            ConfigureMode();
            ShowEnvironment();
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
            tsbExport.HideDropDown();
            ShowEnvironment();
            _loaded.Clear();
            _allUsers = new List<UserItem>();
            _allTeams = new List<TeamItem>();
            _businessUnits = new List<BusinessUnitItem>();
            PopulateList();
        }

        private bool _connected;

        /// <summary>Also says as whom, because that decides what can be read.</summary>
        private string EnvironmentName =>
            (string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "(no name)" : ConnectionDetail.ConnectionName)
            + (string.IsNullOrEmpty(ConnectionDetail?.ImpersonatedUserName) ? "" : $" as {ConnectionDetail.ImpersonatedUserName}");

        /// <summary>
        /// XrmToolBox doesn't know which environments are production, but the text that users give a
        /// highlighted connection usually says it.
        /// </summary>
        private void ShowEnvironment()
        {
            var highlight = ConnectionDetail?.IsEnvironmentHighlightSet == true ? ConnectionDetail.EnvironmentHighlightingInfo?.Text : null;
            var text = !_connected ? "Not connected"
                : "Environment: " + EnvironmentName + (string.IsNullOrEmpty(highlight) ? "" : $" ({highlight})");

            lblEnvironment.Text = text.Length > MaxEnvironmentLength ? text.Substring(0, MaxEnvironmentLength - 1) + "…" : text;
            lblEnvironment.ToolTipText = text + "\r\n" + ConnectionDetail?.WebApplicationUrl;
            lblEnvironment.AccessibleName = text;
        }

        // The status strip drops an item that doesn't fit instead of shortening it.
        private const int MaxEnvironmentLength = 60;

        // F5 as in a browser. The host has no use for it.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.F5) return base.ProcessCmdKey(ref msg, keyData);
            if (toolStrip.Enabled) tsbLoad.PerformClick();
            return true;
        }

        // ------------------------------------------------------------------ UI events

        private void tsbLoad_Click(object sender, EventArgs e) =>
            ExecuteMethod(LoadList);

        private void tsmExportUsers_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportUsers);

        private void tsmExportTeams_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportTeams);

        private void tsmExportBusinessUnits_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportBusinessUnits);

        private void tsmExportDrawio_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportDrawio);

        private void tsmExportMermaid_Click(object sender, EventArgs e) =>
            ExecuteMethod(ExportMermaid);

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

        // Switching the toggle shows what is already there; it never re-queries Dataverse.
        private void btnPillGrid_Click(object sender, EventArgs e) => ShowView(btnPillGrid);

        private void btnPillCards_Click(object sender, EventArgs e) => ShowView(btnPillCards);

        private void btnPillHierarchy_Click(object sender, EventArgs e) => ShowView(btnPillHierarchy);

        private void ShowView(PillButton view)
        {
            cardList.Visible = view == btnPillCards;
            gridsSplit.Visible = view == btnPillGrid;
            hierarchyList.Visible = view == btnPillHierarchy;
            view.Checked = true;
        }

        // ------------------------------------------------------------------ Mode switch

        private void SwitchMode(PickerMode mode)
        {
            if (_mode == mode) return;
            _mode = mode;
            ConfigureMode();

            // Both modes have sections the cards can band up - direct/per-team in user mode, the
            // team's own roles and its members in team mode - so the toggle stays available in both.
            // The business units are the same for both, so the hierarchy may stay.
            if (!btnPillHierarchy.Checked) ShowView(btnPillCards);

            ClearDetail();
            PopulateList();
        }

        private void ConfigureMode()
        {
            var isUsers = _mode == PickerMode.Users;
            (isUsers ? btnPillModeUsers : btnPillModeTeams).Checked = true;

            lblUsers.Text = isUsers ? "Users" : "Teams";
            chkHideDisabled.Visible = isUsers;
            chkIgnoreAgentTeams.Visible = !isUsers;
            chkIgnoreAccessTeams.Visible = !isUsers;
            tsbLoad.Text = isUsers ? "Load / Refresh Users" : "Load / Refresh Teams";

            lblDirectHeader.Text = isUsers ? "Direct roles" : "Team roles";
            lblTeamHeader.Text = isUsers ? "Roles through teams" : "Team members";

            txtUserFilter.AccessibleName = isUsers ? "Search users" : "Search teams";
            lbUsers.AccessibleName = lblUsers.Text;
            dgvDirect.AccessibleName = lblDirectHeader.Text;
            dgvTeam.AccessibleName = lblTeamHeader.Text;

            if (isUsers)
                ConfigureListView(("Full Name", 0), ("Business Unit", 0), ("Direct", 55), ("Through teams", 105));
            else
                ConfigureListView(("Team Name", 0), ("Business Unit", 0), ("Team Type", 100), ("Roles", 50), ("Members", 70));

            dgvTeam.Columns.Clear();
            if (isUsers)
                ConfigureGrid(dgvTeam, "Role", "Role Business Unit", "Team", "Team Business Unit");
            else
                ConfigureGrid(dgvTeam, "Member");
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

            if (_session.Job == SessionJob.Load || _session.Job == SessionJob.Read) return;   // comes back here when it ends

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
                Run(SessionJob.Load, "users", service => (service.RetrieveUsers(), ReadBusinessUnits(service)), read =>
                {
                    (_allUsers, (_businessUnits, _businessUnitsError)) = read;
                    _loaded.Add(PickerMode.Users);
                    _changedTo = null;
                    PopulateList();
                });
            }
            else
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

        // Each reads everything again, because the lists can be old and don't hold the roles. Passed to
        // ExecuteMethod, so none may get an overload.

        private void ExportUsers() => Export("Roles of all users", service => service.ExportUsers(),
            table => $"{table.RecordCount:N0} users with {table.AssignmentCount:N0} role assignments were saved.",
            " Members of Microsoft Entra group teams only appear once they have used this environment.");

        private void ExportTeams() => Export("Roles of all teams", service => service.ExportTeams(),
            table => $"{table.RecordCount:N0} teams with {table.AssignmentCount:N0} role assignments were saved.");

        private void ExportBusinessUnits() => Export("Business unit hierarchy", service => service.ExportBusinessUnits(),
            table => $"{table.RecordCount:N0} business units were saved.");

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
                    $"{table.RecordCount:N0} business units were saved.\r\n\r\nOnly what you may read is in the file.{note(text)}");
            });
        }

        private void Export(string name, Func<TeamRoleInspectionService, ExportTable> read, Func<ExportTable, string> count, string note = "")
        {
            var environment = EnvironmentName;
            // With the mark at the start, because Excel takes the file for ANSI without it.
            Run(SessionJob.Read, char.ToLowerInvariant(name[0]) + name.Substring(1), read, table => Save(
                table.ToCsv(CultureInfo.CurrentCulture.TextInfo.ListSeparator), new UTF8Encoding(true),
                ExportTable.FileName(name, environment, DateTime.Now),
                $"{count(table)}\r\n\r\nOnly what you may read is in the file.{note}"));
        }

        private void Save(string content, Encoding encoding, string fileName, string done)
        {
            var path = AskWhereToSave(this, fileName);
            while (path != null)
            {
                try
                {
                    File.WriteAllText(path, content, encoding);
                    if (!IsDisposed) MessageBox.Show(this, $"{done}\r\n\r\n{path}", "Export saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            _stop = new CancellationTokenSource();
            var service = new TeamRoleInspectionService(Service, _stop.Token);

            // The others lock the screen, and drop a detail that is still being read.
            var locks = job != SessionJob.Detail;
            if (_session.Job == SessionJob.Detail && locks) Deselect();
            _session.TryStart(job, out var ticket);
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
                            MessageBox.Show(this, $"The {what} could not be {(job == SessionJob.Read ? "saved" : "shown")}.\r\n\r\n{e.Message}", "Error",
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                    else if (!switched)
                    {
                        // Deselecting lets a click on the same row try again.
                        if (job == SessionJob.Detail)
                        {
                            Deselect();
                            ShowNote($"The {what} could not be read. Select the row again to retry.");
                        }
                        // Another list failing says nothing about the one the handoff needs.
                        else if (job == SessionJob.Load && _pendingHandoff != null && ModeFor(_pendingHandoff) == mode) _pendingHandoff = null;
                        MessageBox.Show(this, $"The {what} could not be loaded{environment}.\r\n\r\n{args.Error.Message}", "Load failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    else if (job == SessionJob.Read)
                    {
                        MessageBox.Show(this, "The connection or the user was switched while the export was being read, so nothing was saved.", "Export stopped",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            }) { ToolTipText = $"{name}\r\n{u.BusinessUnitName}" };
        }

        private static ListViewItem TeamRow(TeamItem t) =>
            new ListViewItem(new[] { t.Name, t.BusinessUnitName, t.TeamType, t.RoleCount.ToString(), t.MemberCount.ToString() })
            {
                ToolTipText = $"{t.Name}\r\n{t.BusinessUnitName}\r\n{t.TeamType}"
            };

        /// <summary>For when no row is selected. A detail still being read would belong to none.</summary>
        private void ClearDetail()
        {
            _session.CancelDetail();
            var isUsers = _mode == PickerMode.Users;
            if (_loaded.Contains(_mode))
                ShowHeader(isUsers ? "Select a user" : "Select a team", "", false, isUsers
                    ? "Select a user to see the roles they hold."
                    : "Select a team to see its roles and members.");
            else
                ShowHeader(isUsers ? "No users loaded" : "No teams loaded", "", false, isUsers
                    ? "Shows the security roles a user holds, directly and through teams."
                    : "Shows the security roles a team holds, and its members.");

            UpdateStatus();
        }

        /// <summary>
        /// The header without counts and without rows, as long as there is nothing read to count. A zero
        /// would say that somebody has no roles.
        /// </summary>
        private void ShowHeader(string name, string businessUnit, bool isDisabled, string note)
        {
            dgvDirect.Rows.Clear();
            dgvTeam.Rows.Clear();
            ShowNote(note);
            cardList.AccessibleName = name;
            hierarchyList.AccessibleName = "Business units, " + name;

            lblName.Text = name;
            lblBusinessUnit.Text = string.IsNullOrEmpty(businessUnit) ? "" : "Business unit: " + businessUnit;
            lblDisabledBadge.Visible = isDisabled;
            lblDirectTile.Visible = false;
            lblTeamTile.Visible = false;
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

        private void ShowCounts(string own, string derived)
        {
            lblDirectTile.Text = own;
            lblTeamTile.Text = derived;
            lblDirectTile.Visible = true;
            lblTeamTile.Visible = true;
        }

        private void PopulateDetail(UserRoleInspectionResult result)
        {
            ShowHeader(result.UserName, result.HomeBusinessUnitName, result.IsDisabled, "");

            var direct = result.Assignments.Where(a => a.Source == AssignmentSource.Direct).ToList();
            var team = result.Assignments.Where(a => a.Source == AssignmentSource.Team).ToList();

            ShowCounts($"Direct: {direct.Count}", $"Through teams: {team.Count}");

            foreach (var a in direct)
                dgvDirect.Rows.Add(a.RoleName, a.RoleBusinessUnitName);
            foreach (var a in team)
                dgvTeam.Rows.Add(a.RoleName, a.RoleBusinessUnitName, a.SourceTeamName, a.TeamBusinessUnitName);

            cardList.SetRows(CardRows.ForUser(result));
            ShowHierarchy(CardRows.HierarchyForUser(_businessUnits, result), result.HomeBusinessUnitId);
        }

        private void PopulateTeamDetail(TeamDetailResult result)
        {
            ShowHeader(result.TeamName, result.BusinessUnitName, false, "");
            ShowCounts($"Roles: {result.Roles.Count}", $"Members: {result.Members.Count}");

            foreach (var r in result.Roles)
                dgvDirect.Rows.Add(r.RoleName, r.RoleBusinessUnitName);
            foreach (var m in result.Members)
                dgvTeam.Rows.Add(m.IsDisabled ? $"{m.Name}  (disabled)" : m.Name);

            cardList.SetRows(CardRows.ForTeam(result));
            ShowHierarchy(CardRows.HierarchyForTeam(_businessUnits, result), result.BusinessUnitId);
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
        /// The numbers of the selected record are only in its header, and only once they were read.
        /// </summary>
        private void UpdateStatus()
        {
            var isUsers = _mode == PickerMode.Users;
            var total = isUsers ? _allUsers.Count : _allTeams.Count;
            var empty = lbUsers.Items.Count > 0 || _session.Job == SessionJob.Load ? "" : WhyEmpty();

            tsbExport.Enabled = _session.Phase == SessionPhase.Ready;
            lblEmpty.Text = empty;
            lblEmpty.Visible = empty.Length > 0;
            lbUsers.AccessibleDescription = empty;
            lblStatus.Text = !_loaded.Contains(_mode) ? empty
                : $"{(isUsers ? "Users" : "Teams")}: {lbUsers.Items.Count} shown ({total} total)" + (empty.Length > 0 ? "   |   " + empty : "");
        }

        private string WhyEmpty()
        {
            var isUsers = _mode == PickerMode.Users;
            if (!_loaded.Contains(_mode))
                return (_changedTo == null ? "" : $"The connection changed to {_changedTo}. ") + $"Click \"{tsbLoad.Text}\".";
            if (isUsers && chkHideDisabled.Checked && !string.IsNullOrWhiteSpace(txtUserFilter.Text) &&
                _allUsers.Any(u => Match(txtUserFilter.Text.Trim(), u.Name, u.BusinessUnitName)))
                return "Only disabled users match the search, and disabled users are hidden.";
            if (!string.IsNullOrWhiteSpace(txtUserFilter.Text))
                return $"No {(isUsers ? "user" : "team")} matches the search.";
            if (isUsers && _allUsers.Count > 0)
                return "All users are disabled, and disabled users are hidden.";
            return isUsers ? "No users found." : "No teams found. Some kinds of teams are ignored, see the checkboxes above.";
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
