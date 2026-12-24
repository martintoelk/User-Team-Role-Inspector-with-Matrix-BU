using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AddonLook;
using McTools.Xrm.Connection;
using UserTeamRoleInspector.Core;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;
using Menu = AddonLook.Menu;

namespace UserTeamRoleInspector
{
    // IMessageBusHost is XrmToolBox's host-mediated channel between tools; implementing it is what
    // lets "Modernized BU Security Role Assigner" hand us the team/user it has selected. See
    // OnIncomingMessage for the receiving path.
    public partial class UserTeamRoleInspectorControl : PluginControlBase, IMessageBusHost
    {
        /// <summary>What is on the screen. Only touched on the UI thread, like <see cref="_session"/>.</summary>
        private readonly Desk _desk = new Desk();

        /// <summary>Which connection the lists belong to and what is running.</summary>
        private readonly ToolSession _session = new ToolSession();

        // A load was asked for while another one was running.
        private bool _loadNext;

        /// <summary>What the line below the sentence says.</summary>
        private readonly Notice _notice;

        public UserTeamRoleInspectorControl()
        {
            InitializeComponent();
            _notice = new Notice(lineResult);
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            ShowDesk();
            ConnectionUpdated += OnConnectionSwitched;
            // The connection outlives this tool and would keep it in memory.
            Disposed += (s, e) =>
            {
                _stopRead();
                if (_watched != null) _watched.OnImpersonate -= OnImpersonate;
            };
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
            Reset();
        }

        private void Reset()
        {
            _session.ConnectionSwitched();
            _stopRead();
            stopBar.RequestStop();
            _desk.Switched();
            _exportMenu?.Close();
            _notice.Clear();
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            ShowDesk();
        }

        /// <summary>Also says as whom, because that decides what can be read.</summary>
        private string EnvironmentName =>
            (string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "(no name)" : ConnectionDetail.ConnectionName)
            + (string.IsNullOrEmpty(ConnectionDetail?.ImpersonatedUserName) ? "" : $" as {ConnectionDetail.ImpersonatedUserName}");

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (view.HandleKey(keyData)) return true;
            // F5 as in a browser. The host has no use for it.
            if (keyData != Keys.F5) return base.ProcessCmdKey(ref msg, keyData);
            if (toolStrip.Enabled) tsbLoad.PerformClick();
            return true;
        }

        /// <summary>Shows what the desk says. Nothing else writes to the screen, except for the message line.</summary>
        private void ShowDesk()
        {
            var mode = _desk.Mode;
            tshHideDisabled.Visible = _desk.HasLists && mode == Mode.User;
            tshIgnoreAgentTeams.Visible = tshIgnoreAccessTeams.Visible = _desk.HasLists && mode == Mode.Team;
            tshHideUnused.Visible = _desk.HasLists && mode == Mode.Role;

            btnGiveRoles.Text = "&" + _desk.GiveText;
            btnGiveRoles.IsReady = _desk.WhyNothingToGive == null;
            var differences = _desk.Answer?.Differences ?? "";
            if (differences.Length == 0) lineDifferent.Visible = false;
            else lineDifferent.Say(Tone.Warning, $"The list and this page count differently: {differences}. Click Load / Refresh. If it stays, your privileges probably hide some records.");

            if (_desk.HasLists) view.Reload();
            else if (_session.Phase == SessionPhase.Stale) view.ShowBlank("The connection changed", $"This tool is connected to {EnvironmentName} now. Click Load / Refresh.");
            else view.ShowBlank("Nothing loaded yet", "Click Load / Refresh to see which security roles somebody has, and where they come from. This tool only reads.");
        }

        // ------------------------------------------------------------------ UI events

        private void tsbLoad_Click(object sender, EventArgs e) => ExecuteMethod(LoadList);

        /// <summary>Open or closed. A new one every time.</summary>
        private Menu _exportMenu;

        private void btnExport_Click(object sender, EventArgs e)
        {
            _exportMenu = new Menu();
            _exportMenu.Add("Roles of all users (CSV)...", () => ExecuteMethod(ExportUsers));
            _exportMenu.Add("Roles of all teams (CSV)...", () => ExecuteMethod(ExportTeams));
            _exportMenu.Add("Business unit hierarchy (CSV)...", () => ExecuteMethod(ExportBusinessUnits));
            _exportMenu.Add("Business unit diagram for draw.io...", () => ExecuteMethod(ExportDrawio));
            _exportMenu.Add("Business unit diagram for Mermaid...", () => ExecuteMethod(ExportMermaid));
            _exportMenu.Show(btnExport, new Point(0, btnExport.Height + Look.Px(2)));
        }

        private void Filter_CheckedChanged(object sender, EventArgs e)
        {
            _desk.HidesDisabled = chkHideDisabled.Checked;
            _desk.IgnoresAgentTeams = chkIgnoreAgentTeams.Checked;
            _desk.IgnoresAccessTeams = chkIgnoreAccessTeams.Checked;
            _desk.HidesUnused = chkHideUnused.Checked;
            view.ShowRecords();
        }

