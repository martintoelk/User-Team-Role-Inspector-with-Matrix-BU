using System;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class AnswerTests
    {
        private static readonly Guid Europe = Guid.NewGuid(), Retail = Guid.NewGuid(), West = Guid.NewGuid(), East = Guid.NewGuid(), Reader = Guid.NewGuid();

        private static Assignment Role(string role, Guid unit, Guid? team = null, string teamName = null) => new Assignment
        {
            RoleId = role == "Reader" && unit == Europe ? Reader : Guid.NewGuid(),
            RoleName = role,
            RoleBusinessUnitId = unit,
            RoleBusinessUnitName = unit == Europe ? "Europe" : "Retail",
            Source = team == null ? AssignmentSource.Direct : AssignmentSource.Team,
            SourceTeamId = team,
            SourceTeamName = teamName,
            TeamBusinessUnitName = team == null ? null : "Retail"
        };

        private static Answer User(params Assignment[] assignments) => Answer.Of(
            new UserItem { Id = Guid.NewGuid(), Name = "Megan", DirectCount = 1 },
            new UserRoleInspectionResult { UserName = "Megan", HomeBusinessUnitId = Europe, HomeBusinessUnitName = "Europe", Assignments = assignments.ToList() });

        private static string[] Shown(Answer answer, string find = "", bool byUnit = false, bool isDown = false) =>
            answer.Lines(find, byUnit, isDown).Select(line => line.Spoken).ToArray();

        [Fact]
        public void User_SaysWhereEveryRoleComesFrom_AndMarksTheOwnBusinessUnitInWords()
        {
            var answer = User(Role("Reader", Retail), Role("Reader", Europe), Role("Editor", Europe, West, "West"));

            Assert.Equal("Megan has 3 roles", answer.Sentence);
            Assert.Equal("2 direct roles, 1 through teams. Business unit: Europe.", answer.Facts);
            Assert.Equal(new[]
            {
                "Direct roles, 2",
                "Reader, business unit Europe (own), Direct roles",
                "Reader, business unit Retail, Direct roles",
                "Through team West, 1, Retail, Enter shows this team",
                "Editor, business unit Europe (own), Through team West"
            }, Shown(answer));
            Assert.Equal(2, answer.OwnRoles.Count);
            Assert.Equal("Direct 1 in the list, 2 here; Through teams 0 in the list, 1 here", answer.Differences);
        }

        [Fact]
        public void User_TwoTeamsWithOneName_StayApart()
        {
            var answer = User(Role("Reader", Europe, West, "Sales"), Role("Reader", Europe, East, "Sales"));

            Assert.Equal(new[] { "Direct roles", "Through team Sales", "Through team Sales" }, answer.Groups.Select(group => group.Title));
            Assert.Equal(new Guid?[] { null, West, East }, answer.Groups.Select(group => group.Opens?.Id));
        }

        [Fact]
        public void WithoutRoles_ItSaysNone()
        {
            Assert.Equal(new[] { "Direct roles, 0", "None, Direct roles" }, Shown(User()));
        }

        [Fact]
        public void Lines_SearchFindsAllWords_AndATeamThatMatchesKeepsItsRows()
        {
            var answer = User(Role("Reader", Retail), Role("Editor", Europe, West, "West"), Role("Writer", Retail, West, "West"));

            Assert.Equal(new[] { "Direct roles, 1", "Reader, business unit Retail, Direct roles" }, Shown(answer, "retail read"));
            Assert.Equal(3, Shown(answer, "WEST").Length);
            Assert.Empty(Shown(answer, "zzz"));
        }

        [Fact]
        public void Lines_AreSortedInsideTheirGroup()
        {
            var answer = User(Role("B", Europe), Role("A", Retail), Role("C", Europe));
            string Names(bool byUnit, bool isDown) => string.Concat(answer.Lines("", byUnit, isDown).Where(line => line.Row != null).Select(line => line.Name));

            Assert.Equal("ABC", Names(false, false));
            Assert.Equal("CBA", Names(false, true));
            Assert.Equal("BCA", Names(true, false));
            Assert.Equal("ABC", Names(true, true));
        }

        [Fact]
        public void Team_ListsRolesThenMembers_AndEveryRowTurnsTheQuestionAround()
        {
            var ada = Guid.NewGuid();
            var answer = Answer.Of(new TeamItem { Id = West, Name = "West", RoleCount = 1, MemberCount = 1 }, new TeamDetailResult
            {
                TeamName = "West", BusinessUnitId = Europe, BusinessUnitName = "Europe", IsGroupTeam = true,
                Roles = { new TeamRoleItem { RoleId = Reader, RoleName = "Reader", RoleBusinessUnitId = Europe, RoleBusinessUnitName = "Europe" } },
                Members = { new TeamMemberItem { UserId = ada, Name = "Ada", BusinessUnitName = "Retail", IsDisabled = true } }
            });

            Assert.Equal("West has 1 role and 1 member", answer.Sentence);
            Assert.Equal(new[] { "Roles of the team, 1", "Reader, business unit Europe (own), Roles of the team", "Members, 1", "Ada, disabled, business unit Retail, Members" }, Shown(answer));
            Assert.Equal(new[] { "", $"Role {Reader}", "", $"User {ada}" }, answer.Lines("", false, false).Select(line => line.Opens == null ? "" : $"{line.Opens.Mode} {line.Opens.Id}"));
            Assert.StartsWith("Microsoft Entra group team", answer.EntraNote);
            Assert.Equal("", answer.Differences);
        }
    }
}
