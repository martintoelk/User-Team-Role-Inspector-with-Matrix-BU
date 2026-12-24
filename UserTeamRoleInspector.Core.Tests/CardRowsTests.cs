using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class CardRowsTests
    {
        private static Assignment Role(string role, string businessUnit, string team = null, string teamBusinessUnit = null) => new Assignment
        {
            RoleName = role,
            RoleBusinessUnitName = businessUnit,
            Source = team == null ? AssignmentSource.Direct : AssignmentSource.Team,
            SourceTeamName = team,
            TeamBusinessUnitName = teamBusinessUnit
        };

        private static readonly Guid Root = Guid.NewGuid(), Europe = Guid.NewGuid(), Hidden = Guid.NewGuid();
        private static readonly BusinessUnitItem[] Units =
        {
            new BusinessUnitItem { Id = Root, Name = "Contoso", Level = 1 },
            new BusinessUnitItem { Id = Europe, Name = "Europe", Level = 2, ParentId = Root, IsDisabled = true }
        };

        private static string[] Tree(IEnumerable<CardRow> rows) =>
            rows.Select(r => $"{r.Indent} {r.Title} [{string.Join("; ", r.Pills.Select(p => p.Text))}]").ToArray();

        [Fact]
        public void Hierarchy_MarksWhereTheUserSits_AndWhereTheirRolesApply()
        {
            Assignment Held(AssignmentSource source, Guid unit, string role) => new Assignment { Source = source, RoleBusinessUnitId = unit, RoleName = role };
            var rows = CardRows.HierarchyForUser(Units, new UserRoleInspectionResult
            {
                HomeBusinessUnitId = Europe,
                // "Sales" through two teams is one pill.
                Assignments = { Held(AssignmentSource.Team, Root, "Sales"), Held(AssignmentSource.Direct, Root, "Sales"), Held(AssignmentSource.Team, Root, "Sales"), Held(AssignmentSource.Direct, Europe, "Basic") }
            });

            Assert.Equal(new[]
            {
                "0 Roles belong to 2 of 2 business units: Contoso, Europe. Depending on its access levels, a role can also reach others. []",
                "0 Contoso [Sales (direct); Sales (through team)]",
                "1 Europe [Disabled; User's business unit; Basic (direct)]"
            }, Tree(rows));
            Assert.Equal("Europe, level 2, Disabled, User's business unit, Basic (direct)", rows[2].Spoken);
        }

        [Fact]
        public void Hierarchy_NamesOnlyTheFirstBusinessUnits_AndSaysWhatIsSpecial()
        {
            var units = Enumerable.Range(1, 9).Select(i => new BusinessUnitItem { Id = Guid.NewGuid(), Name = "U" + i, Level = i, ParentId = Hidden }).ToArray();
            var rows = CardRows.HierarchyForTeam(units, new TeamDetailResult { BusinessUnitId = units[0].Id, Roles = units.Take(7).Select(u => new TeamRoleItem { RoleBusinessUnitId = u.Id, RoleName = "R" }).ToList() });

            Assert.StartsWith("Roles belong to 7 of 9 business units: U1, U2, U3, U4, U5 and 2 more.", rows[0].Title);
            Assert.Equal("0 U1 [Parent not readable; Team's business unit; R]", Tree(rows)[1]);
            Assert.Equal("7 U8 [Level 8]", Tree(rows)[8]);
        }

        [Fact]
        public void Hierarchy_OfATeam_NamesTheBusinessUnitsItCanNotShow()
        {
            var rows = CardRows.HierarchyForTeam(Units, new TeamDetailResult
            {
                BusinessUnitId = Hidden,
                BusinessUnitName = "Secret",
                Roles = { new TeamRoleItem { RoleBusinessUnitId = Hidden, RoleBusinessUnitName = "Secret" }, new TeamRoleItem { RoleBusinessUnitId = Root, RoleBusinessUnitName = "Contoso", RoleName = "Basic" } }
            });

            Assert.Equal(new[] { "0 Not in this tree, because you may not read them or they are new: Secret []", "0 Contoso [Basic]", "1 Europe [Disabled]" }, Tree(rows).Skip(1));
        }

        [Fact]
        public void Hierarchy_WithoutASelection_HasNoMarks()
        {
            Assert.Equal(new[] { "0 Contoso []", "1 Europe [Disabled]" }, Tree(CardRows.Hierarchy(Units)));
        }

        private static List<CardRow> User(params Assignment[] assignments) =>
            CardRows.ForUser(new UserRoleInspectionResult { HomeBusinessUnitName = "Europe", Assignments = assignments.ToList() });

        [Fact]
        public void ForUser_MergesTheBusinessUnitsOfARole_AndMarksTheOwnOneInWords()
        {
            var rows = User(Role("Reader", "Retail"), Role("Reader", "Europe"));

            Assert.Equal(new[] { "Europe (own)", "Retail" }, rows[1].Pills.Select(p => p.Text));
            Assert.Equal(new[] { CardPillStyle.Home, CardPillStyle.Neutral }, rows[1].Pills.Select(p => p.Style).ToArray());
            Assert.Equal(2, rows[0].Count);
        }

        [Fact]
        public void ForUser_EveryRowSaysInWordsWhatItShows()
        {
            var rows = User(Role("Reader", "Retail"), Role("Reader", "Europe"), Role("Editor", "Europe", "Sales", "Retail"));

            Assert.Equal(new[]
            {
                "Direct roles, 2",
                "Reader, direct, business units Europe (own), Retail",
                "Through team Sales, Retail, 1",
                "Editor, through team Sales, business unit Europe (own)"
            }, rows.Take(4).Select(r => r.Spoken));
            Assert.StartsWith("Roles from Microsoft Entra group teams", rows.Last().Spoken);
        }

        [Fact]
        public void ForUser_KeepsTheSameRoleThroughTwoTeamsApart()
        {
            var rows = User(Role("Reader", "Europe", "A", "Europe"), Role("Reader", "Europe", "B", "Europe"));

            Assert.Equal(2, rows.Count(r => r.Kind == CardRowKind.Entry));
        }

        [Fact]
        public void ForUser_WithoutRoles_SaysSoForBothSources()
        {
            Assert.Equal(new[] { CardRowKind.Section, CardRowKind.Note, CardRowKind.Section, CardRowKind.Note, CardRowKind.Note }, User().Select(r => r.Kind).ToArray());
        }

        [Fact]
        public void ForTeam_ListsRolesThenMembers_AndMarksDisabledOnes()
        {
            var rows = CardRows.ForTeam(new TeamDetailResult
            {
                BusinessUnitName = "Europe",
                Roles = { new TeamRoleItem { RoleName = "Reader", RoleBusinessUnitName = "Europe" } },
                Members = { new TeamMemberItem { Name = "Avery" }, new TeamMemberItem { Name = "Blake", IsDisabled = true } }
            });

            Assert.Equal(new[]
            {
                "Roles of the team, 1", "Reader, business unit Europe (own)", "Members, 2", "Avery", "Blake, disabled"
            }, rows.Select(r => r.Spoken));
        }

        [Fact]
        public void ForTeam_SaysThatEntraDecidesWhoIsAMember()
        {
            Assert.StartsWith("Microsoft Entra group team", CardRows.ForTeam(new TeamDetailResult { IsGroupTeam = true }).Last().Spoken);
            Assert.Equal("None", CardRows.ForTeam(new TeamDetailResult()).Last().Spoken);
        }
    }

    public class RowNavigationTests
    {
        private static readonly int[] Tops = { 0, 25, 50, 100, 125, 150 };

        [Theory]
        [InlineData(0, -1, 1, -1)]   // no rows
        [InlineData(6, -1, 1, 0)]    // nothing current yet
        [InlineData(6, 2, 1, 3)]
        [InlineData(6, 5, 1, 5)]
        [InlineData(6, 0, -1, 0)]
        public void Step_StaysInTheList(int count, int current, int by, int expected) =>
            Assert.Equal(expected, RowNavigation.Step(count, current, by));

        [Theory]
        [InlineData(0, 80, true, 2)]
        [InlineData(5, 80, false, 3)]
        [InlineData(5, 80, true, 5)]
        [InlineData(2, 10, true, 3)]   // a view smaller than a row still moves on
        [InlineData(-1, 80, true, 0)]
        public void Page_GoesAboutOneScreen(int current, int view, bool down, int expected) =>
            Assert.Equal(expected, RowNavigation.Page(Tops, current, view, down));

        [Theory]
        [InlineData(100, 25, 80, 0, 45)]    // below: just far enough
        [InlineData(25, 25, 80, 60, 25)]    // above
        [InlineData(50, 25, 80, 10, 10)]    // already visible
        [InlineData(50, 200, 80, 0, 50)]    // taller than the view
        public void OffsetToShow_MovesAsLittleAsNeeded(int top, int height, int view, int offset, int expected) =>
            Assert.Equal(expected, RowNavigation.OffsetToShow(top, height, view, offset));
    }
}
