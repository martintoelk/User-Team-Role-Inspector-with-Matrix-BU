using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    public enum CardPillStyle
    {
        /// <summary>A business unit that isn't the selected record's own.</summary>
        Neutral,
        /// <summary>The business unit the selected user/team themselves belong to.</summary>
        Home,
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
        /// <summary>At the end of a band. Counts assignments, not deduplicated entry rows, so it keeps
        /// matching the counts in the header.</summary>
        public int Count { get; private set; }
        public IList<CardPill> Pills { get; private set; }
        /// <summary>How many steps an entry is moved to the right, for a tree.</summary>
        public int Indent { get; private set; }
        /// <summary>The whole row in words, for a screen reader. It reads one row at a time, so an
        /// entry also says where the role comes from.</summary>
        public string Spoken { get; private set; }

        private static readonly CardPill[] NoPills = new CardPill[0];

        public static CardRow Section(string title, string meta, int count) =>
            new CardRow
            {
                Kind = CardRowKind.Section,
                Title = title,
                Meta = meta,
                Count = count,
                Pills = NoPills,
                Spoken = Join(title, meta, count.ToString())
            };

        public static CardRow Entry(string title, IList<CardPill> pills, string spoken, int indent = 0) =>
            new CardRow { Kind = CardRowKind.Entry, Indent = indent, Title = title, Pills = pills ?? NoPills, Spoken = spoken };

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

            var rows = new List<CardRow> { CardRow.Section("Direct roles", null, direct.Count) };
            if (direct.Count == 0)
                rows.Add(CardRow.Note("None"));
            AddRoles(rows, direct.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName, "direct");

            if (teams.Count == 0)
            {
                rows.Add(CardRow.Section("Roles through teams", null, 0));
                rows.Add(CardRow.Note("None"));
            }
            foreach (var team in teams)
            {
                var source = "Through team " + team.Key.SourceTeamName;
                rows.Add(CardRow.Section(source, team.Key.TeamBusinessUnitName, team.Count()));
                AddRoles(rows, team.Select(a => (a.RoleName, a.RoleBusinessUnitName)), result.HomeBusinessUnitName,
                    "through team " + team.Key.SourceTeamName);
            }
            rows.Add(CardRow.Note("Roles from Microsoft Entra group teams only show up after the user has signed in to this environment since joining the group. After leaving a group, they stay until the next sign-in."));
            return rows;
        }

        /// <summary>The team's own roles, then its members.</summary>
        public static List<CardRow> ForTeam(TeamDetailResult result)
        {
            var rows = new List<CardRow> { CardRow.Section("Roles of the team", null, result.Roles.Count) };
            if (result.Roles.Count == 0)
                rows.Add(CardRow.Note("None"));
            AddRoles(rows, result.Roles.Select(r => (r.RoleName, r.RoleBusinessUnitName)), result.BusinessUnitName, null);

            rows.Add(CardRow.Section("Members", null, result.Members.Count));
            if (result.Members.Count == 0)
                rows.Add(CardRow.Note("None"));
            for (var i = 0; i < result.Members.Count; i++)
            {
                var member = result.Members[i];
                var pills = member.IsDisabled ? new[] { new CardPill("Disabled", CardPillStyle.Alert) } : null;
                rows.Add(CardRow.Entry(member.Name, pills, CardRow.Join(member.Name, member.IsDisabled ? "disabled" : null)));
            }
            if (result.IsGroupTeam) rows.Add(CardRow.Note("Microsoft Entra group team: members only show up once they have used this environment, and people who left the group can still be listed."));
            return rows;
        }

        /// <summary>The users who have the role directly, then a band per team with its members.</summary>
        public static List<CardRow> ForRole(RoleDetailResult result)
        {
            var rows = new List<CardRow>
            {
                CardRow.Section("Users with this role directly", null, result.Users.Count)
            };
            if (result.Users.Count == 0) rows.Add(CardRow.Note("None"));
            AddUsers(result.Users, "direct");

            if (result.Teams.Count == 0)
            {
                rows.Add(CardRow.Section("Users through teams", null, 0));
                rows.Add(CardRow.Note("None"));
            }
            foreach (var team in result.Teams)
            {
                rows.Add(CardRow.Section("Through team " + team.Name, $"{team.BusinessUnitName}, {team.TeamType}", team.Members.Count));
                if (team.Members.Count == 0) rows.Add(CardRow.Note("None"));
                AddUsers(team.Members, "through team " + team.Name);
            }
            if (result.Teams.Any(t => t.IsGroupTeam)) rows.Add(CardRow.Note("Members of Microsoft Entra group teams only show up once they have used this environment, and people who left the group can still be listed."));
            return rows;

            void AddUsers(List<TeamMemberItem> users, string source)
            {
                for (var i = 0; i < users.Count; i++)
                {
                    var pills = new List<CardPill> { new CardPill(users[i].BusinessUnitName, CardPillStyle.Neutral) };
                    if (users[i].IsDisabled) pills.Insert(0, new CardPill("Disabled", CardPillStyle.Alert));
                    rows.Add(CardRow.Entry(users[i].Name, pills,
                        CardRow.Join(users[i].Name, source, "business unit " + users[i].BusinessUnitName, users[i].IsDisabled ? "disabled" : null)));
                }
            }
        }

        /// <summary>How many different users have the role, because the bands can show one several times.</summary>
        public static string Holders(RoleDetailResult result)
        {
            var all = result.AllUsers();
            var disabled = all.Count(u => u.IsDisabled);
            var derived = result.Teams.SelectMany(t => t.Members).Select(m => m.UserId).Distinct().Count();
            return $"{Count(all.Count, "user has", "users have")} this role"
                + (all.Count + result.Teams.Count == 0 ? "" : $": {result.Users.Count:N0} directly, {derived:N0} through {Count(result.Teams.Count, "team", "teams")}")
                + (disabled == 0 ? "." : $". {Count(disabled, "of them is", "of them are")} disabled.");
        }

        /// <summary>
        /// Every business unit has its own copy of a role, and only one of them is shown. So a short list of holders
        /// must not look as if nobody else had the role. Empty if there are no other copies.
        /// </summary>
        public static string OtherCopies(IList<RoleItem> roles, Guid roleId)
        {
            var root = roles.FirstOrDefault(r => r.Id == roleId)?.RootId;
            var others = roles.Where(r => r.RootId == root && r.Id != roleId).ToList();
            var used = others.Count(r => r.UserCount + r.TeamCount > 0);
            return others.Count == 0 ? ""
                : $"Not counted: {Count(others.Count, "copy", "copies")} of this role in other business units, "
                    + (used == 0 ? "which nobody has." : used == others.Count ? others.Count == 1 ? "in use." : "all in use." : $"{used:N0} of them in use.");
        }

        public static string Count(int count, string one, string many) => $"{count:N0} {(count == 1 ? one : many)}";

        /// <summary>The business units as a tree, marked with the user's own one and the roles that belong to each.</summary>
        public static List<CardRow> HierarchyForUser(IList<BusinessUnitItem> units, UserRoleInspectionResult result) =>
            Hierarchy(units, "User's business unit", result.HomeBusinessUnitId, result.HomeBusinessUnitName, RolesBelong, RolesReach,
                result.Assignments.OrderBy(a => a.Source).Select(a => (a.RoleBusinessUnitId, a.RoleBusinessUnitName, a.Source == AssignmentSource.Direct
                    ? new CardPill(a.RoleName + " (direct)", CardPillStyle.Neutral)
                    : new CardPill(a.RoleName + " (through team)", CardPillStyle.Neutral))));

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
                    .Concat(result.Teams.Select(t => (t.BusinessUnitId, t.BusinessUnitName, new CardPill("Team: " + t.Name, CardPillStyle.Neutral)))));

        /// <summary>The business units as a tree, for when nothing is selected.</summary>
        public static List<CardRow> Hierarchy(IList<BusinessUnitItem> units) =>
            units.Select(unit => TreeRow(unit, new CardPill[0])).ToList();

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

            rows.AddRange(units.Select(unit => TreeRow(unit,
                (unit.Id == homeId ? new[] { new CardPill(homeText, CardPillStyle.Home) } : new CardPill[0])
                    // The same role through two teams is one pill.
                    .Concat(roles[unit.Id].Select(h => h.Pill).Distinct()))));
            return rows;
        }

        /// <summary>From this level on the row says it, because the indent can have reached its limit.</summary>
        private const int DeepLevel = 8;

        private static CardRow TreeRow(BusinessUnitItem unit, IEnumerable<CardPill> marks)
        {
            var pills = new List<CardPill>();
            if (unit.Level >= DeepLevel) pills.Add(new CardPill("Level " + unit.Level, CardPillStyle.Neutral));
            if (unit.Level == 1 && unit.ParentId != null) pills.Add(new CardPill("Parent not readable", CardPillStyle.Alert));
            if (unit.IsDisabled) pills.Add(new CardPill("Disabled", CardPillStyle.Alert));
            pills.AddRange(marks);
            var spoken = CardRow.Join(unit.Name, unit.Level < DeepLevel ? "level " + unit.Level : null, string.Join(", ", pills.Select(p => p.Text)));
            return CardRow.Entry(unit.Name, pills, spoken, unit.Level - 1);
        }

        // The pill of the record's own business unit says so in words as well as in colour.
        private static void AddRoles(List<CardRow> rows, IEnumerable<(string Role, string BusinessUnit)> roles, string own, string source)
        {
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
                rows.Add(CardRow.Entry(role.Key, pills, spoken));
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
