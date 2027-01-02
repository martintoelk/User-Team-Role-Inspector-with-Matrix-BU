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
    public partial class UserTeamRoleInspectorControl : PluginControlBase, IMessageBusHost
    {
        private readonly Desk _desk = new Desk();

        private readonly ToolSession _session = new ToolSession();

        private bool _loadNext;

        private readonly Notice _notice;

        public UserTeamRoleInspectorControl()
        {
            InitializeComponent();
            _notice = new Notice(lineResult);
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            ShowDesk();
            ConnectionUpdated += OnConnectionSwitched;
            Disposed += (s, e) =>
            {
                _stopRead();
                if (_watched != null) _watched.OnImpersonate -= OnImpersonate;
            };
        }

        /// <summary>
        /// The connection was switched. XrmToolBox raises this before it calls back the method that asked for a
        /// connection.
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

        private string EnvironmentName =>
            (string.IsNullOrEmpty(ConnectionDetail?.ConnectionName) ? "(no name)" : ConnectionDetail.ConnectionName)
            + (string.IsNullOrEmpty(ConnectionDetail?.ImpersonatedUserName) ? "" : $" as {ConnectionDetail.ImpersonatedUserName}");

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (view.HandleKey(keyData)) return true;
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

        private void tsbLoad_Click(object sender, EventArgs e) => ExecuteMethod(LoadList);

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

        /// <summary>The user has moved on, so a record that is being read is read no further.</summary>
        private void DropDetail()
        {
            if (_session.Job != SessionJob.Detail) return;
            _stopRead();
            _session.CancelDetail();
        }

        /// <summary>The user opens a list.</summary>
        private void OpenList(Mode mode)
        {
            DropDetail();
            _desk.Open(mode);
            _notice.GoOn();
            ShowDesk();
            if (!_desk.HasList(mode)) LoadList();
        }

        /// <summary>Goes to one record that another tool or a row of the answer names.</summary>
        private void OpenRecord(Target target)
        {
            DropDetail();
            _desk.Want(target);
            _notice.GoOn();
            ShowDesk();
            GoToWanted();
        }

        /// <summary>
        /// The next step to the record that was asked for, if there is one. Called when it is asked for and after
        /// every job.
        /// </summary>
        private void GoToWanted()
        {
            if (_session.Job == SessionJob.Load || _session.Job == SessionJob.Read) return;
            var step = _desk.Next(out var record);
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

        public event EventHandler<MessageBusEventArgs> OnOutgoingMessage;

        private const string AssignerPluginName = "Modernized BU Security Role Assigner";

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
            OnOutgoingMessage(this, new MessageBusEventArgs(AssignerPluginName) { TargetArgument = roles.ToPayload() });
        }

        /// <summary>
        /// Called by XrmToolBox when another tool targets this one. Today that is "Modernized BU Security Role
        /// Assigner" saying "show me the roles on this team/user"; anything else is ignored.
        /// </summary>
        public void OnIncomingMessage(MessageBusEventArgs message)
        {
            if (!RoleHandoff.TryParse((object)message?.TargetArgument, out var handoff)) return;
            if (handoff.Entity != "systemuser" && handoff.Entity != "team") return;
            var target = new Target(handoff.Entity == "team" ? Mode.Team : Mode.User, handoff.Id, handoff.Name);

            void Open(object sender, EventArgs e)
            {
                HandleCreated -= Open;
                BeginInvoke(new MethodInvoker(() => OpenRecord(target)));
            }
            if (IsHandleCreated) Open(this, EventArgs.Empty);
            else HandleCreated += Open;
        }

        /// <summary>Loads the list that is open.</summary>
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
            var list = _desk.List;
            Run(SessionJob.Detail, (record is RoleItem ? "users and teams with " : "roles of ") + record.Name,
                service => record is UserItem user ? Answer.Of(user, service.GetAssignments(user.Id))
                    : record is TeamItem team ? Answer.Of(team, service.GetTeamDetail(team.Id))
                    : Answer.Of((RoleItem)record, service.GetRoleDetail(record.Id), list.Cast<RoleItem>().ToList()),
                () => _desk.ReadStarts(record),
                _desk.ReadEnds);
        }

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
                    if (MessageBox.Show(this, $"The file could not be saved.\r\n\r\n{e.Message}", "Export failed",
                            MessageBoxButtons.RetryCancel, MessageBoxIcon.Error) != DialogResult.Retry) return;
                    path = AskWhereToSave(this, Path.GetFileName(path));
                }
            }
        }

        private Func<IWin32Window, string, string> AskWhereToSave = (owner, fileName) =>
        {
            var extension = Path.GetExtension(fileName).TrimStart('.');
            using (var dialog = new SaveFileDialog { FileName = fileName, Filter = $"{FileType(extension)} (*.{extension})|*.{extension}", DefaultExt = extension })
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
        };

        private static string FileType(string extension) =>
            extension == "drawio" ? "draw.io diagram" : extension == "mmd" ? "Mermaid text" : "CSV file";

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
                if (job == SessionJob.Load) _loadNext = true;
                return;
            }

            _stopRead();
            var isStopped = false;
            _stopRead = () => System.Threading.Volatile.Write(ref isStopped, true);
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
                    ShowDesk();
                    if (locks) SetLocked(false);

                    if (isUsable && job == SessionJob.Read) ends((T)args.Result);
                    else if (isSwitched && job == SessionJob.Read) _notice.Say(Tone.Warning, "The connection or the user was switched while the export was being read, so nothing was saved.");
                    else if (!isUsable && !isSwitched && !isCancelled) _notice.Say(Tone.Error, $"The {what} could not be {(job == SessionJob.Load ? "loaded" : "read")}{environment}. {args.Error.Message}");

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

        private void SetLocked(bool isLocked)
        {
            if (isLocked) _focused = FindFocused(this);
            toolStrip.Enabled = view.Enabled = !isLocked;
            if (isLocked)
            {
                stopBar.Start("Cancel", isChange: false);
                return;
            }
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
