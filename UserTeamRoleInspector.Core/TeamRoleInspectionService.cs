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

        public TeamRoleInspectionService(IOrganizationService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        /// <summary>All users for the picker, ordered by name, with their Home Business Unit and
        /// disabled flag. Not filtered by disabled - the plugin shows all users and flags disabled
        /// ones (see CONTEXT.md / the map's "Not yet specified").</summary>
        public List<UserItem> RetrieveUsers()
        {
            var query = new QueryExpression(SystemUser.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(SystemUser.Fields.FullName, OrderType.Ascending);

            var list = new List<UserItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var u in ec.Entities.Select(e => e.ToEntity<SystemUser>()))
                {
                    list.Add(new UserItem
                    {
                        Id = u.Id,
                        Name = u.FullName,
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

        /// <summary>Direct role count per user, via one bulk <c>systemuserroles</c> query grouped
        /// in memory - a single round trip regardless of user count.</summary>
        private Dictionary<Guid, int> RetrieveDirectRoleCounts()
        {
            var query = new QueryExpression(SystemUserRoles.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUserRoles.Fields.SystemUserId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };

            var counts = new Dictionary<Guid, int>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<SystemUserRoles>()))
                {
                    if (!r.SystemUserId.HasValue) continue;
                    counts.TryGetValue(r.SystemUserId.Value, out var count);
                    counts[r.SystemUserId.Value] = count + 1;
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return counts;
        }

        /// <summary>Team-Derived role count per user: sum, across each user's teams
        /// (<c>teammembership</c>), of that team's role count (<c>teamroles</c>) - matching
        /// <see cref="GetTeamDerivedAssignments"/>'s row semantics (same role via two teams counts
        /// twice). Two bulk queries total, independent of user or team count.</summary>
        private Dictionary<Guid, int> RetrieveTeamDerivedRoleCounts()
        {
            var teamRoleCounts = RetrieveTeamRoleCounts();

            var userCounts = new Dictionary<Guid, int>();
            var membershipQuery = new QueryExpression(TeamMembership.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(TeamMembership.Fields.SystemUserId, TeamMembership.Fields.TeamId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(membershipQuery);
                foreach (var m in ec.Entities.Select(e => e.ToEntity<TeamMembership>()))
                {
                    if (!m.SystemUserId.HasValue || !m.TeamId.HasValue) continue;
                    teamRoleCounts.TryGetValue(m.TeamId.Value, out var teamRoleCount);
                    userCounts.TryGetValue(m.SystemUserId.Value, out var count);
                    userCounts[m.SystemUserId.Value] = count + teamRoleCount;
                }
                membershipQuery.PageInfo.PageNumber++;
                membershipQuery.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return userCounts;
        }

        /// <summary>Role count per team, via one bulk <c>teamroles</c> query grouped in memory -
        /// shared by the user picker's Team-Derived counts and the team picker's Roles count.</summary>
        private Dictionary<Guid, int> RetrieveTeamRoleCounts()
        {
            var query = new QueryExpression(TeamRoles.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(TeamRoles.Fields.TeamId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };

            var counts = new Dictionary<Guid, int>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<TeamRoles>()))
                {
                    if (!r.TeamId.HasValue) continue;
                    counts.TryGetValue(r.TeamId.Value, out var count);
                    counts[r.TeamId.Value] = count + 1;
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return counts;
        }

        /// <summary>Member count per team, via one bulk <c>teammembership</c> query grouped in
        /// memory - the team picker's Members count.</summary>
        private Dictionary<Guid, int> RetrieveTeamMemberCounts()
        {
            var query = new QueryExpression(TeamMembership.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(TeamMembership.Fields.TeamId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };

            var counts = new Dictionary<Guid, int>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var m in ec.Entities.Select(e => e.ToEntity<TeamMembership>()))
                {
                    if (!m.TeamId.HasValue) continue;
                    counts.TryGetValue(m.TeamId.Value, out var count);
                    counts[m.TeamId.Value] = count + 1;
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return counts;
        }

        /// <summary>All teams for the picker, ordered by name, with their own Business Unit and
        /// Roles/Members counts (mirrors <see cref="RetrieveUsers"/>'s shape). Agent teams whose
        /// description contains "power virtual agents" and Access teams are excluded by default.
        /// The two filters apply independently.</summary>
        public List<TeamItem> RetrieveTeams(bool ignoreAgentTeams = true, bool ignoreAccessTeams = true)
        {
            var query = new QueryExpression(Team.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.Description, Team.Fields.TeamType),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            if (ignoreAgentTeams)
            {
                var visibleTeamFilter = new FilterExpression(LogicalOperator.Or);
                visibleTeamFilter.AddCondition(Team.Fields.Description, ConditionOperator.Null);
                visibleTeamFilter.AddCondition(
                    Team.Fields.Description, ConditionOperator.NotLike, "%power virtual agents%");
                query.Criteria.AddFilter(visibleTeamFilter);
            }
            if (ignoreAccessTeams)
                query.Criteria.AddCondition(Team.Fields.TeamType, ConditionOperator.NotEqual, (int)team_type.Zugreifen);
            query.AddOrder(Team.Fields.Name, OrderType.Ascending);

            var list = new List<TeamItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var t in ec.Entities.Select(e => e.ToEntity<Team>()))
                {
                    list.Add(new TeamItem
                    {
                        Id = t.Id,
                        Name = t.Name,
                        BusinessUnitId = t.BusinessUnitId?.Id ?? Guid.Empty,
                        BusinessUnitName = t.BusinessUnitId?.Name ?? string.Empty,
                        TeamType = GetTeamTypeLabel(t.TeamType)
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

        /// <summary>Everything the inspector shows for one selected team: its own roles
        /// (<c>teamroles</c>) and its member users (<c>teammembership</c>). The team-mode
        /// counterpart of <see cref="GetAssignments"/>.</summary>
        public TeamDetailResult GetTeamDetail(Guid teamId)
        {
            var columns = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId);
            var team = _service.Retrieve(Team.EntityLogicalName, teamId, columns).ToEntity<Team>();

            var result = new TeamDetailResult
            {
                TeamId = team.Id,
                TeamName = team.Name,
                BusinessUnitId = team.BusinessUnitId?.Id ?? Guid.Empty,
                BusinessUnitName = team.BusinessUnitId?.Name ?? string.Empty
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

        private List<TeamMemberItem> GetTeamMembers(Guid teamId)
        {
            var query = new QueryExpression(SystemUser.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.IsDisabled),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            var link = query.AddLink(TeamMembership.EntityLogicalName, SystemUser.Fields.SystemUserId, TeamMembership.Fields.SystemUserId);
            link.LinkCriteria.AddCondition(TeamMembership.Fields.TeamId, ConditionOperator.Equal, teamId);

            var list = new List<TeamMemberItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var u in ec.Entities.Select(e => e.ToEntity<SystemUser>()))
                {
                    list.Add(new TeamMemberItem
                    {
                        UserId = u.Id,
                        Name = u.FullName,
                        IsDisabled = u.IsDisabled ?? false
                    });
                }
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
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
            foreach (var user in users.OrderBy(u => u.FullName, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.DomainName, StringComparer.OrdinalIgnoreCase))
            {
                var rows = direct[user.Id].Select(roleId => Held(roleId, "Direct", "", "", ""))
                    .Concat(memberships[user.Id].SelectMany(teamId => teamRoles[teamId].Select(roleId =>
                    {
                        teams.TryGetValue(teamId, out var team);
                        return Held(roleId, "Through team", team == null ? ExportTable.NotReadable : team.Name,
                            team?.BusinessUnitId?.Name, team == null ? "" : GetTeamTypeLabel(team.TeamType));
                    })))
                    .OrderBy(r => r[2], StringComparer.Ordinal) // "Direct" first
                    .ThenBy(r => r[3], StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r[0], StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r[1], StringComparer.OrdinalIgnoreCase)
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
            foreach (var team in teams.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.BusinessUnitId?.Name, StringComparer.OrdinalIgnoreCase))
            {
                var rows = teamRoles[team.Id]
                    .Select(roleId => roles.TryGetValue(roleId, out var role)
                        ? new[] { role.Name, role.BusinessUnitId?.Name }
                        : new[] { ExportTable.NotReadable, "" })
                    .OrderBy(r => r[0], StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r[1], StringComparer.OrdinalIgnoreCase)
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
                foreach (var unit in children[parentId].OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase))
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
            ReadAll<Role>(Role.EntityLogicalName, Role.Fields.RoleId, Role.Fields.Name, Role.Fields.BusinessUnitId).ToDictionary(r => r.Id);

        /// <summary>The role ids of each team.</summary>
        private ILookup<Guid, Guid> ReadTeamRoles() =>
            ReadAll<TeamRoles>(TeamRoles.EntityLogicalName, TeamRoles.Fields.TeamRoleId, TeamRoles.Fields.TeamId, TeamRoles.Fields.RoleId)
                .ToLookup(r => r.TeamId.GetValueOrDefault(), r => r.RoleId.GetValueOrDefault());

        /// <summary>All rows of a table. In the order of its key, because only a unique order pages without gaps.</summary>
        private List<T> ReadAll<T>(string table, string key, params string[] columns) where T : Entity
        {
            var query = new QueryExpression(table)
            {
                ColumnSet = new ColumnSet(columns),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(key, OrderType.Ascending);

            var list = new List<T>();
            EntityCollection ec;
            do
            {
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
