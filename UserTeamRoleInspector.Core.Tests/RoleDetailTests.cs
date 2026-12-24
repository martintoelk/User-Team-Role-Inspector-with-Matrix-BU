using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class RoleDetailTests
    {
        private static readonly Guid Root = Guid.NewGuid();
        private static readonly Guid Sales = Guid.NewGuid();

        private readonly FakeOrganizationService _fake = new FakeOrganizationService();
        private readonly Guid _role;
        private readonly Guid _unused;

        public RoleDetailTests()
        {
            _role = _fake.SeedRole(Guid.NewGuid(), "Support", Sales, "Sales").Id;
            _unused = _fake.SeedRole(Guid.NewGuid(), "Support", Root, "Root").Id;
            var zoe = _fake.SeedUser(Guid.NewGuid(), "Zoe", Root, "Root").Id;
            var adam = _fake.SeedUser(Guid.NewGuid(), "Adam", Sales, "Sales", isDisabled: true).Id;
            _fake.SeedUser(Guid.NewGuid(), "Nobody", Root, "Root");
            var west = _fake.SeedTeam(Guid.NewGuid(), "West", Sales, "Sales", teamType: 2).Id;
            var empty = _fake.SeedTeam(Guid.NewGuid(), "Empty", Root, "Root").Id;
            _fake.SeedUserRole(zoe, _role);
            _fake.SeedTeamRole(west, _role);
            _fake.SeedTeamRole(empty, _role);
            _fake.SeedTeamMembership(zoe, west);
            _fake.SeedTeamMembership(adam, west);
        }

        private RoleDetailResult Detail(Guid role) => new TeamRoleInspectionService(_fake).GetRoleDetail(role);

        [Fact]
        public void Roles_AreOnePerBusinessUnitsCopy_WithTheirOwnCounts()
        {
            var roles = new TeamRoleInspectionService(_fake).RetrieveRoles();

            Assert.Equal(new[] { "Support|Root|0|0", "Support|Sales|1|2" }, roles.Select(r => $"{r.Name}|{r.BusinessUnitName}|{r.UserCount}|{r.TeamCount}"));
        }

        [Fact]
        public void OtherCopies_AreFoundByTheRootRole_NotByName()
        {
            var sales = _fake.SeedRole(Guid.NewGuid(), "Support", Sales, "Sales");
            sales["parentrootroleid"] = new EntityReference("role", _role);
            var renamed = _fake.SeedRole(Guid.NewGuid(), "Renamed", Root, "Root");
            renamed["parentrootroleid"] = new EntityReference("role", _role);
            string Text(Guid role) => CardRows.OtherCopies(new TeamRoleInspectionService(_fake).RetrieveRoles(), role);

            Assert.Equal("", Text(_unused));
            Assert.Equal("Not counted: 2 copies of this role in other business units, which nobody has.", Text(_role));
            Assert.Equal("Not counted: 2 copies of this role in other business units, 1 of them in use.", Text(sales.Id));
            _fake.SeedUserRole(Guid.NewGuid(), renamed.Id);
            Assert.Equal("Not counted: 2 copies of this role in other business units, all in use.", Text(sales.Id));
        }

        [Fact]
        public void Detail_HasDirectUsers_AndTeamsWithTheirMembers()
        {
            var result = Detail(_role);

            Assert.Equal(new[] { "Zoe" }, result.Users.Select(u => u.Name));
            Assert.Equal(new[] { "Empty: ", "West: Adam,Zoe" }, result.Teams.Select(t => $"{t.Name}: {string.Join(",", t.Members.Select(m => m.Name))}"));
            Assert.Equal(2, result.AllUsers().Count);
        }

        [Fact]
        public void Detail_AgreesWithWhatTheUsersHave()
        {
            var service = new TeamRoleInspectionService(_fake);
            var holders = service.RetrieveUsers().Where(u => service.GetAssignments(u.Id).Assignments.Any(a => a.RoleId == _role)).Select(u => u.Id);

            Assert.Equal(holders.OrderBy(id => id), Detail(_role).AllUsers().Select(u => u.UserId).OrderBy(id => id));
        }

        [Fact]
        public void Cards_CountEveryUserOnce_AndNameTheTeams()
        {
            var rows = CardRows.ForRole(Detail(_role));

            Assert.Equal("2 users have this role: 1 directly, 2 through 2 teams. 1 of them is disabled.", CardRows.Holders(Detail(_role)));
            Assert.Equal(new[] { "Users with this role directly 1", "Through team Empty 0", "Through team West 2" },
                rows.Where(r => r.Kind == CardRowKind.Section).Select(r => $"{r.Title} {r.Count}"));
            Assert.Contains(rows, r => r.Spoken == "Adam, through team West, business unit Sales, disabled");
            Assert.Equal("0 users have this role.", CardRows.Holders(Detail(_unused)));
        }

        [Fact]
        public void Hierarchy_ShowsWhereTheUsersAndTeamsAre()
        {
            var units = new[] { new BusinessUnitItem { Id = Root, Name = "Root", Level = 1 }, new BusinessUnitItem { Id = Sales, Name = "Sales", Level = 2, ParentId = Root } };

            var rows = CardRows.HierarchyForRole(units, Detail(_role));

            Assert.Equal("Users and teams with this role are in 2 of 2 business units: Root, Sales.", rows[0].Title);
            Assert.Equal(new[] { "1 user, Team: Empty", "Role's business unit, 1 user, Team: West" }, rows.Skip(1).Select(r => string.Join(", ", r.Pills.Select(p => p.Text))));
        }

        // The Role Assigner's tests read this same literal.
        [Fact]
        public void Handoff_WritesTheDocumentedFormat() => Assert.Equal(
            "xtbrolehandoff:v=1&entity=systemuser&id=11111111-1111-1111-1111-111111111111&name=Ada%20Lovelace" +
            "&roles=33333333-3333-3333-3333-333333333333,44444444-4444-4444-4444-444444444444",
            new RoleHandoff
            {
                Entity = "systemuser",
                Id = new Guid("11111111-1111-1111-1111-111111111111"),
                Name = "Ada Lovelace",
                RoleIds = new[] { new Guid("33333333-3333-3333-3333-333333333333"), new Guid("44444444-4444-4444-4444-444444444444") }
            }.ToPayload());
    }
}