        /// <summary>The user opens a list, which is read the first time.</summary>
        private void OpenList(Mode mode)
        {
            _session.CancelDetail();
            _desk.Open(mode);
            _notice.GoOn();
            ShowDesk();
            if (!_desk.HasList(mode)) LoadList();
        }

        /// <summary>Goes to one record that another tool or a row of the answer names.</summary>
        private void OpenRecord(Target target)
        {
            _session.CancelDetail();
            _desk.Want(target);
            _notice.GoOn();
            ShowDesk();
            GoToWanted();
        }

        /// <summary>
        /// The next step to the record that was asked for, if there is one. Called when it is asked for and after every
        /// job, because its list may have to be loaded first. Passed to ExecuteMethod, so it must not get an overload.
        /// </summary>
        private void GoToWanted()
        {
            if (_session.Job == SessionJob.Load || _session.Job == SessionJob.Read) return;   // comes back here when it ends
            var step = _desk.Next(out var record);
            // The host asks for a connection first, and then calls this again by its name.
            if (step == NextStep.Load && Service == null) ExecuteMethod(GoToWanted);
            else if (step == NextStep.Load) LoadList();
            else if (step == NextStep.Read) ReadRecord(record);
            else if (step == NextStep.Missing)
            {
                var name = _desk.Wanted.Name;
                _desk.GiveUp();
                _notice.Say(Tone.Warning, $"{(string.IsNullOrEmpty(name) ? "The requested record" : name)} was not found in this environment.");
            }
        }

        // ------------------------------------------------------------------ Other tools

        /// <summary>Asks the host to open another tool with a message. The host listens to every tool it shows.</summary>
        public event EventHandler<MessageBusEventArgs> OnOutgoingMessage;

        /// <summary>The Role Assigner's name in its export metadata, which is how the host finds it.</summary>
        private const string AssignerPluginName = "Modernized BU Security Role Assigner";

        /// <summary>Its name up to version 1.0.19, which ignores what this tool sends.</summary>
        private const string OldAssignerPluginName = "BU Matrix Security Role Assigner";

        /// <summary>
        /// Opens the Role Assigner with these roles. Who gets them, and the confirmation, stay with the
        /// user there. This tool still only reads.
        /// </summary>
        private void btnGiveRoles_Click(object sender, EventArgs e)
        {
            if (_desk.WhyNothingToGive != null)
            {
                _notice.Hint(_desk.WhyNothingToGive);
                return;
            }
            _notice.GoOn();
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
            var from = _desk.Answer.Target;
            var roles = new RoleHandoff { Entity = from.Mode == Mode.Team ? "team" : "systemuser", Id = from.Id, Name = from.Name, RoleIds = _desk.Answer.OwnRoles };
            // If it isn't installed, the host says so.
            OnOutgoingMessage(this, new MessageBusEventArgs(AssignerPluginName) { TargetArgument = roles.ToPayload() });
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
            if (handoff.Entity != "systemuser" && handoff.Entity != "team") return;
            var target = new Target(handoff.Entity == "team" ? Mode.Team : Mode.User, handoff.Id, handoff.Name);

            // The host calls this from its own message-broker path, so hop onto this control's message loop before
            // touching any of its state. On a cold launch that is before there is a window or a connection.
            void Open(object sender, EventArgs e)
            {
                HandleCreated -= Open;
                BeginInvoke(new MethodInvoker(() => OpenRecord(target)));
            }
            if (IsHandleCreated) Open(this, EventArgs.Empty);
            else HandleCreated += Open;
        }

        // ------------------------------------------------------------------ Reading

        /// <summary>Loads the list that is open. Passed to ExecuteMethod, so it must not get an overload.</summary>
        private void LoadList()
        {
            var mode = _desk.Mode;
            Run(SessionJob.Load, Desk.NounOf(mode) + "s",
                service => (List: ReadList(service, mode), Units: ReadBusinessUnits(service)),
                _desk.LoadStarts,
                read => _desk.Loaded(mode, read.List, read.Units.Item1, read.Units.Item2));
        }

        private static IReadOnlyList<IRecord> ReadList(TeamRoleInspectionService service, Mode mode) =>
            mode == Mode.User ? service.RetrieveUsers() : mode == Mode.Team ? (IReadOnlyList<IRecord>)service.RetrieveTeams() : service.RetrieveRoles();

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

