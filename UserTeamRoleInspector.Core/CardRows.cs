using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    /// <summary>Which of the two palettes a band and its badge use. Matches the counts in the detail
    /// header: blue is the record's own (direct roles / team roles), green is what comes through
    /// someone else (roles through teams / team members).</summary>
    public enum CardAccent
    {
        Own,
        Derived
    }

    public enum CardPillStyle
    {
        /// <summary>A business unit that isn't the selected record's own.</summary>
        Neutral,
        /// <summary>The business unit the selected user/team themselves belong to.</summary>
        Home,
        /// <summary>What comes through someone else, in the green of <see cref="CardAccent.Derived"/>.</summary>
        Derived,
        /// <summary>Something the reader should notice - today only "disabled".</summary>
        Alert
    }

    public struct CardPill
    {
        public readonly string Text;
        public readonly CardPillStyle Style;

        public CardPill(string text, CardPillStyle style)
        {
            Text = text ?? string.Empty;
            Style = style;
        }
    }

    public enum CardRowKind
    {
        Section,
        Entry,
        Note
    }

    /// <summary>
    /// One row in the card view: a section band, an entry (a role with its business-unit pills, or a
    /// team member), or a muted note.
    /// </summary>
    public class CardRow
    {
        public CardRowKind Kind { get; private set; }
        public string Title { get; private set; }
        /// <summary>Dim text after a band's title.</summary>
        public string Meta { get; private set; }
        /// <summary>Band badge. Counts assignments, not deduplicated entry rows, so it keeps
        /// matching the counts in the header.</summary>
        public int Count { get; private set; }
        public CardAccent Accent { get; private set; }
        public IList<CardPill> Pills { get; private set; }
        /// <summary>Set by the builder, not by painting: zebra striping has to survive rows of
        /// differing heights, so the parity is decided per section when the rows are made.</summary>
        public bool Alternate { get; private set; }
        /// <summary>How many steps an entry is moved to the right, for a tree.</summary>
        public int Indent { get; private set; }
        /// <summary>The whole row in words, for a screen reader. It reads one row at a time, so an
        /// entry also says where the role comes from.</summary>
        public string Spoken { get; private set; }

        private static readonly CardPill[] NoPills = new CardPill[0];

        public static CardRow Section(string title, string meta, int count, CardAccent accent) =>
            new CardRow
            {
                Kind = CardRowKind.Section,
                Title = title,
                Meta = meta,
                Count = count,
                Accent = accent,
                Pills = NoPills,
                Spoken = Join(title, meta, count.ToString())
            };

        public static CardRow Entry(string title, IList<CardPill> pills, string spoken, bool alternate, int indent = 0) =>
            new CardRow { Kind = CardRowKind.Entry, Indent = indent, Title = title, Pills = pills ?? NoPills, Spoken = spoken, Alternate = alternate };

        public static CardRow Note(string text) =>
            new CardRow { Kind = CardRowKind.Note, Title = text, Pills = NoPills, Spoken = text };

        internal static string Join(params string[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));
    }

    /// <summary>Turns what was read about a user, team or role into the rows of the card view.</summary>
    public static class CardRows
    {
        /// <summary>A band for the direct roles and one per team, each with one entry per role name. A
        /// role held in three business units is one row with three pills, not three rows.</summary>
        public static List<CardRow> ForUser(UserRoleInspectionResult result)
        {
            var direct = result.Assignments.Where(a => a.Source == AssignmentSource.Direct).ToList();
            var teams = result.Assignments
                .Where(a => a.Source == AssignmentSource.Team)
                .GroupBy(a => (a.SourceTeamName, a.TeamBusinessUnitName))
                .ToList();

            var rows = new List<CardRow> { CardRow.Section("Direct roles", null, direct.Count, CardAccent.Own) };
            if (direct.Count == 0)
                rows.Add(CardRow.Note("No roles assigned directly to this user."));
            AddRoles(rows, direct.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName, "direct");

            if (teams.Count == 0)
            {
                rows.Add(CardRow.Section("Roles through teams", null, 0, CardAccent.Derived));
                rows.Add(CardRow.Note("This user is not a member of any team that holds roles."));
            }
            foreach (var team in teams)
            {
                var source = "Through team: " + team.Key.SourceTeamName;
                rows.Add(CardRow.Section(source, "Business unit: " + team.Key.TeamBusinessUnitName, team.Count(), CardAccent.Derived));
                AddRoles(rows, team.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName,
                    "through team " + team.Key.SourceTeamName);
            }
            return rows;
        }

        /// <summary>The team's own roles, then its members.</summary>
        public static List<CardRow> ForTeam(TeamDetailResult result)
        {
            var rows = new List<CardRow> { CardRow.Section("Team roles", null, result.Roles.Count, CardAccent.Own) };
            if (result.Roles.Count == 0)
                rows.Add(CardRow.Note("No roles are associated with this team."));
            AddRoles(rows, result.Roles.Select(r => (r.RoleName, r.RoleBusinessUnitName)), result.BusinessUnitName, null);

            rows.Add(CardRow.Section("Team members", null, result.Members.Count, CardAccent.Derived));
            if (result.Members.Count == 0)
                rows.Add(CardRow.Note("This team has no members."));
            for (var i = 0; i < result.Members.Count; i++)
            {
                var member = result.Members[i];
                var pills = member.IsDisabled ? new[] { new CardPill("disabled", CardPillStyle.Alert) } : null;
                rows.Add(CardRow.Entry(member.Name, pills, CardRow.Join(member.Name, member.IsDisabled ? "disabled" : null), i % 2 == 1));
            }
            return rows;
        }

        /// <summary>How many have the role, then the users who have it directly, and a band per team with its members.</summary>
        public static List<CardRow> ForRole(RoleDetailResult result)
        {
            var all = result.AllUsers();
            var disabled = all.Count(u => u.IsDisabled);
            var rows = new List<CardRow>
            {
                CardRow.Note($"{Count(all.Count, "user has", "users have")} this role"
                    + (all.Count == 0 ? "" : $": {result.Users.Count} directly, {result.Teams.SelectMany(t => t.Members).Select(m => m.UserId).Distinct().Count()} through teams")
                    + (disabled == 0 ? "." : $". {Count(disabled, "of them is", "of them are")} disabled.")),
                CardRow.Section("Users with this role directly", null, result.Users.Count, CardAccent.Own)
            };
            if (result.Users.Count == 0) rows.Add(CardRow.Note("No user has this role directly."));
            AddUsers(result.Users, "direct");

            if (result.Teams.Count == 0)
            {
                rows.Add(CardRow.Section("Users through teams", null, 0, CardAccent.Derived));
                rows.Add(CardRow.Note("No team has this role."));
            }
            foreach (var team in result.Teams)
            {
                rows.Add(CardRow.Section("Through team: " + team.Name, $"Business unit: {team.BusinessUnitName}, {team.TeamType}", team.Members.Count, CardAccent.Derived));
                if (team.Members.Count == 0) rows.Add(CardRow.Note("This team has no members."));
                AddUsers(team.Members, "through team " + team.Name);
            }
            return rows;

            void AddUsers(List<TeamMemberItem> users, string source)
            {
                for (var i = 0; i < users.Count; i++)
                {
                    var pills = new List<CardPill> { new CardPill(users[i].BusinessUnitName, CardPillStyle.Neutral) };
                    if (users[i].IsDisabled) pills.Insert(0, new CardPill("disabled", CardPillStyle.Alert));
                    rows.Add(CardRow.Entry(users[i].Name, pills,
                        CardRow.Join(users[i].Name, source, "business unit " + users[i].BusinessUnitName, users[i].IsDisabled ? "disabled" : null), i % 2 == 1));
                }
            }
        }

        private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

        /// <summary>The business units as a tree, marked with the user's own one and the roles that belong to each.</summary>
        public static List<CardRow> HierarchyForUser(IList<BusinessUnitItem> units, UserRoleInspectionResult result) =>
            Hierarchy(units, "User's business unit", result.HomeBusinessUnitId, result.HomeBusinessUnitName, RolesBelong, RolesReach,
                result.Assignments.OrderBy(a => a.Source).Select(a => (a.RoleBusinessUnitId, a.RoleBusinessUnitName, a.Source == AssignmentSource.Direct
                    ? new CardPill(a.RoleName + " (direct)", CardPillStyle.Neutral)
                    : new CardPill(a.RoleName + " (through team)", CardPillStyle.Derived))));

        /// <summary>The business units as a tree, marked with the team's own one and the roles that belong to each.</summary>
        public static List<CardRow> HierarchyForTeam(IList<BusinessUnitItem> units, TeamDetailResult result) =>
            Hierarchy(units, "Team's business unit", result.BusinessUnitId, result.BusinessUnitName, RolesBelong, RolesReach,
                result.Roles.Select(r => (r.RoleBusinessUnitId, r.RoleBusinessUnitName, new CardPill(r.RoleName, CardPillStyle.Neutral))));

        private const string RolesBelong = "Roles belong to";
        private const string RolesReach = " Depending on its access levels, a role can also reach others.";

        /// <summary>The business units as a tree, marked with the role's own one and where the users and teams are that have it.</summary>
        public static List<CardRow> HierarchyForRole(IList<BusinessUnitItem> units, RoleDetailResult result) =>
            Hierarchy(units, "Role's business unit", result.BusinessUnitId, result.BusinessUnitName, "Users and teams with this role are in", "",
                result.AllUsers().GroupBy(u => (u.BusinessUnitId, u.BusinessUnitName))
                    .Select(g => (g.Key.BusinessUnitId, g.Key.BusinessUnitName, new CardPill(Count(g.Count(), "user", "users"), CardPillStyle.Neutral)))
                    .Concat(result.Teams.Select(t => (t.BusinessUnitId, t.BusinessUnitName, new CardPill("Team: " + t.Name, CardPillStyle.Derived)))));

        /// <summary>The business units as a tree, for when nothing is selected.</summary>
        public static List<CardRow> Hierarchy(IList<BusinessUnitItem> units) =>
            units.Select((unit, i) => TreeRow(unit, i, new CardPill[0])).ToList();

        /// <summary>How many business units the summary names before it only counts the others.</summary>
        private const int MaxNamed = 5;

        /// <summary>
        /// Notes first, then one row per business unit. In a large tree the roles can be far away from each
        /// other, so the first note says where to look.
        /// </summary>
        private static List<CardRow> Hierarchy(IList<BusinessUnitItem> units, string homeText, Guid homeId, string homeName, string lead, string hint, IEnumerable<(Guid UnitId, string UnitName, CardPill Pill)> held)
        {
            var roles = held.ToLookup(h => h.UnitId);
            var known = new HashSet<Guid>(units.Select(u => u.Id));
            var used = units.Where(u => roles.Contains(u.Id)).Select(u => u.Name).ToList();
            var rows = new List<CardRow>
            {
                CardRow.Note($"{lead} {used.Count} of {units.Count} business units"
                    + (used.Count == 0 ? "" : ": " + string.Join(", ", used.Take(MaxNamed)) + (used.Count > MaxNamed ? $" and {used.Count - MaxNamed} more" : ""))
                    + "." + hint)
            };

            // What the tree can't show has to be said, or it would look as if there were no such roles.
            var missing = roles.Where(r => !known.Contains(r.Key)).Select(r => r.First().UnitName)
                .Concat(known.Contains(homeId) ? new string[0] : new[] { homeName })
                .Distinct().OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (missing.Count > 0) rows.Add(CardRow.Note("Not in this tree, because you may not read them or they are new: " + string.Join(", ", missing)));

            rows.AddRange(units.Select((unit, i) => TreeRow(unit, i,
                (unit.Id == homeId ? new[] { new CardPill(homeText, CardPillStyle.Home) } : new CardPill[0])
                    // The same role through two teams is one pill.
                    .Concat(roles[unit.Id].Select(h => h.Pill).Distinct()))));
            return rows;
        }

        /// <summary>From this level on the row says it, because the indent can have reached its limit.</summary>
        private const int DeepLevel = 8;

        private static CardRow TreeRow(BusinessUnitItem unit, int index, IEnumerable<CardPill> marks)
        {
            var pills = new List<CardPill>();
            if (unit.Level >= DeepLevel) pills.Add(new CardPill("level " + unit.Level, CardPillStyle.Neutral));
            if (unit.Level == 1 && unit.ParentId != null) pills.Add(new CardPill("parent not readable", CardPillStyle.Alert));
            if (unit.IsDisabled) pills.Add(new CardPill("disabled", CardPillStyle.Alert));
            pills.AddRange(marks);
            var spoken = CardRow.Join(unit.Name, unit.Level < DeepLevel ? "level " + unit.Level : null, string.Join(", ", pills.Select(p => p.Text)));
            return CardRow.Entry(unit.Name, pills, spoken, index % 2 == 1, unit.Level - 1);
        }

        // The pill of the record's own business unit says so in words as well as in blue.
        private static void AddRoles(List<CardRow> rows, IEnumerable<(string Role, string BusinessUnit)> roles, string own, string source)
        {
            var alternate = false;
            foreach (var role in roles.GroupBy(r => r.Role, StringComparer.OrdinalIgnoreCase))
            {
                var pills = role
                    .Select(r => r.BusinessUnit)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(bu => bu, StringComparer.OrdinalIgnoreCase)
                    .Select(bu => string.Equals(bu, own, StringComparison.OrdinalIgnoreCase)
                        ? new CardPill(bu + " (own)", CardPillStyle.Home)
                        : new CardPill(bu, CardPillStyle.Neutral))
                    .ToList();
                var spoken = CardRow.Join(role.Key, source,
                    (pills.Count == 1 ? "business unit " : "business units ") + string.Join(", ", pills.Select(p => p.Text)));
                rows.Add(CardRow.Entry(role.Key, pills, spoken, alternate));
                alternate = !alternate;
            }
        }
    }

    /// <summary>Where the keyboard goes in a list whose rows differ in height.</summary>
    public static class RowNavigation
    {
        /// <summary>The row to go to, <paramref name="by"/> rows away. Without a current row (-1) it is the first.</summary>
        public static int Step(int count, int current, int by) =>
            count == 0 ? -1 : current < 0 ? 0 : Math.Max(0, Math.Min(count - 1, current + by));

        /// <summary>The row about one screen away, but always at least one row further if there is one.</summary>
        public static int Page(IList<int> tops, int current, int viewHeight, bool down)
        {
            if (current < 0) return Step(tops.Count, current, 0);

            var target = Step(tops.Count, current, down ? 1 : -1);
            while (down ? target + 1 < tops.Count && tops[target + 1] - tops[current] < viewHeight
                        : target > 0 && tops[current] - tops[target - 1] < viewHeight)
                target += down ? 1 : -1;
            return target;
        }

        /// <summary>The scroll offset nearest to the current one that shows the row. A row taller than
        /// the view shows from its top.</summary>
        public static int OffsetToShow(int top, int height, int viewHeight, int offset) =>
            top < offset || height > viewHeight ? top : Math.Max(offset, top + height - viewHeight);
    }
}
