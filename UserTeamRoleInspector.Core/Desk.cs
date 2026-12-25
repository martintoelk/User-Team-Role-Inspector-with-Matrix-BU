using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace UserTeamRoleInspector.Core
{
    /// <summary>A word beside the name of a record.</summary>
    public sealed class Remark
    {
        internal Remark(string text, bool isBad = false)
        {
            Text = text;
            IsBad = isBad;
        }

        public string Text { get; }
        public bool IsBad { get; }
    }

    /// <summary>What the record that somebody asked for needs next.</summary>
    public enum NextStep
    {
        /// <summary>Nothing was asked for.</summary>
        None,
        /// <summary>Its list has to be loaded first.</summary>
        Load,
        /// <summary>It is there and can be read.</summary>
        Read,
        /// <summary>Its list is there, but it isn't in it.</summary>
        Missing
    }

    /// <summary>A column of the list to pick from. A click on its head sorts by it.</summary>
    public sealed class ListColumn
    {
        internal ListColumn(string header, Func<IRecord, string> text)
        {
            Header = header;
            Text = text;
        }

        internal ListColumn(string header, string noun, Func<IRecord, int> count) : this(header, record => count(record).ToString("N0"))
        {
            Noun = noun;
            Count = count;
        }

        public string Header { get; }
        public bool IsNumber => Count != null;
        internal string Noun { get; }
        internal Func<IRecord, string> Text { get; }
        internal Func<IRecord, int> Count { get; }

        internal string Spoken(IRecord record) => IsNumber ? AddonMirror.Text.Plural(Count(record), Noun) : Text(record);
    }

    /// <summary>
    /// What is on the screen, as a plain state machine, so that every order of events can be tested (DeskTests): the lists,
    /// the record that is shown, being read or could not be read, and the one that was asked for. <see cref="ToolSession"/>
    /// says which read may run and whether its result still counts, this says what the result changes.
    /// <para>What always holds:</para>
    /// <list type="bullet">
    /// <item>An answer is only there for the chosen record, and never while that is still being read.</item>
    /// <item>No filter hides the chosen record. Another tool or the other list may have asked for it.</item>
    /// <item>A record that was asked for waits for its list, also if a load is running, fails or is cancelled. Only the
    /// user's next choice, an answer to it or another environment takes it away.</item>
    /// <item>Nothing of an old environment stays.</item>
    /// </list>
    /// </summary>
    public sealed class Desk
    {
        private readonly Dictionary<Mode, IReadOnlyList<IRecord>> _lists = new Dictionary<Mode, IReadOnlyList<IRecord>>();
        private bool _hadLists;
        /// <summary>Names that several users have.</summary>
        private HashSet<string> _shared = new HashSet<string>();

        public Mode Mode { get; private set; }

        /// <summary>The chosen record. Null: none.</summary>
        public IRecord Chosen { get; private set; }
        /// <summary>Everything about it. Null until all of it was read.</summary>
        public Answer Answer { get; private set; }
        public bool IsReading { get; private set; }
        public bool HasFailed { get; private set; }

        /// <summary>The record to go to.</summary>
        public Target Wanted { get; private set; }

        /// <summary>In the order of the tree. Read again with every list.</summary>
        public IList<BusinessUnitItem> Units { get; private set; } = new BusinessUnitItem[0];
        /// <summary>Why there are none. The lists are there without them.</summary>
        public string UnitsError { get; private set; }

        public string Find { get; set; } = "";

        /// <summary>The column that the list is sorted by.</summary>
        public int SortedBy { get; private set; }

        public bool IsSortedDown { get; private set; }

        /// <summary>The solution that the roles are filtered by. Null: none.</summary>
        public SolutionItem Solution { get; set; }
        public bool HidesDisabled { get; set; } = true;
        public bool IgnoresAgentTeams { get; set; } = true;
        public bool IgnoresAccessTeams { get; set; } = true;
        public bool HidesUnused { get; set; } = true;

        public bool HasLists => _lists.Count > 0;

        public bool HasList(Mode mode) => _lists.ContainsKey(mode);

        /// <summary>The whole list of the mode, nothing before it was loaded.</summary>
        public IReadOnlyList<IRecord> List => _lists.TryGetValue(Mode, out var list) ? list : new IRecord[0];

        /* ---- what the user or another tool does ---- */

        /// <summary>The user opens a list.</summary>
        public void Open(Mode mode)
        {
            Wanted = null;
            Turn(mode);
        }

        /// <summary>Another tool or a row of the answer names a record.</summary>
        public void Want(Target target)
        {
            Turn(target.Mode);
            Wanted = target;
        }

        private void Turn(Mode mode)
        {
            Mode = mode;
            Find = "";
            SortedBy = 0;
            IsSortedDown = false;
            Solution = null;
            Drop();
        }

        /// <summary>No record is chosen any more.</summary>
        public void Drop()
        {
            Chosen = null;
            Answer = null;
            IsReading = HasFailed = false;
        }

        /// <summary>What the record that was asked for needs. Asked again whenever a load has ended well.</summary>
        public NextStep Next(out IRecord record)
        {
            var wanted = Wanted;
            record = wanted == null || !HasList(wanted.Mode) ? null : _lists[wanted.Mode].FirstOrDefault(each => each.Id == wanted.Id);
            return wanted == null ? NextStep.None : !HasList(wanted.Mode) ? NextStep.Load : record == null ? NextStep.Missing : NextStep.Read;
        }

        /// <summary>
        /// Whether to go to the record that was asked for, now that nothing locks the screen any more. After a load that has
        /// failed the same list isn't tried again at once, and after a cancelled one nothing is loaded. But a record whose
        /// list is there is read either way.
        /// </summary>
        /// <param name="loaded">What was loaded. Null if it was an export: its end says nothing about the lists.</param>
        public bool GoesOnAfter(Mode? loaded, bool isUsable, bool isSwitched, bool isCancelled) =>
            loaded == null || isUsable || isSwitched || Wanted != null && (HasList(Wanted.Mode) || !isCancelled && Wanted.Mode != loaded);

        /// <summary>It isn't in its list, and the user was told.</summary>
        public void GiveUp() => Wanted = null;

        /* ---- loads and reads ---- */

        /// <summary>
        /// A second load of the same list is a refresh. Then the other lists go too: they are just as old. A refresh that
        /// fails leaves no old list behind.
        /// </summary>
        public void LoadStarts()
        {
            Drop();
            if (HasList(Mode)) _lists.Clear();
        }

        public void Loaded(Mode mode, IReadOnlyList<IRecord> list, IList<BusinessUnitItem> units, string unitsError)
        {
            _lists[mode] = list;
            _hadLists = true;
            if (mode == Mode.User) _shared = new HashSet<string>(list.GroupBy(record => record.Name ?? "").Where(same => same.Count() > 1).Select(same => same.Key));
            // One that is not there any more could not be seen or taken back.
            if (mode == Mode && Solution != null) Solution = Solutions?.FirstOrDefault(one => one.Id == Solution.Id);
            Units = units;
            UnitsError = unitsError;
        }

        public void ReadStarts(IRecord record)
        {
            Wanted = null;
            Chosen = record;
            Answer = null;
            IsReading = true;
            HasFailed = false;
        }

        public void ReadEnds(Answer answer)
        {
            IsReading = false;
            Answer = answer;
        }

        /// <summary>The record stays chosen. A click on it tries again.</summary>
        public void ReadFails()
        {
            IsReading = false;
            HasFailed = true;
        }

        /// <summary>Another connection or another user. What another tool asked for before anything was loaded still counts.</summary>
        public void Switched()
        {
            Drop();
            _lists.Clear();
            Solution = null;
            Units = new BusinessUnitItem[0];
            UnitsError = null;
            if (_hadLists) Wanted = null;
            _hadLists = false;
        }

        /* ---- what it says ---- */

        /// <summary>What the list holds, in small letters.</summary>
        public static string NounOf(Mode mode) => mode == Mode.User ? "user" : mode == Mode.Team ? "team" : "role";

        /// <summary>The answer in one sentence, or what it is waiting for.</summary>
        public string Sentence =>
            Answer != null ? Answer.Sentence
            : IsReading ? (Mode == Mode.Role ? $"Reading who has {Chosen.Name}..." : $"Reading the roles of {Chosen.Name}...")
            : HasFailed ? (Mode == Mode.Role ? $"Who has the role {Chosen.Name} could not be read" : $"The roles of {Chosen.Name} could not be read")
            : Mode == Mode.User ? "Which roles does somebody have?" : Mode == Mode.Team ? "Which roles does a team give?" : "Who has a role?";

        /// <summary>Below the sentence.</summary>
        public string Facts =>
            Answer != null ? Answer.Facts
            : IsReading ? ""
            : HasFailed ? $"The message below says why. Click the {NounOf(Mode)} to try again."
            : Select + " This tool only reads.";

        /// <summary>In place of the rows as long as there is no answer.</summary>
        public string WhyNoRows => IsReading ? "Reading..." : HasFailed ? "Nothing to show." : Select;

        private string Select => Mode == Mode.User ? "Select a user to see its roles." : Mode == Mode.Team ? "Select a team to see its roles and members." : "Select a role to see who has it.";

        /// <summary>Why there is no role to give to others, or null if there is one.</summary>
        public string WhyNothingToGive =>
            Answer != null && Answer.OwnRoles.Count > 0 ? null
            : Mode == Mode.Role ? "Click Users or Teams and select who has the roles that you want to give to others."
            : IsReading ? "Wait until the roles have been read."
            : Answer == null ? $"Select the {NounOf(Mode)} whose roles you want to give to others."
            : Mode == Mode.User ? $"{Chosen.Name} has no direct roles. Roles through a team belong to the team, so select it under Teams."
            : $"{Chosen.Name} has no roles.";

        /// <summary>For the button. A user can also have roles through teams, which are not given on.</summary>
        public string GiveText
        {
            get
            {
                var count = Answer?.OwnRoles.Count ?? 0;
                var kind = Mode == Mode.User ? "direct role" : "role";
                return count == 0 ? "Give roles to others" : count == 1 ? $"Give the {kind} to others" : $"Give the {Text.Plural(count, kind)} to others";
            }
        }

        /* ---- the list ---- */

        private static readonly ListColumn NameColumn = new ListColumn("Name", record => record.Name ?? ""), UnitColumn = new ListColumn("Business unit", record => record.BusinessUnitName ?? "");

        private static readonly Dictionary<Mode, ListColumn[]> AllColumns = new Dictionary<Mode, ListColumn[]>
        {
            [Mode.User] = new[]
            {
                NameColumn, UnitColumn, new ListColumn("Roles", "role", one => ((UserItem)one).DirectCount + ((UserItem)one).TeamCount),
                new ListColumn("Direct", "direct role", one => ((UserItem)one).DirectCount)
            },
            [Mode.Team] = new[]
            {
                NameColumn, UnitColumn, new ListColumn("Roles", "role", one => ((TeamItem)one).RoleCount),
                new ListColumn("Members", "member", one => ((TeamItem)one).MemberCount)
            },
            [Mode.Role] = new[]
            {
                NameColumn, UnitColumn, new ListColumn("Users", "direct user", one => ((RoleItem)one).UserCount),
                new ListColumn("Teams", "team", one => ((RoleItem)one).TeamCount)
            }
        };

        public IReadOnlyList<ListColumn> Columns => AllColumns[Mode];

        /// <summary>Another click on the same head turns the order around.</summary>
        public void Sort(int column)
        {
            IsSortedDown = SortedBy == column && !IsSortedDown;
            SortedBy = column;
        }

        private bool IsHidden(IRecord record)
        {
            if (record.Id == Chosen?.Id) return false;
            switch (record)
            {
                case UserItem user: return HidesDisabled && user.IsDisabled;
                case TeamItem team: return IgnoresAgentTeams && team.IsAgentTeam || IgnoresAccessTeams && team.IsAccessTeam;
                case RoleItem role: return HidesUnused && role.UserCount + role.TeamCount == 0 || Solution != null && role.Solutions?.Any(one => one.Id == Solution.Id) != true;
                default: return false;
            }
        }

        /// <summary>To filter the list by: every solution with a role in it. None for users and teams. Null if they could not be read.</summary>
        public IReadOnlyList<SolutionItem> Solutions
        {
            get
            {
                var roles = List.OfType<RoleItem>().ToList();
                if (roles.Any(role => role.Solutions == null)) return null;
                return roles.SelectMany(role => role.Solutions).GroupBy(one => one.Id).Select(same => same.First()).OrderBy(one => one.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }

        /// <summary>Without what the checkboxes and the solution hide, whatever is searched for.</summary>
        public List<IRecord> Visible() => List.Where(record => !IsHidden(record)).ToList();

        /// <summary>What a team is, unless it is an ordinary owner team.</summary>
        private static string KindOf(IRecord record) => !(record is TeamItem team) ? "" : team.IsGroupTeam ? "Entra group" : team.IsAccessTeam ? "access team" : "";

        private static bool Matches(IEnumerable<string> words, params string[] texts) => words.All(word => texts.Any(text => MirrorModel.Has(text, word)));

        private static bool IsFound(IRecord record, string[] words) =>
            Matches(words, record.Name, record.BusinessUnitName, (record as UserItem)?.SignInName, KindOf(record), record is UserItem user && user.IsDisabled ? "disabled" : "");

        /// <summary>Empty values are no values, so they stay last in both directions.</summary>
        internal static IOrderedEnumerable<T> Sorted<T>(IEnumerable<T> rows, Func<T, string> text, bool isDown)
        {
            var order = StringComparer.CurrentCultureIgnoreCase;
            var filled = rows.OrderBy(row => string.IsNullOrEmpty(text(row)));
            return isDown ? filled.ThenByDescending(text, order) : filled.ThenBy(text, order);
        }

        /// <summary>Why there is no row.</summary>
        public string WhyNoRecords
        {
            get
            {
                if (!HasList(Mode)) return $"Click Load / Refresh to read the {NounOf(Mode)}s.";
                var words = MirrorModel.WordsIn(Find);
                var hidden = words.Length == 0 ? 0 : List.Count(record => IsHidden(record) && IsFound(record, words));
                return $"No {NounOf(Mode)} matches the search or filters." + (hidden > 0 ? $" The filters hide {hidden:N0} that the search would find." : "");
            }
        }

        /// <summary>The rows to pick from: every word is in what the row can show.</summary>
        public List<IRecord> Rows()
        {
            var words = MirrorModel.WordsIn(Find);
            var rows = Visible().Where(record => IsFound(record, words));
            // The lists come by name and then business unit, and sorting keeps that order for equal rows.
            var by = Columns[SortedBy];
            var isDown = IsSortedDown;
            if (by.IsNumber) rows = isDown ? rows.OrderByDescending(by.Count) : rows.OrderBy(by.Count);
            else if (SortedBy > 0 || isDown) rows = Sorted(rows, by.Text, isDown);
            return rows.ToList();
        }

        public string CellOf(IRecord record, int column) => Columns[column].Text(record);

        /// <summary>Stand behind the name.</summary>
        public IReadOnlyList<Remark> RemarksOf(IRecord record)
        {
            var remarks = new List<Remark>();
            var user = record as UserItem;
            if (user?.IsDisabled == true) remarks.Add(new Remark("disabled", isBad: true));
            if (KindOf(record).Length > 0) remarks.Add(new Remark(KindOf(record)));
            if (string.IsNullOrEmpty(user?.SignInName)) return remarks;
            // Only where it helps: to tell two people apart, or to say why the search found somebody. Last, so that it is cut first.
            var words = MirrorModel.WordsIn(Find);
            if (_shared.Contains(user.Name ?? "") || !Matches(words, user.Name, user.BusinessUnitName, user.IsDisabled ? "disabled" : "")) remarks.Add(new Remark(user.SignInName));
            return remarks;
        }

        /// <summary>The whole row in words, because that is what a screen reader gets.</summary>
        public string Spoken(IRecord record) => string.Join(", ", new[] { record.Name }.Concat(RemarksOf(record).Select(remark => remark.Text)).Concat(Columns.Skip(1).Select(column => column.Spoken(record))).Where(text => !string.IsNullOrEmpty(text)));
    }
}