        /// <summary>The user picks a record, or it was asked for.</summary>
        private void ReadRecord(IRecord record)
        {
            // For the other copies of a role. The list is never changed, only replaced.
            var list = _desk.List;
            Run(SessionJob.Detail, (record is RoleItem ? "users and teams with " : "roles of ") + record.Name,
                service => record is UserItem user ? Answer.Of(user, service.GetAssignments(user.Id))
                    : record is TeamItem team ? Answer.Of(team, service.GetTeamDetail(team.Id))
                    : Answer.Of((RoleItem)record, service.GetRoleDetail(record.Id), list.Cast<RoleItem>().ToList()),
                () => _desk.ReadStarts(record),
                _desk.ReadEnds);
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
            Run(SessionJob.Read, "business unit hierarchy", service => service.ExportBusinessUnits(), ExportStarts, table =>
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
            Run(SessionJob.Read, char.ToLowerInvariant(name[0]) + name.Substring(1), read, ExportStarts, table => Save(
                table.ToCsv(CultureInfo.CurrentCulture.TextInfo.ListSeparator), new UTF8Encoding(true),
                ExportTable.FileName(name, environment, DateTime.Now),
                count(table), note));
        }

        /// <summary>A record that is still being read gives way.</summary>
        private void ExportStarts()
        {
            if (_desk.IsReading) _desk.Drop();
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

        /// <summary>Ends the read of a record before its next page. Nobody waits for it once something newer has started.</summary>
        private Action _stopRead = () => { };

        /// <summary>
        /// Every read goes through here. <paramref name="starts"/> says on the desk what is being read, and
        /// <paramref name="ends"/> what came of it. That one only runs if the connection is still the same and, for a
        /// record, nothing newer was started. <paramref name="what"/> is what is read, for the messages.
        /// </summary>
        private void Run<T>(SessionJob job, string what, Func<TeamRoleInspectionService, T> read, Action starts, Action<T> ends)
        {
            if (!_session.MayStart(job))
            {
                // While connecting, the host lets the user click Load twice. The second connection makes
                // the first load worthless, so the second load has to follow.
                if (job == SessionJob.Load) _loadNext = true;
                return;
            }

            // The service is taken here and not in Work: by the time the worker runs, Service may be another one.
            _stopRead();
            var isStopped = false;
            _stopRead = () => System.Threading.Volatile.Write(ref isStopped, true);
            // The others lock the screen, and can be cancelled.
            var locks = job != SessionJob.Detail;
            var service = new TeamRoleInspectionService(Service, () => System.Threading.Volatile.Read(ref isStopped) || locks && stopBar.StopRequested());

            _session.TryStart(job, out var ticket);
            var mode = _desk.Mode;
            starts();
            if (locks) _notice.Clear();
            else _notice.GoOn();
            ShowDesk();
            if (locks) SetLocked(true);

            var environment = string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "" : " from " + ConnectionDetail.ConnectionName;
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Loading {what}{environment}...",
                Work = (worker, args) => args.Result = read(service),
                PostWorkCallBack = args =>
                {
                    if (IsDisposed || !_session.IsCurrent(ticket)) return;

                    var isSwitched = !_session.IsValid(ticket);
                    var isUsable = _session.End(ticket, succeeded: args.Error == null);
                    var isCancelled = !isSwitched && args.Error is OperationCanceledException;
                    if (isUsable && job != SessionJob.Read) ends((T)args.Result);
                    if (!isUsable && !isSwitched && job == SessionJob.Detail) _desk.ReadFails();
                    // Before the lock goes, so that the focus finds what had it.
                    ShowDesk();
                    if (locks) SetLocked(false);

                    if (isUsable && job == SessionJob.Read) ends((T)args.Result);
                    else if (isSwitched && job == SessionJob.Read) _notice.Say(Tone.Warning, "The connection or the user was switched while the export was being read, so nothing was saved.");
                    else if (!isUsable && !isSwitched && !isCancelled) _notice.Say(Tone.Error, $"The {what} could not be {(job == SessionJob.Load ? "loaded" : "read")}{environment}. {args.Error.Message}");

                    // Saving a file waits for the user, and XrmToolBox may close the tool meanwhile.
                    if (IsDisposed || !locks) return;
                    if (_loadNext)
                    {
                        _loadNext = false;
                        LoadList();
                    }
                    else if (_desk.GoesOnAfter(job == SessionJob.Load ? mode : (Mode?)null, isUsable, isSwitched, isCancelled)) GoToWanted();
                }
            });
        }

        // WorkAsync shows a message but leaves the controls usable.
        private void SetLocked(bool isLocked)
        {
            if (isLocked) _focused = FindFocused(this);
            toolStrip.Enabled = view.Enabled = !isLocked;
            if (isLocked)
            {
                stopBar.Start("Cancel", isChange: false);
                return;
            }
            // In this order, so that the focus goes from the stop button back to where it was. Another tool keeps it.
            var isHere = FindForm()?.ContainsFocus == true;
            stopBar.Finish();
            if (isHere && _focused?.CanFocus == true) _focused.Focus();
        }

        private Control _focused;

        private static Control FindFocused(ContainerControl container)
        {
            var active = container.ActiveControl;
            return active is ContainerControl inner ? FindFocused(inner) ?? active : active;
        }
    }
}
