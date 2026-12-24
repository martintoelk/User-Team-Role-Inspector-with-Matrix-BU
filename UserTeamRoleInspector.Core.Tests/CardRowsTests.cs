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
            Assignment Held(AssignmentSource source, Guid unit) => new Assignment { Source = source, RoleBusinessUnitId = unit, RoleBusinessUnitName = "x" };
            var rows = CardRows.HierarchyForUser(Units, new UserRoleInspectionResult
            {
                HomeBusinessUnitId = Europe,
                Assignments = { Held(AssignmentSource.Direct, Root), Held(AssignmentSource.Team, Root), Held(AssignmentSource.Team, Root), Held(AssignmentSource.Direct, Europe) }
            });

            Assert.Equal(new[] { "0 Contoso [Direct roles: 1; Through teams: 2]", "1 Europe [disabled; User's business unit; Direct roles: 1]" }, Tree(rows));
            Assert.Equal("Europe, level 2, disabled, User's business unit, Direct roles: 1", rows[1].Spoken);
        }

        [Fact]
        public void Hierarchy_OfATeam_NamesTheBusinessUnitsItCanNotShow()
        {
            var rows = CardRows.HierarchyForTeam(Units, new TeamDetailResult
            {
                BusinessUnitId = Hidden,
                BusinessUnitName = "Secret",
                Roles = { new TeamRoleItem { RoleBusinessUnitId = Hidden, RoleBusinessUnitName = "Secret" }, new TeamRoleItem { RoleBusinessUnitId = Root, RoleBusinessUnitName = "Contoso" } }
            });

            Assert.Equal(new[] { "0 Not in this tree, because you may not read them or they are new: Secret []", "0 Contoso [Team roles: 1]", "1 Europe [disabled]" }, Tree(rows));
        }

        [Fact]
        public void Hierarchy_WithoutASelection_HasNoMarks()
        {
            Assert.Equal(new[] { "0 Contoso []", "1 Europe [disabled]" }, Tree(CardRows.Hierarchy(Units)));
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
                "Through team: Sales, Business unit: Retail, 1",
                "Editor, through team Sales, business unit Europe (own)"
            }, rows.Select(r => r.Spoken));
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
            Assert.Equal(new[] { CardRowKind.Section, CardRowKind.Note, CardRowKind.Section, CardRowKind.Note }, User().Select(r => r.Kind).ToArray());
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
                "Team roles, 1", "Reader, business unit Europe (own)", "Team members, 2", "Avery", "Blake, disabled"
            }, rows.Select(r => r.Spoken));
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
