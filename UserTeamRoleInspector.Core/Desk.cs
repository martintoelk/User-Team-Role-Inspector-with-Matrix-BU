using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace UserTeamRoleInspector.Core
{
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

    public enum NextStep
    {
        None,
        Load,
        Read,
        Missing
    }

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

    public sealed class Desk
    {
        private readonly Dictionary<Mode, IReadOnlyList<IRecord>> _lists = new Dictionary<Mode, IReadOnlyList<IRecord>>();
        private bool _hadLists;
        private HashSet<string> _shared = new HashSet<string>();

        public Mode Mode { get; private set; }

        public IRecord Chosen { get; private set; }
        public Answer Answer { get; private set; }
        public bool IsReading { get; private set; }
        public bool HasFailed { get; private set; }

        public Target Wanted { get; private set; }

        public IList<BusinessUnitItem> Units { get; private set; } = new BusinessUnitItem[0];
        public string UnitsError { get; private set; }

        public string Find { get; set; } = "";

        public int SortedBy { get; private set; }

        public bool IsSortedDown { get; private set; }

        public SolutionItem Solution { get; set; }
        public bool HidesDisabled { get; set; } = true;
        public bool IgnoresAgentTeams { get; set; } = true;
        public bool IgnoresAccessTeams { get; set; } = true;
        public bool HidesUnused { get; set; } = true;

        public bool HasLists => _lists.Count > 0;

        public bool HasList(Mode mode) => _lists.ContainsKey(mode);

        public IReadOnlyList<IRecord> List => _lists.TryGetValue(Mode, out var list) ? list : new IRecord[0];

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

        /// <summary>
        /// A second load of the same list is a refresh. A refresh that fails leaves no old list behind.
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

        /// <summary>What the list holds, in small letters.</summary>
        public static string NounOf(Mode mode) => mode == Mode.User ? "user" : mode == Mode.Team ? "team" : "role";

        public string Sentence =>
            Answer != null ? Answer.Sentence
            : IsReading ? (Mode == Mode.Role ? $"Reading who has {Chosen.Name}..." : $"Reading the roles of {Chosen.Name}...")
            : HasFailed ? (Mode == Mode.Role ? $"Who has the role {Chosen.Name} could not be read" : $"The roles of {Chosen.Name} could not be read")
            : Mode == Mode.User ? "Which roles does somebody have?" : Mode == Mode.Team ? "Which roles does a team give?" : "Who has a role?";

        public string Facts =>
            Answer != null ? Answer.Facts
            : IsReading ? ""
            : HasFailed ? $"The message below says why. Click the {NounOf(Mode)} to try again."
            : Select + " This tool only reads.";

        public string WhyNoRows => IsReading ? "Reading..." : HasFailed ? "Nothing to show." : Select;

        private string Select => Mode == Mode.User ? "Select a user to see its roles." : Mode == Mode.Team ? "Select a team to see its roles and members." : "Select a role to see who has it.";

        public string WhyNothingToGive =>
            Answer != null && Answer.OwnRoles.Count > 0 ? null
            : Mode == Mode.Role ? "Click Users or Teams and select who has the roles that you want to give to others."
            : IsReading ? "Wait until the roles have been read."
            : Answer == null ? $"Select the {NounOf(Mode)} whose roles you want to give to others."
            : Mode == Mode.User ? $"{Chosen.Name} has no direct roles. Roles through a team belong to the team, so select it under Teams."
            : $"{Chosen.Name} has no roles.";

        public string GiveText
        {
            get
            {
                var count = Answer?.OwnRoles.Count ?? 0;
                var kind = Mode == Mode.User ? "direct role" : "role";
                return count == 0 ? "Give roles to others" : count == 1 ? $"Give the {kind} to others" : $"Give the {Text.Plural(count, kind)} to others";
            }
        }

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

        /// <summary>Empty values stay last in both directions.</summary>
        internal static IOrderedEnumerable<T> Sorted<T>(IEnumerable<T> rows, Func<T, string> text, bool isDown)
        {
            var order = StringComparer.CurrentCultureIgnoreCase;
            var filled = rows.OrderBy(row => string.IsNullOrEmpty(text(row)));
            return isDown ? filled.ThenByDescending(text, order) : filled.ThenBy(text, order);
        }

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
            var by = Columns[SortedBy];
            var isDown = IsSortedDown;
            if (by.IsNumber) rows = isDown ? rows.OrderByDescending(by.Count) : rows.OrderBy(by.Count);
            else if (SortedBy > 0 || isDown) rows = Sorted(rows, by.Text, isDown);
            return rows.ToList();
        }

        public string CellOf(IRecord record, int column) => Columns[column].Text(record);

        /// <summary>The separator of the Windows region: a semicolon in German, a comma in English.</summary>
        public IReadOnlyList<Remark> RemarksOf(IRecord record)
        {
            var remarks = new List<Remark>();
            var user = record as UserItem;
            if (user?.IsDisabled == true) remarks.Add(new Remark("disabled", isBad: true));
            if (KindOf(record).Length > 0) remarks.Add(new Remark(KindOf(record)));
            if (string.IsNullOrEmpty(user?.SignInName)) return remarks;
            var words = MirrorModel.WordsIn(Find);
            if (_shared.Contains(user.Name ?? "") || !Matches(words, user.Name, user.BusinessUnitName, user.IsDisabled ? "disabled" : "")) remarks.Add(new Remark(user.SignInName));
            return remarks;
        }

        /// <summary>The whole row in words.</summary>
        public string Spoken(IRecord record) => string.Join(", ", new[] { record.Name }.Concat(RemarksOf(record).Select(remark => remark.Text)).Concat(Columns.Skip(1).Select(column => column.Spoken(record))).Where(text => !string.IsNullOrEmpty(text)));
    }
}
