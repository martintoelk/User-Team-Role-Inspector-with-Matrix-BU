using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using UserTeamRoleInspector.Core.Entities;

namespace UserTeamRoleInspector.Core
{
    /// <summary>
    /// Given a systemuserid, returns every security role the user effectively holds - Direct and
    /// Team-Derived (CONTEXT.md) - one row per source. Depends only on IOrganizationService, so
    /// it can be exercised in a unit test against a fake service - no WinForms, no
    /// PluginControlBase/WorkAsync. Uses the early-bound entity classes under Generated/Entities
    /// (regenerate via `pac modelbuilder build` - see issue #3's resolution for the invocation).
    /// </summary>
    public class TeamRoleInspectionService
    {
        private readonly IOrganizationService _service;
        private readonly Func<bool> _isStopped;

        /// <param name="isStopped">Asked before every page. True ends the read.</param>
        public TeamRoleInspectionService(IOrganizationService service, Func<bool> isStopped = null)
        {
            _isStopped = isStopped ?? (() => false);
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        /// <summary>All users for the picker, ordered by name, with their Home Business Unit and
        /// disabled flag. Not filtered by disabled - the plugin shows all users and flags disabled
        /// ones (see CONTEXT.md / the map's "Not yet specified").</summary>
        public List<UserItem> RetrieveUsers()
        {
            var query = new QueryExpression(SystemUser.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.DomainName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(SystemUser.Fields.FullName, OrderType.Ascending);

            var list = new List<UserItem>();
            EntityCollection ec;
            do
            {
                if (_isStopped()) throw new OperationCanceledException();
                ec = _service.RetrieveMultiple(query);
                foreach (var u in ec.Entities.Select(e => e.ToEntity<SystemUser>()))
                {
                    list.Add(new UserItem
                    {
                        Id = u.Id,
                        Name = u.FullName,
                        SignInName = u.DomainName,
                        BusinessUnitId = u.BusinessUnitId?.Id ?? Guid.Empty,
                        BusinessUnitName = u.BusinessUnitId?.Name ?? string.Empty,
                        IsDisabled = u.IsDisabled ?? false
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            var directCounts = RetrieveDirectRoleCounts();
            var teamCounts = RetrieveTeamDerivedRoleCounts();
            foreach (var u in list)
            {
                directCounts.TryGetValue(u.Id, out var directCount);
                teamCounts.TryGetValue(u.Id, out var teamCount);
                u.DirectCount = directCount;
                u.TeamCount = teamCount;
            }

            return list;
        }

        /// <summary>Direct role count per user. One bulk query, regardless of the number of users.</summary>
        private Dictionary<Guid, int> RetrieveDirectRoleCounts() =>
            Count(ReadAll<SystemUserRoles>(SystemUserRoles.EntityLogicalName, SystemUserRoles.Fields.SystemUserRoleId, SystemUserRoles.Fields.SystemUserId), r => r.SystemUserId);

        /// <summary>Team-Derived role count per user: the role counts of all their teams added up, so the same role
        /// through two teams counts twice, as in <see cref="GetTeamDerivedAssignments"/>.</summary>
        private Dictionary<Guid, int> RetrieveTeamDerivedRoleCounts()
        {
            var teamRoleCounts = RetrieveTeamRoleCounts();
            return ReadAll<TeamMembership>(TeamMembership.EntityLogicalName, TeamMembership.Fields.TeamMembershipId, TeamMembership.Fields.SystemUserId, TeamMembership.Fields.TeamId)
                .Where(m => m.SystemUserId.HasValue && m.TeamId.HasValue)
                .GroupBy(m => m.SystemUserId.Value)
                .ToDictionary(g => g.Key, g => g.Sum(m => teamRoleCounts.TryGetValue(m.TeamId.Value, out var count) ? count : 0));
        }

        private Dictionary<Guid, int> RetrieveTeamRoleCounts() =>
            Count(ReadAll<TeamRoles>(TeamRoles.EntityLogicalName, TeamRoles.Fields.TeamRoleId, TeamRoles.Fields.TeamId), r => r.TeamId);

        private Dictionary<Guid, int> RetrieveTeamMemberCounts() =>
            Count(ReadAll<TeamMembership>(TeamMembership.EntityLogicalName, TeamMembership.Fields.TeamMembershipId, TeamMembership.Fields.TeamId), m => m.TeamId);

        private static Dictionary<Guid, int> Count<T>(IEnumerable<T> rows, Func<T, Guid?> owner) =>
            rows.Where(r => owner(r).HasValue).GroupBy(r => owner(r).Value).ToDictionary(g => g.Key, g => g.Count());

        /// <summary>All teams for the picker, ordered by name, with their own Business Unit and
        /// Roles/Members counts (mirrors <see cref="RetrieveUsers"/>'s shape). All kinds of teams, marked, so that hiding some needs no other read
        /// and one that was asked for is always found.</summary>
        public List<TeamItem> RetrieveTeams()
        {
            var query = new QueryExpression(Team.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.Description, Team.Fields.TeamType),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(Team.Fields.Name, OrderType.Ascending);

            var list = new List<TeamItem>();
            EntityCollection ec;
            do
            {
                if (_isStopped()) throw new OperationCanceledException();
                ec = _service.RetrieveMultiple(query);
                foreach (var t in ec.Entities.Select(e => e.ToEntity<Team>()))
                {
                    list.Add(new TeamItem
                    {
                        Id = t.Id,
                        Name = t.Name,
                        BusinessUnitId = t.BusinessUnitId?.Id ?? Guid.Empty,
                        BusinessUnitName = t.BusinessUnitId?.Name ?? string.Empty,
                        TeamType = GetTeamTypeLabel(t.TeamType),
                        IsAgentTeam = t.Description?.IndexOf("power virtual agents", StringComparison.OrdinalIgnoreCase) >= 0,
                        IsGroupTeam = IsGroupTeam(t.TeamType),
                        IsAccessTeam = t.TeamType == team_type.Zugreifen
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            var roleCounts = RetrieveTeamRoleCounts();
            var memberCounts = RetrieveTeamMemberCounts();
            foreach (var t in list)
            {
                roleCounts.TryGetValue(t.Id, out var roleCount);
                memberCounts.TryGetValue(t.Id, out var memberCount);
                t.RoleCount = roleCount;
                t.MemberCount = memberCount;
            }

            return list;
        }

        private static string GetTeamTypeLabel(team_type? teamType)
        {
            switch (teamType)
            {
                case team_type.Besitzer: return "Owner";
                case team_type.Zugreifen: return "Access";
                case team_type.Sicherheitsgruppe: return "Security Group";
                case team_type.OfficeGruppe: return "Office Group";
                default: return "Unknown";
            }
        }

        private static bool IsGroupTeam(team_type? teamType) => teamType == team_type.Sicherheitsgruppe || teamType == team_type.OfficeGruppe;

        /// <summary>Everything the inspector shows for one selected team: its own roles
        /// (<c>teamroles</c>) and its member users (<c>teammembership</c>). The team-mode
        /// counterpart of <see cref="GetAssignments"/>.</summary>
        public TeamDetailResult GetTeamDetail(Guid teamId)
        {
            var columns = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.TeamType);
            var team = _service.Retrieve(Team.EntityLogicalName, teamId, columns).ToEntity<Team>();

            var result = new TeamDetailResult
            {
                TeamId = team.Id,
                TeamName = team.Name,
                BusinessUnitId = team.BusinessUnitId?.Id ?? Guid.Empty,
                BusinessUnitName = team.BusinessUnitId?.Name ?? string.Empty,
                IsGroupTeam = IsGroupTeam(team.TeamType)
            };

            result.Roles.AddRange(GetTeamRoles(teamId));
            result.Members.AddRange(GetTeamMembers(teamId));
            return result;
        }

        private List<TeamRoleItem> GetTeamRoles(Guid teamId)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.Name, Role.Fields.BusinessUnitId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            var link = query.AddLink(TeamRoles.EntityLogicalName, Role.Fields.RoleId, TeamRoles.Fields.RoleId);
            link.LinkCriteria.AddCondition(TeamRoles.Fields.TeamId, ConditionOperator.Equal, teamId);

            var list = new List<TeamRoleItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<Role>()))
                {
                    list.Add(new TeamRoleItem
                    {
                        RoleId = r.Id,
                        RoleName = r.Name,
                        RoleBusinessUnitId = r.BusinessUnitId?.Id ?? Guid.Empty,
                        RoleBusinessUnitName = r.BusinessUnitId?.Name ?? string.Empty
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list
                .OrderBy(r => r.RoleName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.RoleBusinessUnitName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private List<TeamMemberItem> GetTeamMembers(Guid teamId) =>
            ReadLinkedUsers(TeamMembership.EntityLogicalName, TeamMembership.Fields.SystemUserId, TeamMembership.Fields.TeamId, teamId);

        /// <summary>The users that an intersect table links to one team or role, by name.</summary>
        private List<TeamMemberItem> ReadLinkedUsers(string table, string userColumn, string otherColumn, Guid otherId)
        {
            var query = new QueryExpression(SystemUser.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled)
            };
            query.AddLink(table, SystemUser.Fields.SystemUserId, userColumn).LinkCriteria.AddCondition(otherColumn, ConditionOperator.Equal, otherId);

            return ReadAll<SystemUser>(query, SystemUser.Fields.SystemUserId)
                .Select(u => new TeamMemberItem
                {
                    UserId = u.Id,
                    Name = u.FullName,
                    BusinessUnitId = u.BusinessUnitId?.Id ?? Guid.Empty,
                    BusinessUnitName = u.BusinessUnitId?.Name ?? string.Empty,
                    IsDisabled = u.IsDisabled ?? false
                })
                .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>All roles for the picker, one per business unit's copy, with how many users and teams have each.</summary>
        public List<RoleItem> RetrieveRoles()
        {
            var users = Count(ReadAll<SystemUserRoles>(SystemUserRoles.EntityLogicalName, SystemUserRoles.Fields.SystemUserRoleId, SystemUserRoles.Fields.RoleId), r => r.RoleId);
            var teams = Count(ReadAll<TeamRoles>(TeamRoles.EntityLogicalName, TeamRoles.Fields.TeamRoleId, TeamRoles.Fields.RoleId), r => r.RoleId);
            var roles = ReadRoles();
            var solutions = ReadSolutionsOfRoles();
            return roles.Values
                .Select(r => new RoleItem
                {
                    Id = r.Id,
                    RootId = r.ParentRootRoleId?.Id ?? r.Id,
                    Name = r.Name,
                    BusinessUnitId = r.BusinessUnitId?.Id ?? Guid.Empty,
                    BusinessUnitName = r.BusinessUnitId?.Name ?? string.Empty,
                    Solutions = solutions?[r.ParentRootRoleId?.Id ?? r.Id].ToList(),
                    UserCount = users.TryGetValue(r.Id, out var userCount) ? userCount : 0,
                    TeamCount = teams.TryGetValue(r.Id, out var teamCount) ? teamCount : 0
                })
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.BusinessUnitName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>The component type of a security role in a solution.</summary>
        private const int RoleComponent = 20;

        /// <summary>
        /// By role, as the id of its root copy: a solution holds that one. All of them at once, so that a filter by solution
        /// never waits. Null if they can't be read: only a filter needs them, so the list must not fail with them.
        /// </summary>
        private ILookup<Guid, SolutionItem> ReadSolutionsOfRoles()
        {
            try
            {
                var visible = new QueryExpression("solution") { ColumnSet = new ColumnSet("uniquename", "friendlyname", "ismanaged") };
                visible.Criteria.AddCondition("isvisible", ConditionOperator.Equal, true);
                var solutions = ReadAll<Entity>(visible, "solutionid").Where(one => one.GetAttributeValue<string>("uniquename") != "Default").ToDictionary(one => one.Id, one =>
                {
                    var name = one.GetAttributeValue<string>("friendlyname");
                    return new SolutionItem { Id = one.Id, Name = (string.IsNullOrWhiteSpace(name) ? one.GetAttributeValue<string>("uniquename") : name) + (one.GetAttributeValue<bool>("ismanaged") ? " (managed)" : "") };
                });
                var components = new QueryExpression("solutioncomponent") { ColumnSet = new ColumnSet("objectid", "solutionid") };
                components.Criteria.AddCondition("componenttype", ConditionOperator.Equal, RoleComponent);
                return ReadAll<Entity>(components, "solutioncomponentid")
                    .Where(one => one.GetAttributeValue<EntityReference>("solutionid") is EntityReference solution && solutions.ContainsKey(solution.Id))
                    .ToLookup(one => one.GetAttributeValue<Guid>("objectid"), one => solutions[one.GetAttributeValue<EntityReference>("solutionid").Id]);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                return null;
            }
        }

        /// <summary>Who has a role: users directly, and teams with their members.</summary>
        public RoleDetailResult GetRoleDetail(Guid roleId)
        {
            var role = _service.Retrieve(Role.EntityLogicalName, roleId, new ColumnSet(Role.Fields.Name, Role.Fields.BusinessUnitId)).ToEntity<Role>();
            var query = new QueryExpression(Team.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.TeamType)
            };
            query.AddLink(TeamRoles.EntityLogicalName, Team.Fields.TeamId, TeamRoles.Fields.TeamId).LinkCriteria.AddCondition(TeamRoles.Fields.RoleId, ConditionOperator.Equal, roleId);

            return new RoleDetailResult
            {
                RoleId = role.Id,
                RoleName = role.Name,
                BusinessUnitId = role.BusinessUnitId?.Id ?? Guid.Empty,
                BusinessUnitName = role.BusinessUnitId?.Name ?? string.Empty,
                Users = ReadLinkedUsers(SystemUserRoles.EntityLogicalName, SystemUserRoles.Fields.SystemUserId, SystemUserRoles.Fields.RoleId, roleId),
                Teams = ReadAll<Team>(query, Team.Fields.TeamId)
                    .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(t => new RoleTeamItem
                    {
                        Id = t.Id,
                        Name = t.Name,
                        BusinessUnitId = t.BusinessUnitId?.Id ?? Guid.Empty,
                        BusinessUnitName = t.BusinessUnitId?.Name ?? string.Empty,
                        TeamType = GetTeamTypeLabel(t.TeamType),
                        IsGroupTeam = IsGroupTeam(t.TeamType),
                        Members = GetTeamMembers(t.Id)
                    })
                    .ToList()
            };
        }

        public UserRoleInspectionResult GetAssignments(Guid userId)
        {
            var user = RetrieveUser(userId);

            var result = new UserRoleInspectionResult
            {
                UserId = user.Id,
                UserName = user.FullName,
                IsDisabled = user.IsDisabled ?? false,
                HomeBusinessUnitId = user.BusinessUnitId?.Id ?? Guid.Empty,
                HomeBusinessUnitName = user.BusinessUnitId?.Name ?? string.Empty
            };

            result.Assignments.AddRange(GetDirectAssignments(userId));
            result.Assignments.AddRange(GetTeamDerivedAssignments(userId));
            return result;
        }

        private SystemUser RetrieveUser(Guid userId)
        {
            var columns = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled);
            return _service.Retrieve(SystemUser.EntityLogicalName, userId, columns).ToEntity<SystemUser>();
        }

        /// <summary>Roles associated straight to the user via systemuserroles, with each role's
        /// own Business Unit (the lookup's Name comes back populated on RetrieveMultiple, no
        /// separate join needed).</summary>
        private List<Assignment> GetDirectAssignments(Guid userId)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.Name, Role.Fields.BusinessUnitId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            var link = query.AddLink(SystemUserRoles.EntityLogicalName, Role.Fields.RoleId, SystemUserRoles.Fields.RoleId);
            link.LinkCriteria.AddCondition(SystemUserRoles.Fields.SystemUserId, ConditionOperator.Equal, userId);

            var list = new List<Assignment>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<Role>()))
                {
                    list.Add(new Assignment
                    {
                        RoleId = r.Id,
                        RoleName = r.Name,
                        RoleBusinessUnitId = r.BusinessUnitId?.Id ?? Guid.Empty,
                        RoleBusinessUnitName = r.BusinessUnitId?.Name ?? string.Empty,
                        Source = AssignmentSource.Direct
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list
                .OrderBy(a => a.RoleName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.RoleBusinessUnitName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Roles the user effectively holds via team membership: teams the user belongs to
        /// (teammembership), then each such team's roles (teamroles) with the role's own
        /// Business Unit. Two-step - membership then roles - rather than one four-entity join,
        /// mirroring the Assigner's per-entity query style and keeping each step fake-service
        /// testable. No SDK message exposes this directly (see issue #3's resolution).
        /// </summary>
        private List<Assignment> GetTeamDerivedAssignments(Guid userId)
        {
            var teams = RetrieveMemberTeams(userId);
            if (teams.Count == 0)
                return new List<Assignment>();

            var list = new List<Assignment>();
            foreach (var team in teams)
                list.AddRange(RetrieveTeamRoles(team));

            return list
                .OrderBy(a => a.SourceTeamName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.RoleName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.RoleBusinessUnitName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private class MemberTeam
        {
            public Guid Id;
            public string Name;
            public Guid BusinessUnitId;
            public string BusinessUnitName;
        }

        /// <summary>Teams the user is a member of, via the teammembership intersect entity, with
        /// each team's own Business Unit.</summary>
        private List<MemberTeam> RetrieveMemberTeams(Guid userId)
        {
            var query = new QueryExpression(TeamMembership.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(false),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.Criteria.AddCondition(TeamMembership.Fields.SystemUserId, ConditionOperator.Equal, userId);

            var teamLink = query.AddLink(Team.EntityLogicalName, TeamMembership.Fields.TeamId, Team.Fields.TeamId);
            teamLink.EntityAlias = "team";
            teamLink.Columns = new ColumnSet(Team.Fields.TeamId, Team.Fields.Name, Team.Fields.BusinessUnitId);

            var list = new List<MemberTeam>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var e in ec.Entities)
                {
                    var id = GetAliased<Guid>(e, "team", Team.Fields.TeamId);
                    var name = GetAliased<string>(e, "team", Team.Fields.Name);
                    var bu = GetAliased<EntityReference>(e, "team", Team.Fields.BusinessUnitId);

                    list.Add(new MemberTeam
                    {
                        Id = id,
                        Name = name,
                        BusinessUnitId = bu?.Id ?? Guid.Empty,
                        BusinessUnitName = bu?.Name ?? string.Empty
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
        }

        private List<Assignment> RetrieveTeamRoles(MemberTeam team)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.Name, Role.Fields.BusinessUnitId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            var link = query.AddLink(TeamRoles.EntityLogicalName, Role.Fields.RoleId, TeamRoles.Fields.RoleId);
            link.LinkCriteria.AddCondition(TeamRoles.Fields.TeamId, ConditionOperator.Equal, team.Id);

            var list = new List<Assignment>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<Role>()))
                {
                    list.Add(new Assignment
                    {
                        RoleId = r.Id,
                        RoleName = r.Name,
                        RoleBusinessUnitId = r.BusinessUnitId?.Id ?? Guid.Empty,
                        RoleBusinessUnitName = r.BusinessUnitId?.Name ?? string.Empty,
                        Source = AssignmentSource.Team,
                        SourceTeamId = team.Id,
                        SourceTeamName = team.Name,
                        TeamBusinessUnitId = team.BusinessUnitId,
                        TeamBusinessUnitName = team.BusinessUnitName
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
        }

        /// <summary>
        /// Every role of every user, direct and through teams, read in one query per table however many
        /// users there are. Not narrowed by anything on screen, so disabled users and all kinds of teams
        /// are in it.
        /// </summary>
        public ExportTable ExportUsers()
        {
            var users = ReadAll<SystemUser>(SystemUser.EntityLogicalName, SystemUser.Fields.SystemUserId,
                SystemUser.Fields.FullName, SystemUser.Fields.DomainName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled);
            var teams = ReadTeams().ToDictionary(t => t.Id);
            var roles = ReadRoles();
            var teamRoles = ReadTeamRoles();
            var direct = ReadAll<SystemUserRoles>(SystemUserRoles.EntityLogicalName, SystemUserRoles.Fields.SystemUserRoleId,
                    SystemUserRoles.Fields.SystemUserId, SystemUserRoles.Fields.RoleId)
                .ToLookup(r => r.SystemUserId.GetValueOrDefault(), r => r.RoleId.GetValueOrDefault());
            var memberships = ReadAll<TeamMembership>(TeamMembership.EntityLogicalName, TeamMembership.Fields.TeamMembershipId,
                    TeamMembership.Fields.SystemUserId, TeamMembership.Fields.TeamId)
                .ToLookup(m => m.SystemUserId.GetValueOrDefault(), m => m.TeamId.GetValueOrDefault());

            var export = new ExportTable("User", "User Name", "Business Unit", "Disabled",
                "Role", "Role Business Unit", "Assigned", "Team", "Team Business Unit", "Team Type") { RecordCount = users.Count };
            foreach (var user in users.OrderBy(u => u.FullName, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.DomainName, StringComparer.CurrentCultureIgnoreCase))
            {
                var rows = direct[user.Id].Select(roleId => Held(roleId, "Direct", "", "", ""))
                    .Concat(memberships[user.Id].SelectMany(teamId => teamRoles[teamId].Select(roleId =>
                    {
                        teams.TryGetValue(teamId, out var team);
                        return Held(roleId, "Through team", team == null ? ExportTable.NotReadable : team.Name,
                            team?.BusinessUnitId?.Name, team == null ? "" : GetTeamTypeLabel(team.TeamType));
                    })))
                    .OrderBy(r => r[2], StringComparer.Ordinal) // "Direct" first
                    .ThenBy(r => r[3], StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(r => r[0], StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(r => r[1], StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                export.AssignmentCount += rows.Count;
                if (rows.Count == 0) rows.Add(new[] { ExportTable.NoRoles, "", "", "", "", "" });

                var start = new[] { user.FullName, user.DomainName, user.BusinessUnitId?.Name, user.IsDisabled == true ? "Yes" : "No" };
                export.Rows.AddRange(rows.Select(r => start.Concat(r).ToArray()));
            }
            return export;

            string[] Held(Guid roleId, string assigned, string team, string teamBusinessUnit, string teamType)
            {
                roles.TryGetValue(roleId, out var role);
                return new[] { role == null ? ExportTable.NotReadable : role.Name, role?.BusinessUnitId?.Name, assigned, team, teamBusinessUnit, teamType };
            }
        }

        /// <summary>Every role of every team, also of the kinds of teams that the list ignores.</summary>
        public ExportTable ExportTeams()
        {
            var teams = ReadTeams();
            var roles = ReadRoles();
            var teamRoles = ReadTeamRoles();

            var export = new ExportTable("Team", "Business Unit", "Team Type", "Role", "Role Business Unit") { RecordCount = teams.Count };
            foreach (var team in teams.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.BusinessUnitId?.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var rows = teamRoles[team.Id]
                    .Select(roleId => roles.TryGetValue(roleId, out var role)
                        ? new[] { role.Name, role.BusinessUnitId?.Name }
                        : new[] { ExportTable.NotReadable, "" })
                    .OrderBy(r => r[0], StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(r => r[1], StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                export.AssignmentCount += rows.Count;
                if (rows.Count == 0) rows.Add(new[] { ExportTable.NoRoles, "" });

                var start = new[] { team.Name, team.BusinessUnitId?.Name, GetTeamTypeLabel(team.TeamType) };
                export.Rows.AddRange(rows.Select(r => start.Concat(r).ToArray()));
            }
            return export;
        }

        /// <summary>
        /// Every business unit below its parent, in the order of a tree, with how many users and teams are
        /// straight in it. The path repeats the names from the top, so that the file can be sorted and
        /// filtered without losing where a business unit belongs.
        /// </summary>
        public ExportTable ExportBusinessUnits()
        {
            var units = RetrieveBusinessUnits();
            var users = ReadAll<SystemUser>(SystemUser.EntityLogicalName, SystemUser.Fields.SystemUserId,
                    SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled)
                .ToLookup(u => u.BusinessUnitId?.Id ?? Guid.Empty, u => u.IsDisabled == true);
            var teams = ReadTeams().ToLookup(t => t.BusinessUnitId?.Id ?? Guid.Empty);

            var export = new ExportTable("Path", "Level", "Business Unit", "Parent Business Unit", "Disabled",
                "Enabled Users", "Disabled Users", "Teams") { RecordCount = units.Count };
            var paths = new Dictionary<Guid, string>();
            foreach (var unit in units)
            {
                paths[unit.Id] = (unit.ParentId == null ? "" : (paths.TryGetValue(unit.ParentId.Value, out var parent) ? parent : ExportTable.NotReadable) + " > ") + unit.Name;
                export.Rows.Add(new[]
                {
                    paths[unit.Id], unit.Level.ToString(), unit.Name, unit.ParentName, unit.IsDisabled ? "Yes" : "No",
                    users[unit.Id].Count(isDisabled => !isDisabled).ToString(), users[unit.Id].Count(isDisabled => isDisabled).ToString(),
                    teams[unit.Id].Count().ToString()
                });
            }
            return export;
        }

        /// <summary>Every business unit in the order of the tree: each one is followed by those below it.</summary>
        public List<BusinessUnitItem> RetrieveBusinessUnits()
        {
            var units = ReadAll<BusinessUnit>(BusinessUnit.EntityLogicalName, BusinessUnit.Fields.BusinessUnitId,
                BusinessUnit.Fields.Name, BusinessUnit.Fields.ParentBusinessUnitId, BusinessUnit.Fields.IsDisabled);
            var known = new HashSet<Guid>(units.Select(u => u.Id));
            // A business unit whose parent the caller may not read starts a tree of its own.
            var children = units.ToLookup(u => u.ParentBusinessUnitId != null && known.Contains(u.ParentBusinessUnitId.Id) ? u.ParentBusinessUnitId.Id : Guid.Empty);

            var tree = new List<BusinessUnitItem>();
            Add(Guid.Empty, 1);
            return tree;

            void Add(Guid parentId, int level)
            {
                foreach (var unit in children[parentId].OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    tree.Add(new BusinessUnitItem
                    {
                        Id = unit.Id,
                        Name = unit.Name,
                        ParentId = unit.ParentBusinessUnitId?.Id,
                        ParentName = unit.ParentBusinessUnitId?.Name,
                        IsDisabled = unit.IsDisabled == true,
                        Level = level
                    });
                    Add(unit.Id, level + 1);
                }
            }
        }

        private List<Team> ReadTeams() =>
            ReadAll<Team>(Team.EntityLogicalName, Team.Fields.TeamId, Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.TeamType);

        private Dictionary<Guid, Role> ReadRoles() =>
            ReadAll<Role>(Role.EntityLogicalName, Role.Fields.RoleId, Role.Fields.Name, Role.Fields.BusinessUnitId, Role.Fields.ParentRootRoleId).ToDictionary(r => r.Id);

        /// <summary>The role ids of each team.</summary>
        private ILookup<Guid, Guid> ReadTeamRoles() =>
            ReadAll<TeamRoles>(TeamRoles.EntityLogicalName, TeamRoles.Fields.TeamRoleId, TeamRoles.Fields.TeamId, TeamRoles.Fields.RoleId)
                .ToLookup(r => r.TeamId.GetValueOrDefault(), r => r.RoleId.GetValueOrDefault());

        /// <summary>All rows of a table. In the order of its key, because only a unique order pages without gaps.</summary>
        private List<T> ReadAll<T>(string table, string key, params string[] columns) where T : Entity =>
            ReadAll<T>(new QueryExpression(table) { ColumnSet = new ColumnSet(columns) }, key);

        private List<T> ReadAll<T>(QueryExpression query, string key) where T : Entity
        {
            query.PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 };
            query.AddOrder(key, OrderType.Ascending);

            var list = new List<T>();
            EntityCollection ec;
            do
            {
                if (_isStopped()) throw new OperationCanceledException();
                ec = _service.RetrieveMultiple(query);
                list.AddRange(ec.Entities.Select(e => e.ToEntity<T>()));
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
        }

        private static T GetAliased<T>(Entity entity, string alias, string attribute)
        {
            var key = alias + "." + attribute;
            if (!entity.Contains(key))
                return default(T);
            return ((AliasedValue)entity[key]).Value is T value ? value : default(T);
        }
    }
}
