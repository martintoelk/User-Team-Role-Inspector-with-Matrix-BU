using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class UnitTreeTests
    {
        private static bool IsMore(TreeRow row) => row.Kind == TreeRowKind.MoreHeld || row.Kind == TreeRowKind.MoreUnits;

        private static readonly Dictionary<string, Guid> Ids = new Dictionary<string, Guid>();

        private static Guid Id(string name)
        {
            lock (Ids) return Ids.TryGetValue(name, out var id) ? id : Ids[name] = Guid.NewGuid();
        }

        private static BusinessUnitItem Unit(string name, int level, bool isDisabled = false, string parent = null) =>
            new BusinessUnitItem { Id = Id(name), Name = name, Level = level, IsDisabled = isDisabled, ParentId = parent == null ? (Guid?)null : Id(parent) };

        private static string[] Say(UnitTree tree) => tree.Rows().Select(row => new string(' ', row.Depth) + string.Join(" | ", new[] { row.Name, row.Home }.Concat(row.Remarks).Concat(new[] { row.Note }).Where(text => text.Length > 0))).ToArray();

        [Fact]
        public void User_ShowsARoleOnceHoweverManyWaysThereAre_AndWhatCannotBeRead()
        {
            Assignment Has(string role, string unit, string team = null) => new Assignment
            {
                RoleId = Id(role), RoleName = role, RoleBusinessUnitId = Id(unit), RoleBusinessUnitName = unit,
                Source = team == null ? AssignmentSource.Direct : AssignmentSource.Team, SourceTeamId = team == null ? (Guid?)null : Id(team), SourceTeamName = team
            };
            var answer = Answer.Of(new UserItem(), new UserRoleInspectionResult
            {
                HomeBusinessUnitId = Id("B"), HomeBusinessUnitName = "B",
                Assignments = { Has("Reader", "A"), Has("Reader", "A", "Team 2"), Has("Reader", "A", "Team 1"), Has("Writer", "Z", "Team 1") }
            });
            var tree = new UnitTree(new[] { Unit("A", 1, parent: "Top"), Unit("B", 2, true), Unit("C", 2) }, answer.Marks);

            Assert.Equal(new[]
            {
                "A | parent not readable | 1 role",
                " Reader | Direct, through teams Team 1, Team 2",
                " B | User's business unit | disabled",
                " C",
                "Z | not readable, or new | 1 role",
                " Writer | Through team Team 1"
            }, Say(tree));
            Assert.Equal("Roles belong to 1 of 3 business units and to 1 that you may not read. Depending on its access levels, a role can also reach others. A role held in several ways is shown once.", tree.Places);
            var rows = tree.Rows();
            Assert.Equal("A, parent not readable, 1 role, level 1, open", rows[0].Spoken);
            Assert.Equal("Reader, Direct, through teams Team 1, Team 2", rows[1].Spoken);
            Assert.Equal("B, User's business unit, disabled, level 2", rows[2].Spoken);
            Assert.Equal(new[] { "also through team Team 2 and through team Team 1", "also direct and through team Team 1", "also direct and through team Team 2", "" }, answer.Groups.SelectMany(group => group.Rows).Select(row => row.Also));
        }

        [Fact]
        public void Role_ShowsTeamsAndUsers_AndCountsWhatItHides()
        {
            var users = Enumerable.Range(0, 12).Select(i => new TeamMemberItem { UserId = Id("P" + i), Name = $"P{i:00}", BusinessUnitId = Id("B"), BusinessUnitName = "B" }).ToList();
            var answer = Answer.Of(new RoleItem(), new RoleDetailResult
            {
                BusinessUnitId = Id("A"), BusinessUnitName = "A", Users = users,
                Teams = { new RoleTeamItem { Id = Id("T"), Name = "T", BusinessUnitId = Id("B"), BusinessUnitName = "B", Members = { users[3] } } }
            }, new RoleItem[0]);
            var tree = new UnitTree(new[] { Unit("A", 1), Unit("B", 2), Unit("C", 2), Unit("D", 3) }, answer.Marks);

            Assert.Equal(new[] { "A | Role's business unit", " B | 1 team, 12 users", "  T | Team with 1 member" }, Say(tree).Take(3));
            Assert.Contains("  P03 | Direct, through team T", Say(tree));
            var more = tree.Rows().Single(IsMore);
            Assert.Equal("Show 5 more", more.Name);
            Assert.Equal(17, tree.Fill(more.Key).Rows().Count);
            Assert.Equal("Users and teams with this role are in 1 of 4 business units. What the role reaches depends on its own business unit, A, and on its access levels.", tree.Places);
            tree = tree.Toggle(Id("A")).Toggle(Id("C"));
            Assert.Equal(new[] { "A | Role's business unit | 1 team, 12 users below" }, Say(tree));
            Assert.Equal(" C | 1 business unit below", Say(tree.Toggle(Id("A"))).Last());
        }

        [Fact]
        public void LargeTree_FoldsWhatHasNothingToDoWithTheRecord()
        {
            var units = new[] { Unit("A", 1) }.Concat(Enumerable.Range(10, 30).Select(i => Unit("B" + i, 2))).Concat(new[] { Unit("C", 2) }).ToList();
            Held Reader(string unit) => new Held(new Target(Mode.Role, Id("Reader in " + unit), "Reader"), "Direct", Id(unit), unit);
            var tree = new UnitTree(units, new Marks(Mode.User, Id("C"), "C", new[] { Reader("B20"), Reader("Z") }));

            Assert.Equal(new[] { "A", " B20 | 1 role", "  Reader | Direct", " C | User's business unit", " Show 29 other business units", "Z | not readable, or new | 1 role", " Reader | Direct" }, Say(tree));
            Assert.Equal(new[] { "A", " B10", " B11" }, Say(tree.Fill(tree.Rows()[4].Key)).Take(3));
            Assert.Equal(new[] { "A | 30 other business units below", " B20 | 1 role", "  Reader | Direct" }, Say(tree.Search("reader b20")));
            Assert.Equal(32, new UnitTree(units).Rows().Count);
            Assert.Equal("", new UnitTree(units).Places);
        }

        [Fact]
        public void TheArrows_GoIntoARow_AndBackOut()
        {
            var rows = new UnitTree(new[] { Unit("A", 1), Unit("B", 2) }).Rows();

            Assert.Equal(1, UnitTree.Side(rows, 0, true).GoTo);
            Assert.Equal(Id("A"), UnitTree.Side(rows, 0, false).Toggle);
            Assert.Equal(0, UnitTree.Side(rows, 1, false).GoTo);
        }

        [Fact]
        public void ASearch_LeavesTheTreeAsItWas()
        {
            var tree = new UnitTree(new[] { Unit("A", 1), Unit("B", 2), Unit("C", 3) }).Toggle(Id("B"));

            Assert.Equal(Say(tree), Say(tree.Search("c").Search("")));
        }

        [Fact]
        public void ManyPeopleInOneBusinessUnit_AreQuick()
        {
            var clock = Stopwatch.StartNew();
            var held = Enumerable.Range(0, 40000).Select(i => new Held(new Target(Mode.User, Guid.NewGuid(), "P" + i), "", Id("A"), "A"));
            var tree = new UnitTree(new[] { Unit("A", 1) }, new Marks(Mode.Role, Id("A"), "A", held));
            Assert.Equal(10, tree.Rows().Count);
            Assert.Equal(10, tree.Search("p1").Rows().Count);
            Assert.True(clock.ElapsedMilliseconds < 5000, clock.ElapsedMilliseconds + " ms");
        }
    }
}
