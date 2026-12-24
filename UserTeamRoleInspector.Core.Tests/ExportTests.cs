using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class ExportTests
    {
        private static readonly Guid Root = Guid.NewGuid();
        private static readonly Guid Sales = Guid.NewGuid();

        private readonly FakeOrganizationService _fake = new FakeOrganizationService();

        private static string[] Lines(ExportTable table) => table.Rows.Select(r => string.Join("|", r)).ToArray();

        private Guid Role(string name, Guid businessUnit, string businessUnitName) =>
            _fake.SeedRole(Guid.NewGuid(), name, businessUnit, businessUnitName).Id;

        private void BusinessUnit(Guid id, string name, Guid? parentId = null, string parentName = null, bool isDisabled = false)
        {
            var unit = new Entity("businessunit", id) { ["name"] = name, ["isdisabled"] = isDisabled };
            if (parentId.HasValue) unit["parentbusinessunitid"] = new EntityReference("businessunit", parentId.Value) { Name = parentName };
            _fake.Seed(unit);
        }

        [Fact]
        public void Users_HaveOneRowPerAssignment_AndOneIfTheyHaveNoRole()
        {
            var zoe = _fake.SeedUser(Guid.NewGuid(), "Zoe", Root, "Root");
            zoe["domainname"] = "zoe@contoso.com";
            _fake.SeedUser(Guid.NewGuid(), "Adam", Sales, "Sales", isDisabled: true);
            var basic = Role("Basic User", Sales, "Sales");
            var support = Role("Support", Root, "Root");
            var west = _fake.SeedTeam(Guid.NewGuid(), "West", Sales, "Sales", teamType: 2).Id;
            var east = _fake.SeedTeam(Guid.NewGuid(), "East", Root, "Root").Id;
            _fake.SeedUserRole(zoe.Id, support);
            _fake.SeedUserRole(zoe.Id, basic);
            foreach (var team in new[] { west, east })
            {
                _fake.SeedTeamMembership(zoe.Id, team);
                _fake.SeedTeamRole(team, basic);
            }

            var table = new TeamRoleInspectionService(_fake).ExportUsers();

            Assert.Equal(new[]
            {
                "Adam||Sales|Yes|(no roles)|||||",
                "Zoe|zoe@contoso.com|Root|No|Basic User|Sales|Direct|||",
                "Zoe|zoe@contoso.com|Root|No|Support|Root|Direct|||",
                "Zoe|zoe@contoso.com|Root|No|Basic User|Sales|Through team|East|Root|Owner",
                "Zoe|zoe@contoso.com|Root|No|Basic User|Sales|Through team|West|Sales|Security Group"
            }, Lines(table));
            Assert.Equal(2, table.RecordCount);
            Assert.Equal(4, table.AssignmentCount);
            Assert.All(table.Rows, row => Assert.Equal(table.Columns.Count, row.Length));
        }

        [Fact]
        public void Users_AgreeWithTheDetailAndTheList()
        {
            var user = _fake.SeedUser(Guid.NewGuid(), "Zoe", Root, "Root").Id;
            var team = _fake.SeedTeam(Guid.NewGuid(), "East", Root, "Root").Id;
            var role = Role("Support", Root, "Root");
            _fake.SeedUserRole(user, role);
            _fake.SeedTeamMembership(user, team);
            _fake.SeedTeamRole(team, role);
            var sut = new TeamRoleInspectionService(_fake);

            var listed = Assert.Single(sut.RetrieveUsers());
            Assert.Equal(sut.GetAssignments(user).Assignments.Count, sut.ExportUsers().AssignmentCount);
            Assert.Equal(listed.DirectCount + listed.TeamCount, sut.ExportUsers().AssignmentCount);
        }

        [Fact]
        public void Users_AreAllThere_BeyondOnePage()
        {
            var role = Role("Support", Root, "Root");
            for (var i = 0; i < 5001; i++) _fake.SeedUserRole(_fake.SeedUser(Guid.NewGuid(), "User " + i, Root, "Root").Id, role);

            var table = new TeamRoleInspectionService(_fake).ExportUsers();

            Assert.Equal(5001, table.Rows.Select(r => r[0]).Distinct().Count());
            Assert.Equal(5001, table.AssignmentCount);
        }

        [Fact]
        public void WhatMayNotBeRead_IsNamedAsSuch_NotLeftOut()
        {
            var user = _fake.SeedUser(Guid.NewGuid(), "Zoe", Root, "Root").Id;
            var team = Guid.NewGuid();
            _fake.SeedTeamMembership(user, team);
            _fake.SeedTeamRole(team, Guid.NewGuid());

            Assert.Equal("Zoe||Root|No|(not readable)||Through team|(not readable)||", Assert.Single(Lines(new TeamRoleInspectionService(_fake).ExportUsers())));
        }

        [Fact]
        public void Teams_OfEveryKindAreThere()
        {
            var sales = _fake.SeedTeam(Guid.NewGuid(), "Sales Team", Sales, "Sales").Id;
            _fake.SeedTeam(Guid.NewGuid(), "Deal", Root, "Root", teamType: 1);
            _fake.SeedTeamWithDescription(Guid.NewGuid(), "Agent", Root, "Root", "Power Virtual Agents");
            _fake.SeedTeamRole(sales, Role("Support", Root, "Root"));

            var table = new TeamRoleInspectionService(_fake).ExportTeams();

            Assert.Equal(new[] { "Agent|Root|Owner|(no roles)|", "Deal|Root|Access|(no roles)|", "Sales Team|Sales|Owner|Support|Root" }, Lines(table));
            Assert.Equal(1, table.AssignmentCount);
        }

        [Fact]
        public void BusinessUnits_AreInTheOrderOfTheTree_WithWhatIsStraightInThem()
        {
            var east = Guid.NewGuid();
            BusinessUnit(east, "East", Sales, "Sales", isDisabled: true);
            BusinessUnit(Guid.NewGuid(), "Marketing", Root, "Contoso");
            BusinessUnit(Sales, "Sales", Root, "Contoso");
            BusinessUnit(Root, "Contoso");
            _fake.SeedUser(Guid.NewGuid(), "Zoe", Sales, "Sales");
            _fake.SeedUser(Guid.NewGuid(), "Adam", Sales, "Sales", isDisabled: true);
            _fake.SeedTeam(Guid.NewGuid(), "East", east, "East");

            Assert.Equal(new[]
            {
                "Contoso|1|Contoso||No|0|0|0",
                "Contoso > Marketing|2|Marketing|Contoso|No|0|0|0",
                "Contoso > Sales|2|Sales|Contoso|No|1|1|0",
                "Contoso > Sales > East|3|East|Sales|Yes|0|0|1"
            }, Lines(new TeamRoleInspectionService(_fake).ExportBusinessUnits()));
        }

        [Fact]
        public void BusinessUnits_WithAParentThatMayNotBeRead_AreStillThere()
        {
            BusinessUnit(Sales, "Sales", Root, "Contoso");

            Assert.Equal("(not readable) > Sales|1|Sales|Contoso|No|0|0|0", Assert.Single(Lines(new TeamRoleInspectionService(_fake).ExportBusinessUnits())));
        }

        [Theory]
        [InlineData("plain", "plain")]
        [InlineData("a;b", "\"a;b\"")]
        [InlineData("a,b", "a,b")]
        [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
        [InlineData("two\nlines", "\"two\nlines\"")]
        [InlineData("=1+1", "'=1+1")]
        [InlineData("@x;y", "\"'@x;y\"")]
        [InlineData(null, "")]
        public void Csv_KeepsEveryValueInItsCell_AndNeverMakesAFormula(string value, string expected)
        {
            var table = new ExportTable("A", "B");
            table.Rows.Add(new[] { value, "end" });

            Assert.Equal("A;B\r\n" + expected + ";end\r\n", table.ToCsv(";"));
        }

        [Fact]
        public void FileName_HasNoCharacterThatWindowsRefuses()
        {
            Assert.Equal("Roles - Contoso_ Test_UAT - 2026-01-02.csv", ExportTable.FileName("Roles", "Contoso: Test/UAT", new DateTime(2026, 1, 2)));
        }
    }
}
