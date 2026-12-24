using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace UserTeamRoleInspector.Core
{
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

    /// <summary>An order for the list, and the number that a row then shows.</summary>
    public sealed class ListOrder
    {
        public ListOrder(string name, string noun = "", Func<IRecord, int> count = null, bool isByCount = false, bool isByUnit = false)
        {
            Name = name;
            Noun = noun;
            Count = count;
            IsByCount = isByCount;
            IsByUnit = isByUnit;
        }

        public string Name { get; }
        internal string Noun { get; }
        internal Func<IRecord, int> Count { get; }
        internal bool IsByCount { get; }
        internal bool IsByUnit { get; }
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
        public ListOrder Order { get; set; } = OrdersOf(Mode.User)[0];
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
            Order = OrdersOf(mode)[0];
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

        private static readonly Func<IRecord, int> UserRoles = one => ((UserItem)one).DirectCount + ((UserItem)one).TeamCount;
        private static readonly Func<IRecord, int> TeamRoles = one => ((TeamItem)one).RoleCount;

        private static readonly Dictionary<Mode, ListOrder[]> Orders = new Dictionary<Mode, ListOrder[]>
        {
            [Mode.User] = new[]
            {
                new ListOrder("By name", "role", UserRoles),
                new ListOrder("By business unit", "role", UserRoles, isByUnit: true),
                new ListOrder("Most roles", "role", UserRoles, isByCount: true),
                new ListOrder("Most direct roles", "direct role", one => ((UserItem)one).DirectCount, isByCount: true)
            },
            [Mode.Team] = new[]
            {
                new ListOrder("By name", "role", TeamRoles),
                new ListOrder("By business unit", "role", TeamRoles, isByUnit: true),
                new ListOrder("Most roles", "role", TeamRoles, isByCount: true),
                new ListOrder("Most members", "member", one => ((TeamItem)one).MemberCount, isByCount: true)
            },
            [Mode.Role] = new[]
            {
                new ListOrder("By name"),
                new ListOrder("By business unit", isByUnit: true),
                new ListOrder("Most direct users", "direct user", one => ((RoleItem)one).UserCount, isByCount: true),
                new ListOrder("Most teams", "team", one => ((RoleItem)one).TeamCount, isByCount: true)
            }
        };

        /// <summary>The first one is where every list starts.</summary>
        public static IReadOnlyList<ListOrder> OrdersOf(Mode mode) => Orders[mode];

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

        /// <summary>The rows to pick from: every word is in the name or the business unit.</summary>
        public List<IRecord> Rows()
        {
            var words = MirrorModel.WordsIn(Find);
            var rows = Visible().Where(record => words.All(word => MirrorModel.Has(record.Name, word) || MirrorModel.Has(record.BusinessUnitName, word)));
            // The lists come by name, and sorting keeps that order for equal rows.
            if (Order.IsByUnit) rows = rows.OrderBy(record => record.BusinessUnitName, StringComparer.CurrentCultureIgnoreCase);
            else if (Order.IsByCount) rows = rows.OrderByDescending(Order.Count);
            return rows.ToList();
        }

        /// <summary>What a row says beside its name.</summary>
        public string NoteOf(IRecord record) => string.Join(", ", new[]
        {
            record.BusinessUnitName, record is UserItem user && user.IsDisabled ? "disabled" : "", Order.Count == null ? "" : Text.Plural(Order.Count(record), Order.Noun)
        }.Where(text => !string.IsNullOrEmpty(text)));
    }
}
