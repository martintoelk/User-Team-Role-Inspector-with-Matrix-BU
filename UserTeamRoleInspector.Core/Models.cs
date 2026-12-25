using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    /// <summary>Which path an Assignment came through. See CONTEXT.md's "Source".</summary>
    public enum AssignmentSource
    {
        Direct,
        Team
    }

    /// <summary>
    /// One row in the inspector's results: a Direct Assignment or a Team-Derived Assignment
    /// (CONTEXT.md). Two Assignments are distinct even if they name the same Role, as long as
    /// their source differs.
    /// </summary>
    public class Assignment
    {
        public Guid RoleId { get; set; }
        public string RoleName { get; set; }

        /// <summary>The business unit that owns this specific role instance, independent of the
        /// user's or team's own business unit under the modernized model.</summary>
        public Guid RoleBusinessUnitId { get; set; }
        public string RoleBusinessUnitName { get; set; }

        public AssignmentSource Source { get; set; }

        /// <summary>Null for Direct; the team the role was derived through for Team-Derived.</summary>
        public Guid? SourceTeamId { get; set; }
        public string SourceTeamName { get; set; }

        /// <summary>Null for Direct; the source team's own business unit for Team-Derived -
        /// a distinct axis from <see cref="RoleBusinessUnitId"/>.</summary>
        public Guid? TeamBusinessUnitId { get; set; }
        public string TeamBusinessUnitName { get; set; }

        /// <summary>"Direct" or the source team's name, for the grid's Source column.</summary>
        public string SourceLabel => Source == AssignmentSource.Direct ? "Direct" : SourceTeamName;
    }

    /// <summary>Everything the inspector shows for one selected user.</summary>
    public class UserRoleInspectionResult
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; }
        public bool IsDisabled { get; set; }

        /// <summary>The user's own business unit (systemuser.businessunitid) - context only,
        /// distinct from any Role Business Unit or Team Business Unit in the results.</summary>
        public Guid HomeBusinessUnitId { get; set; }
        public string HomeBusinessUnitName { get; set; }

        public List<Assignment> Assignments { get; set; } = new List<Assignment>();
    }

    /// <summary>One row in the user picker (CONTEXT.md's User Home Business Unit).</summary>
    public class UserItem : IRecord
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsDisabled { get; set; }
        /// <summary>Tells two people with the same name apart.</summary>
        public string SignInName { get; set; }

        /// <summary>Row counts matching what <see cref="TeamRoleInspectionService.GetAssignments"/>
        /// would return for this user (same role via two teams counts as two Team-Derived rows).</summary>
        public int DirectCount { get; set; }
        public int TeamCount { get; set; }
    }

    /// <summary>One row in the team picker.</summary>
    public class TeamItem : IRecord
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }
        /// <summary>Made for a Copilot Studio agent, going by its description.</summary>
        public bool IsAgentTeam { get; set; }
        /// <summary>Whether Microsoft Entra ID decides who its members are.</summary>
        public bool IsGroupTeam { get; set; }
        /// <summary>Access teams can't hold roles.</summary>
        public bool IsAccessTeam { get; set; }

        /// <summary>Row counts matching <see cref="TeamRoleInspectionService.GetTeamDetail"/>'s
        /// Roles/Members lists for this team.</summary>
        public int RoleCount { get; set; }
        public int MemberCount { get; set; }
    }

    /// <summary>A role held by a team (<c>teamroles</c>), with the role's own Business Unit -
    /// the team-mode counterpart of a Direct <see cref="Assignment"/>.</summary>
    public class TeamRoleItem
    {
        public Guid RoleId { get; set; }
        public string RoleName { get; set; }
        public Guid RoleBusinessUnitId { get; set; }
        public string RoleBusinessUnitName { get; set; }
    }

    /// <summary>A user who belongs to a team (<c>teammembership</c>), or has a role directly (<c>systemuserroles</c>).</summary>
    public class TeamMemberItem
    {
        public Guid UserId { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsDisabled { get; set; }
    }

    /// <summary>One row in the role picker. Every business unit's copy of a role is a role of its own.</summary>
    public class SolutionItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
    }

    public class RoleItem : IRecord
    {
        public Guid Id { get; set; }
        /// <summary>The same for all copies of a role.</summary>
        public Guid RootId { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }

        /// <summary>The solutions it is in, without the Default one. Null if they could not be read.</summary>
        public IReadOnlyList<SolutionItem> Solutions { get; set; }

        /// <summary>Users who have it directly.</summary>
        public int UserCount { get; set; }
        public int TeamCount { get; set; }
    }

    /// <summary>A team that has the selected role, and so gives it to its members.</summary>
    public class RoleTeamItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }
        /// <summary>Whether Microsoft Entra ID decides who its members are.</summary>
        public bool IsGroupTeam { get; set; }
        public List<TeamMemberItem> Members { get; set; } = new List<TeamMemberItem>();
    }

    /// <summary>Everything the inspector shows for one selected role: who has it, directly and through which teams.</summary>
    public class RoleDetailResult
    {
        public Guid RoleId { get; set; }
        public string RoleName { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }

        public List<TeamMemberItem> Users { get; set; } = new List<TeamMemberItem>();
        public List<RoleTeamItem> Teams { get; set; } = new List<RoleTeamItem>();

        /// <summary>Everybody who has the role, once, however many ways they have it.</summary>
        public List<TeamMemberItem> AllUsers() =>
            Users.Concat(Teams.SelectMany(t => t.Members)).GroupBy(u => u.UserId).Select(g => g.First()).ToList();
    }

    /// <summary>A business unit and where it stands in the tree.</summary>
    public class BusinessUnitItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        /// <summary>Also set if the caller may not read the parent.</summary>
        public Guid? ParentId { get; set; }
        public string ParentName { get; set; }
        public bool IsDisabled { get; set; }
        /// <summary>1 at the top.</summary>
        public int Level { get; set; }
    }

    /// <summary>Everything the inspector shows for one selected team: its own roles and its
    /// member users. The team-mode counterpart of <see cref="UserRoleInspectionResult"/>.</summary>
    public class TeamDetailResult
    {
        public Guid TeamId { get; set; }
        public string TeamName { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        /// <summary>Whether Microsoft Entra ID decides who its members are.</summary>
        public bool IsGroupTeam { get; set; }

        public List<TeamRoleItem> Roles { get; set; } = new List<TeamRoleItem>();
        public List<TeamMemberItem> Members { get; set; } = new List<TeamMemberItem>();
    }
}
