using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    public enum PillStyle
    {
        /// <summary>A business unit that isn't the selected record's own.</summary>
        Neutral,
        /// <summary>The business unit the selected user/team themselves belong to.</summary>
        Home,
        /// <summary>Something the reader should notice - today only "disabled".</summary>
        Alert
    }

    public struct Pill
    {
        public readonly string Text;
        public readonly PillStyle Style;

        public Pill(string text, PillStyle style)
        {
            Text = text ?? string.Empty;
            Style = style;
        }
    }

    public enum RowKind
    {
        Entry,
        Note
    }

    /// <summary>
    /// One row of the hierarchy: a business unit with its labels, or a muted note.
    /// </summary>
    public class HierarchyRow
    {
        public RowKind Kind { get; private set; }
        public string Title { get; private set; }
        public IList<Pill> Pills { get; private set; }
        /// <summary>How many steps an entry is moved to the right, for a tree.</summary>
        public int Indent { get; private set; }
        /// <summary>The whole row in words, for a screen reader.</summary>
        public string Spoken { get; private set; }

        private static readonly Pill[] NoPills = new Pill[0];

        public static HierarchyRow Entry(string title, IList<Pill> pills, string spoken, int indent = 0) =>
            new HierarchyRow { Kind = RowKind.Entry, Indent = indent, Title = title, Pills = pills ?? NoPills, Spoken = spoken };

        public static HierarchyRow Note(string text) =>
            new HierarchyRow { Kind = RowKind.Note, Title = text, Pills = NoPills, Spoken = text };

        internal static string Join(params string[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));
    }

    /// <summary>The business units as a tree, and what belongs to each of them.</summary>
    public static class HierarchyRows
    {
        private static string Count(int count, string one, string many) => $"{count:N0} {(count == 1 ? one : many)}";

        /// <summary>The business units as a tree, marked with the user's own one and the roles that belong to each.</summary>
        public static List<HierarchyRow> ForUser(IList<BusinessUnitItem> units, UserRoleInspectionResult result) =>
            Tree(units, "User's business unit", result.HomeBusinessUnitId, result.HomeBusinessUnitName, RolesBelong, RolesReach,
                result.Assignments.OrderBy(a => a.Source).Select(a => (a.RoleBusinessUnitId, a.RoleBusinessUnitName, a.Source == AssignmentSource.Direct
                    ? new Pill(a.RoleName + " (direct)", PillStyle.Neutral)
                    : new Pill(a.RoleName + " (through team)", PillStyle.Neutral))));

        /// <summary>The business units as a tree, marked with the team's own one and the roles that belong to each.</summary>
        public static List<HierarchyRow> ForTeam(IList<BusinessUnitItem> units, TeamDetailResult result) =>
            Tree(units, "Team's business unit", result.BusinessUnitId, result.BusinessUnitName, RolesBelong, RolesReach,
                result.Roles.Select(r => (r.RoleBusinessUnitId, r.RoleBusinessUnitName, new Pill(r.RoleName, PillStyle.Neutral))));

        private const string RolesBelong = "Roles belong to";
        private const string RolesReach = " Depending on its access levels, a role can also reach others.";

        /// <summary>The business units as a tree, marked with the role's own one and where the users and teams are that have it.</summary>
        public static List<HierarchyRow> ForRole(IList<BusinessUnitItem> units, RoleDetailResult result) =>
            Tree(units, "Role's business unit", result.BusinessUnitId, result.BusinessUnitName, "Users and teams with this role are in", "",
                result.AllUsers().GroupBy(u => (u.BusinessUnitId, u.BusinessUnitName))
                    .Select(g => (g.Key.BusinessUnitId, g.Key.BusinessUnitName, new Pill(Count(g.Count(), "user", "users"), PillStyle.Neutral)))
                    .Concat(result.Teams.Select(t => (t.BusinessUnitId, t.BusinessUnitName, new Pill("Team: " + t.Name, PillStyle.Neutral)))));

        /// <summary>The business units as a tree, for when nothing is selected.</summary>
        public static List<HierarchyRow> Tree(IList<BusinessUnitItem> units) =>
            units.Select(unit => TreeRow(unit, new Pill[0])).ToList();

        /// <summary>How many business units the summary names before it only counts the others.</summary>
        private const int MaxNamed = 5;

        /// <summary>
        /// Notes first, then one row per business unit. In a large tree the roles can be far away from each
        /// other, so the first note says where to look.
        /// </summary>
        private static List<HierarchyRow> Tree(IList<BusinessUnitItem> units, string homeText, Guid homeId, string homeName, string lead, string hint, IEnumerable<(Guid UnitId, string UnitName, Pill Pill)> held)
        {
            var roles = held.ToLookup(h => h.UnitId);
            var known = new HashSet<Guid>(units.Select(u => u.Id));
            var used = units.Where(u => roles.Contains(u.Id)).Select(u => u.Name).ToList();
            var rows = new List<HierarchyRow>
            {
                HierarchyRow.Note($"{lead} {used.Count} of {units.Count} business units"
                    + (used.Count == 0 ? "" : ": " + string.Join(", ", used.Take(MaxNamed)) + (used.Count > MaxNamed ? $" and {used.Count - MaxNamed} more" : ""))
                    + "." + hint)
            };

            // What the tree can't show has to be said, or it would look as if there were no such roles.
            var missing = roles.Where(r => !known.Contains(r.Key)).Select(r => r.First().UnitName)
                .Concat(known.Contains(homeId) ? new string[0] : new[] { homeName })
                .Distinct().OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (missing.Count > 0) rows.Add(HierarchyRow.Note("Not in this tree, because you may not read them or they are new: " + string.Join(", ", missing)));

            rows.AddRange(units.Select(unit => TreeRow(unit,
                (unit.Id == homeId ? new[] { new Pill(homeText, PillStyle.Home) } : new Pill[0])
                    // The same role through two teams is one pill.
                    .Concat(roles[unit.Id].Select(h => h.Pill).Distinct()))));
            return rows;
        }

        /// <summary>From this level on the row says it, because the indent can have reached its limit.</summary>
        private const int DeepLevel = 8;

        private static HierarchyRow TreeRow(BusinessUnitItem unit, IEnumerable<Pill> marks)
        {
            var pills = new List<Pill>();
            if (unit.Level >= DeepLevel) pills.Add(new Pill("Level " + unit.Level, PillStyle.Neutral));
            if (unit.Level == 1 && unit.ParentId != null) pills.Add(new Pill("Parent not readable", PillStyle.Alert));
            if (unit.IsDisabled) pills.Add(new Pill("Disabled", PillStyle.Alert));
            pills.AddRange(marks);
            var spoken = HierarchyRow.Join(unit.Name, unit.Level < DeepLevel ? "level " + unit.Level : null, string.Join(", ", pills.Select(p => p.Text)));
            return HierarchyRow.Entry(unit.Name, pills, spoken, unit.Level - 1);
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
