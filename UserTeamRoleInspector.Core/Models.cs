using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    public enum AssignmentSource
    {
        Direct,
        Team
    }

    public class Assignment
    {
        public Guid RoleId { get; set; }
        public string RoleName { get; set; }

        public Guid RoleBusinessUnitId { get; set; }
        public string RoleBusinessUnitName { get; set; }

        public AssignmentSource Source { get; set; }

        public Guid? SourceTeamId { get; set; }
        public string SourceTeamName { get; set; }

        public Guid? TeamBusinessUnitId { get; set; }
        public string TeamBusinessUnitName { get; set; }

        public string SourceLabel => Source == AssignmentSource.Direct ? "Direct" : SourceTeamName;
    }

    public class UserRoleInspectionResult
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; }
        public bool IsDisabled { get; set; }

        public Guid HomeBusinessUnitId { get; set; }
        public string HomeBusinessUnitName { get; set; }

        public List<Assignment> Assignments { get; set; } = new List<Assignment>();
    }

    public class UserItem : IRecord
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsDisabled { get; set; }
        public string SignInName { get; set; }

        public int DirectCount { get; set; }
        public int TeamCount { get; set; }
    }

    public class TeamItem : IRecord
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }
        public bool IsAgentTeam { get; set; }
        public bool IsGroupTeam { get; set; }
        public bool IsAccessTeam { get; set; }

        public int RoleCount { get; set; }
        public int MemberCount { get; set; }
    }

    public class TeamRoleItem
    {
        public Guid RoleId { get; set; }
        public string RoleName { get; set; }
        public Guid RoleBusinessUnitId { get; set; }
        public string RoleBusinessUnitName { get; set; }
    }

    public class TeamMemberItem
    {
        public Guid UserId { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsDisabled { get; set; }
    }

    public class SolutionItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
    }

    public class RoleItem : IRecord
    {
        public Guid Id { get; set; }
        public Guid RootId { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }

        public IReadOnlyList<SolutionItem> Solutions { get; set; }

        public int UserCount { get; set; }
        public int TeamCount { get; set; }
    }

    public class RoleTeamItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }
        public bool IsGroupTeam { get; set; }
        public List<TeamMemberItem> Members { get; set; } = new List<TeamMemberItem>();
    }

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

    public class BusinessUnitItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid? ParentId { get; set; }
        public string ParentName { get; set; }
        public bool IsDisabled { get; set; }
        public int Level { get; set; }
    }

    public class TeamDetailResult
    {
        public Guid TeamId { get; set; }
        public string TeamName { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsGroupTeam { get; set; }

        public List<TeamRoleItem> Roles { get; set; } = new List<TeamRoleItem>();
        public List<TeamMemberItem> Members { get; set; } = new List<TeamMemberItem>();
    }
}
