using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace UserTeamRoleInspector.Core
{
    /// <summary>What is looked at: one kind of record, and one list of them.</summary>
    public enum Mode
    {
        User,
        Team,
        Role
    }

    /// <summary>A record in one of the lists.</summary>
    public interface IRecord
    {
        Guid Id { get; }
        string Name { get; }
        string BusinessUnitName { get; }
    }

    /// <summary>A record that can be looked at next.</summary>
    public sealed class Target
    {
        public Target(Mode mode, Guid id, string name)
        {
            Mode = mode;
            Id = id;
            Name = name;
        }

        public Mode Mode { get; }
        public Guid Id { get; }
        public string Name { get; }
    }

    /// <summary>One role, or one user who has it.</summary>
    public sealed class AnswerRow
    {
        public AnswerRow(Target opens, string businessUnitName, bool isDisabled = false)
        {
            Opens = opens;
            BusinessUnitName = businessUnitName ?? "";
            IsDisabled = isDisabled;
        }

        /// <summary>The row turns the question around.</summary>
        public Target Opens { get; }
        public string Name => Opens.Name ?? "";
        public string BusinessUnitName { get; }
        public bool IsDisabled { get; }
        /// <summary>The other ways to the same role or user, such as "also direct".</summary>
        public string Also { get; internal set; } = "";
    }

    /// <summary>Says where the rows below it come from.</summary>
    public sealed class AnswerGroup
    {
        public AnswerGroup(string title, string about, IEnumerable<AnswerRow> rows, Target opens = null)
        {
            Title = title;
            About = about;
            Rows = rows.ToList();
            Opens = opens;
        }

        public string Title { get; }
        public string About { get; }
        /// <summary>The team, if they come through one.</summary>
        public Target Opens { get; }
        public IReadOnlyList<AnswerRow> Rows { get; }
    }

    /// <summary>One line of the list: a group, a row in it, or neither if the group is empty.</summary>
    public sealed class AnswerLine
    {
        public AnswerLine(AnswerGroup group, AnswerRow row = null, int count = 0, bool isNone = false)
        {
            Group = group;
            Row = row;
            Count = count;
            IsNone = isNone;
        }

        public AnswerGroup Group { get; }
        public AnswerRow Row { get; }
        /// <summary>How many rows of the group are shown.</summary>
        public int Count { get; }
        public bool IsNone { get; }

        /// <summary>Where Enter or a click goes. Null: nowhere.</summary>
        public Target Opens => Row != null ? Row.Opens : IsNone ? null : Group.Opens;

        public string Name => Row != null ? Row.Name : IsNone ? "None" : Group.Title;

        /// <summary>The whole line in words. A screen reader reads one at a time, so a row also says where it comes from.</summary>
        public string Spoken => string.Join(", ", (Row != null
            ? new[] { Row.Name, Row.IsDisabled ? "disabled" : "", Row.Also, Row.BusinessUnitName.Length > 0 ? "business unit " + Row.BusinessUnitName : "", Group.Title }
            : IsNone ? new[] { "None", Group.Title }
            : new[] { Group.Title, Count.ToString("N0"), Group.About, Group.Opens != null ? "Enter shows this team" : "" }).Where(text => text.Length > 0));
    }

    /// <summary>
    /// Everything about one record, in sentences and in groups that say where it comes from. Made at once from what was
    /// read, so there is never half an answer. The Power Platform ToolBox version has the same in src/domain/answer.ts.
    /// </summary>
    public sealed class Answer
    {
        private Answer(Mode mode, IRecord item)
        {
            Target = new Target(mode, item.Id, item.Name);
        }

        public Target Target { get; }

        /// <summary>The answer in one sentence.</summary>
        public string Sentence { get; private set; }
        /// <summary>The facts below the sentence.</summary>
        public string Facts { get; private set; }
        public IReadOnlyList<AnswerGroup> Groups { get; private set; }
        /// <summary>What Dataverse doesn't know about the members of Microsoft Entra groups. Empty if it doesn't matter.</summary>
        public string EntraNote { get; private set; } = "";
        /// <summary>Only roles the record holds itself. Those through teams come with the membership of the team.</summary>
        public IReadOnlyList<Guid> OwnRoles { get; private set; } = new Guid[0];
        /// <summary>Where the list counted something else than what was read. Empty if it all agrees.</summary>
        public string Differences { get; private set; }
        /// <summary>For the tree of business units.</summary>
        public Marks Marks { get; private set; }

        public static Answer Of(UserItem item, UserRoleInspectionResult result)
        {
            var direct = result.Assignments.Where(a => a.Source == AssignmentSource.Direct).ToList();
            var derived = result.Assignments.Where(a => a.Source == AssignmentSource.Team).ToList();
            AnswerRow Row(Assignment a) => RoleRow(a.RoleId, a.RoleName, a.RoleBusinessUnitId, a.RoleBusinessUnitName, result.HomeBusinessUnitId);
            // A role in several ways is one thing in the tree.
            var held = result.Assignments.GroupBy(a => a.RoleId).Select(same => new Held(new Target(Mode.Role, same.Key, same.First().RoleName),
                Marks.Ways(same.Any(a => a.Source == AssignmentSource.Direct), same.Where(a => a.Source == AssignmentSource.Team).Select(a => a.SourceTeamName)),
                same.First().RoleBusinessUnitId, same.First().RoleBusinessUnitName)).ToList();
            return new Answer(Mode.User, item)
            {
                Sentence = $"{result.UserName} has {Text.Plural(direct.Count + derived.Count, "role")}",
                Facts = $"{(result.IsDisabled ? "This user is disabled. " : "")}{Text.Plural(direct.Count, "direct role")}, {derived.Count:N0} through teams. Business unit: {result.HomeBusinessUnitName}.",
                Groups = WithOtherWays(new[] { new AnswerGroup("Direct roles", "", direct.Select(Row)) }
                    .Concat(derived.GroupBy(a => a.SourceTeamId).Select(team => ThroughTeam(team.Key ?? Guid.Empty, team.First().SourceTeamName, team.First().TeamBusinessUnitName, team.Select(Row))))),
                EntraNote = "Roles from Microsoft Entra group teams only show up after the user has signed in to this environment since joining the group. After leaving a group, they stay until the next sign-in.",
                OwnRoles = direct.Select(a => a.RoleId).Distinct().ToList(),
                Differences = Compare(("Direct", item.DirectCount, direct.Count), ("Through teams", item.TeamCount, derived.Count)),
                Marks = new Marks(Mode.User, result.HomeBusinessUnitId, result.HomeBusinessUnitName, held, held.Count < result.Assignments.Count)
            };
        }

        public static Answer Of(TeamItem item, TeamDetailResult result) => new Answer(Mode.Team, item)
        {
            Sentence = $"{result.TeamName} has {Text.Plural(result.Roles.Count, "role")} and {Text.Plural(result.Members.Count, "member")}",
            Facts = $"Every member gets these roles. Business unit: {result.BusinessUnitName}.",
            Groups = new[]
            {
                new AnswerGroup("Roles of the team", "", result.Roles.Select(r => RoleRow(r.RoleId, r.RoleName, r.RoleBusinessUnitId, r.RoleBusinessUnitName, result.BusinessUnitId))),
                new AnswerGroup("Members", "", result.Members.Select(UserRow))
            },
            EntraNote = result.IsGroupTeam ? "Microsoft Entra group team: members" + EntraMembers : "",
            OwnRoles = result.Roles.Select(r => r.RoleId).Distinct().ToList(),
            Differences = Compare(("Roles", item.RoleCount, result.Roles.Count), ("Members", item.MemberCount, result.Members.Count)),
            Marks = new Marks(Mode.Team, result.BusinessUnitId, result.BusinessUnitName,
                result.Roles.Select(r => new Held(new Target(Mode.Role, r.RoleId, r.RoleName), "", r.RoleBusinessUnitId, r.RoleBusinessUnitName)))
        };

        /// <param name="roles">The whole list, for the other copies of this role.</param>
        public static Answer Of(RoleItem item, RoleDetailResult result, IReadOnlyCollection<RoleItem> roles)
        {
            var holders = result.AllUsers();
            var direct = new HashSet<Guid>(result.Users.Select(user => user.UserId));
            var through = result.Teams.SelectMany(team => team.Members.Select(user => (user.UserId, team.Name))).ToLookup(each => each.UserId, each => each.Name);
            return new Answer(Mode.Role, item)
            {
                Sentence = $"{Text.Plural(holders.Count, "user")} {(holders.Count == 1 ? "has" : "have")} {result.RoleName}",
                Facts = $"{Ways(result, holders)}Business unit of the role: {result.BusinessUnitName}. {OtherCopies(roles, item)}".TrimEnd(),
                Groups = WithOtherWays(new[] { new AnswerGroup("Users with this role directly", "", result.Users.Select(UserRow)) }
                    .Concat(result.Teams.Select(team => ThroughTeam(team.Id, team.Name, $"{team.BusinessUnitName}, {team.TeamType}", team.Members.Select(UserRow))))),
                EntraNote = result.Teams.Any(team => team.IsGroupTeam) ? "Members of Microsoft Entra group teams" + EntraMembers : "",
                Differences = Compare(("Direct users", item.UserCount, result.Users.Count), ("Teams", item.TeamCount, result.Teams.Count)),
                Marks = new Marks(Mode.Role, result.BusinessUnitId, result.BusinessUnitName,
                    result.Teams.Select(team => new Held(new Target(Mode.Team, team.Id, team.Name), $"Team with {Text.Plural(team.Members.Count, "member")}", team.BusinessUnitId, team.BusinessUnitName))
                        .Concat(holders.Select(user => new Held(new Target(Mode.User, user.UserId, user.Name), Marks.Ways(direct.Contains(user.UserId), through[user.UserId]), user.BusinessUnitId, user.BusinessUnitName, user.IsDisabled))))
            };
        }

        private const string EntraMembers = " only show up once they have used this environment, and people who left the group can still be listed.";

        private static AnswerRow RoleRow(Guid id, string name, Guid unitId, string unit, Guid homeId) =>
            new AnswerRow(new Target(Mode.Role, id, name), unit + (unitId == homeId ? " (own)" : ""));

        private static AnswerRow UserRow(TeamMemberItem user) =>
            new AnswerRow(new Target(Mode.User, user.UserId, user.Name), user.BusinessUnitName, user.IsDisabled);

        private static AnswerGroup ThroughTeam(Guid id, string name, string about, IEnumerable<AnswerRow> rows) =>
            new AnswerGroup("Through team " + name, about ?? "", rows, new Target(Mode.Team, id, name));

        /// <summary>
        /// Goes by the id: roles and people can share a name. Doesn't say that one way is enough, because a role through a
        /// team can give less.
        /// </summary>
        private static IReadOnlyList<AnswerGroup> WithOtherWays(IEnumerable<AnswerGroup> all)
        {
            var groups = all.ToList();
            var ways = groups.SelectMany(group => group.Rows.Select(row => (row.Opens.Id, Group: group))).ToLookup(each => each.Id, each => each.Group);
            foreach (var group in groups)
            foreach (var row in group.Rows)
            {
                var others = ways[row.Opens.Id].Where(other => other != group).Select(other => other.Opens == null ? "direct" : "through team " + other.Opens.Name).ToList();
                row.Also = others.Count == 0 ? "" : "also " + (others.Count > 2 ? $"{others[0]} and {others.Count - 1:N0} other ways" : string.Join(" and ", others));
            }
            return groups;
        }

        /// <summary>How the users get the role, because the groups can show one user several times.</summary>
        private static string Ways(RoleDetailResult result, List<TeamMemberItem> holders)
        {
            var disabled = holders.Count(user => user.IsDisabled);
            var derived = result.Teams.SelectMany(team => team.Members).Select(user => user.UserId).Distinct().Count();
            return (result.Users.Count + result.Teams.Count == 0 ? "" : $"{result.Users.Count:N0} directly, {derived:N0} through {Text.Plural(result.Teams.Count, "team")}. ")
                + (disabled == 0 ? "" : $"{disabled:N0} of them {(disabled == 1 ? "is" : "are")} disabled. ");
        }

        /// <summary>
        /// Every business unit has its own copy of a role, and only one of them is shown. So a short list of holders
        /// must not look as if nobody else had the role. Empty if there are no other copies.
        /// </summary>
        private static string OtherCopies(IEnumerable<RoleItem> roles, RoleItem role)
        {
            var others = roles.Where(other => other.RootId == role.RootId && other.Id != role.Id).ToList();
            var used = others.Count(other => other.UserCount + other.TeamCount > 0);
            return others.Count == 0 ? ""
                : $"Not counted: {others.Count:N0} {(others.Count == 1 ? "copy" : "copies")} of this role in other business units, "
                    + (used == 0 ? "which nobody has." : used < others.Count ? $"{used:N0} of them in use." : others.Count == 1 ? "in use." : "all in use.");
        }

        private static string Compare(params (string Label, int Listed, int Read)[] counts) =>
            string.Join("; ", counts.Where(each => each.Listed != each.Read).Select(each => $"{each.Label} {each.Listed:N0} in the list, {each.Read:N0} here"));

        /// <summary>The lines to show. A team that matches keeps all its rows.</summary>
        public List<AnswerLine> Lines(string find, bool byBusinessUnit, bool isDown)
        {
            var words = MirrorModel.WordsIn(find ?? "");
            var order = StringComparer.CurrentCultureIgnoreCase;
            string First(AnswerRow row) => byBusinessUnit ? row.BusinessUnitName : row.Name;
            var lines = new List<AnswerLine>();
            foreach (var group in Groups)
            {
                var found = group.Rows.Where(row => words.All(word => new[] { row.Name, row.BusinessUnitName, row.Also, row.IsDisabled ? "disabled" : "", group.Title, group.About }.Any(text => MirrorModel.Has(text, word))));
                var rows = Desk.Sorted(found, First, isDown).ThenBy(row => row.Name, order).ThenBy(row => row.BusinessUnitName, order).ToList();
                if (rows.Count == 0 && words.Length > 0) continue;
                lines.Add(new AnswerLine(group, count: rows.Count));
                if (rows.Count == 0) lines.Add(new AnswerLine(group, isNone: true));
                lines.AddRange(rows.Select(row => new AnswerLine(group, row)));
            }
            return lines;
        }
    }
}
