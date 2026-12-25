using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    /// <summary>
    /// The first half goes through random trees with random clicks and searches, always the same ones, and checks the rules
    /// of <see cref="UnitTree"/> after every step. The Power Platform ToolBox version has the same tests.
    /// </summary>
    public class UnitTreeTests
    {
        private sealed class World
        {
            private static readonly string[] Words = { "Sales", "Service", "Europe", "North", "Desk" };
            private readonly Random _random;
            public readonly List<BusinessUnitItem> Units = new List<BusinessUnitItem>();
            public readonly Marks Marks;
            public UnitTree Tree;

            public World(int seed)
            {
                _random = new Random(seed);
                var size = new[] { 0, 1, 4, 12, 40 }[Below(5)];
                for (var i = 0; i < size; i++)
                    Units.Add(new BusinessUnitItem { Id = Guid.NewGuid(), Name = SomeName(), ParentId = Below(9) == 0 ? Guid.NewGuid() : (Guid?)null, IsDisabled = Below(6) == 0, Level = i == 0 ? 1 : 1 + Below(Units[i - 1].Level + 1) });
                if (Below(6) > 0)
                {
                    // Some of them are in business units that can't be read.
                    var secret = new[] { Guid.NewGuid(), Guid.NewGuid() };
                    (Guid Id, string Name) Place()
                    {
                        if (size == 0 || Below(8) == 0) return (secret[Below(2)], "Secret");
                        var unit = Units[Below(size)];
                        return (unit.Id, unit.Name);
                    }
                    var held = Enumerable.Range(0, new[] { 0, 2, 10, 60 }[Below(4)]).Select(_ =>
                    {
                        var (id, name) = size > 0 && Below(3) > 0 ? (Units[0].Id, Units[0].Name) : Place();
                        return new Held(new Target((Mode)Below(3), Guid.NewGuid(), SomeName()), Below(2) == 0 ? "Direct" : "Through team " + SomeName(), id, name, Below(9) == 0);
                    }).ToList();
                    var home = Place();
                    Marks = new Marks(Mode.User, home.Id, home.Name, held);
                }
                Tree = new UnitTree(Units, Marks);
            }

            public int Below(int limit) => _random.Next(limit);

            private string SomeName() => $"{Words[Below(5)]} {Words[Below(5)]}";

            public IReadOnlyList<Held> Held => Marks?.Held ?? new Held[0];

            public void Step()
            {
                var rows = Tree.Rows();
                var row = rows.Count == 0 ? null : rows[Below(rows.Count)];
                switch (Below(7))
                {
                    case 0:
                    case 1:
                        Tree = Tree.Toggle(row?.UnitId ?? Guid.NewGuid());
                        break;
                    case 2:
                        Tree = Tree.Fill((rows.FirstOrDefault(IsMore) ?? row)?.Key ?? "unknown");
                        break;
                    case 3:
                        Tree = Tree.OpenAll();
                        break;
                    case 4:
                        Tree = Tree.CloseAll();
                        break;
                    case 5:
                        Tree = Tree.Search("", row?.Key);
                        break;
                    default:
                        Tree = Tree.Search(new[] { "sales", "eur nor", " ", "secret", "zzz", "disabled" }[Below(6)]);
                        break;
                }
            }
        }

        private static bool IsMore(TreeRow row) => row.Kind == TreeRowKind.MoreHeld || row.Kind == TreeRowKind.MoreUnits;

        private static bool IsUnit(TreeRow row) => row.Kind == TreeRowKind.Unit;

        /// <summary>Everything there is.</summary>
        private static List<TreeRow> Whole(UnitTree tree) => tree.Search("").OpenAll().Rows();

        /// <summary>The first row after this one that isn't below it.</summary>
        private static int EndOf(IReadOnlyList<TreeRow> rows, int at)
        {
            var end = at + 1;
            while (end < rows.Count && rows[end].Depth > rows[at].Depth) end++;
            return end;
        }

        private static string[] Keys(IEnumerable<TreeRow> rows) => rows.Select(row => row.Key).ToArray();

        /// <summary>All that can be seen of the rows.</summary>
        private static string[] Seen(UnitTree tree) => tree.Rows().Select(row => $"{row.Key} {row.Spoken} {string.Concat(row.Guides.Select(goesOn => goesOn ? "|" : "."))} {row.Count}").ToArray();

        private static void Check(World world)
        {
            var tree = world.Tree;
            var rows = tree.Rows();
            Assert.Equal(rows.Count, rows.Select(row => row.Key).Distinct().Count());
            for (var at = 0; at < rows.Count; at++)
            {
                var row = rows[at];
                // The row above is a neighbour, the parent, or deeper. So every row has all its parents above it.
                Assert.True(row.Depth <= (at == 0 ? 0 : rows[at - 1].Depth + 1));
                if (row.Depth > 0)
                {
                    var parent = rows.Take(at).Last(one => one.Depth < row.Depth);
                    Assert.True(IsUnit(parent), "only a business unit has something below it");
                    if (!IsUnit(row)) Assert.Equal(parent.UnitId, row.UnitId);
                }
                // The lines go on exactly as long as another row on the same level follows.
                for (var step = 0; step < row.Depth; step++)
                    Assert.Equal(row.Guides[step], rows.Skip(at + 1).FirstOrDefault(one => one.Depth <= step + 1)?.Depth == step + 1);
                if (IsUnit(row) && row.IsOpen != null) Assert.Equal(row.IsOpen, EndOf(rows, at) > at + 1);
                if (at > 0 && row.Held != null && rows[at - 1].Held is Held before)
                {
                    int Kind(Held one) => Array.IndexOf(new[] { Mode.Role, Mode.Team, Mode.User }, one.Opens.Mode);
                    Assert.True(Kind(before) < Kind(row.Held) || Kind(before) == Kind(row.Held) && StringComparer.CurrentCultureIgnoreCase.Compare(before.Name, row.Name) <= 0, "sorted");
                }
            }

            // Quiet means that neither the unit nor anything below it has to do with the record.
            var whole = Whole(tree);
            var busy = new HashSet<Guid>(world.Held.Select(one => one.UnitId));
            if (world.Marks != null) busy.Add(world.Marks.HomeId);
            for (var at = 0; at < whole.Count; at++)
                if (IsUnit(whole[at])) Assert.Equal(world.Marks != null && !whole.Skip(at).Take(EndOf(whole, at) - at).Any(one => IsUnit(one) && busy.Contains(one.UnitId)), whole[at].IsQuiet);
            Assert.Equal(world.Units.Select(unit => unit.Id).Concat(busy).Distinct().Count(), whole.Count(IsUnit));
            Assert.Equal(world.Held.Count, whole.Count(row => row.Held != null));
            Assert.NotEqual(true, UnitTree.OpensAll(whole));

            // The rows come in the order of the whole tree, whatever is closed or searched.
            var order = whole.Select((row, at) => (row.Key, At: at)).ToDictionary(each => each.Key, each => each.At);
            var places = rows.Where(row => !IsMore(row)).Select(row => order[row.Key]).ToList();
            Assert.Equal(places.OrderBy(at => at), places);

            if (tree.IsSearch) CheckSearch(world, rows);
            else CheckNothingIsLost(world, rows);
        }

        /// <summary>What is not on the screen is below a closed row, or counted by "Show more".</summary>
        private static void CheckNothingIsLost(World world, List<TreeRow> rows)
        {
            var open = new HashSet<Guid>(rows.Where(row => row.IsOpen == true).Select(row => row.UnitId));
            Assert.Equal(world.Held.Count(one => open.Contains(one.UnitId)), rows.Count(row => row.Held != null) + rows.Where(row => row.Kind == TreeRowKind.MoreHeld).Sum(row => row.Count));
            for (var at = 0; at < rows.Count; at++)
            {
                var row = rows[at];
                if (row.Kind == TreeRowKind.MoreHeld) Assert.True(rows.Count(one => one.Held?.UnitId == row.UnitId) + row.Count > UnitTree.Long);
                if (row.Kind != TreeRowKind.MoreUnits) continue;
                // Only business units that have nothing to do with the record can be left out together.
                var added = world.Tree.Fill(row.Key).Rows().Where(one => one.Depth == row.Depth && rows.All(old => old.Key != one.Key)).ToList();
                Assert.Equal(row.Count, added.Count);
                Assert.All(added, one => Assert.True(IsUnit(one) && one.IsQuiet));
                Assert.True(at == rows.Count - 1 || rows[at + 1].Depth < row.Depth, "at the end");
            }
        }

        private static void CheckSearch(World world, List<TreeRow> rows)
        {
            var words = world.Tree.Find.Trim().ToLower().Split(' ');
            int Shown(Guid unit) => rows.Where(row => row.UnitId == unit && !IsUnit(row)).Sum(row => Math.Max(1, row.Count));
            foreach (var unit in rows.Where(row => IsUnit(row) && row.IsHit)) Assert.Equal(world.Held.Count(one => one.UnitId == unit.UnitId), Shown(unit.UnitId));
            foreach (var one in world.Held.Where(one => words.All(word => $"{one.UnitName}\n{one.Name}\n{one.Note}".ToLower().Contains(word))))
                Assert.True(rows.Any(row => row.Held == one || row.Kind == TreeRowKind.MoreHeld && row.UnitId == one.UnitId), one.Name + " is found");
        }

        [Fact]
        public void Rules_HoldInEveryStateThatClicksAndSearchesLeadTo()
        {
            for (var seed = 1; seed <= 150; seed++)
            {
                var world = new World(seed);
                Check(world);
                // At first nothing that belongs to the record is hidden.
                var rows = world.Tree.Rows();
                Assert.All(world.Held, one => Assert.Contains(rows, row => IsUnit(row) && row.UnitId == one.UnitId && row.IsOpen == true));
                Assert.Equal(world.Marks == null ? 0 : 1, rows.Count(row => row.Home.Length > 0));
                // And in a large tree the rest is out of the way.
                if (world.Marks != null && world.Units.Count > 20) Assert.DoesNotContain(rows, row => row.IsQuiet && row.IsOpen == true);
                for (var count = 0; count < 12; count++)
                {
                    world.Step();
                    Check(world);
                }
            }
        }

        [Fact]
        public void Toggle_OpensAndClosesOnlyThatBranch_AndTwiceIsAsBefore()
        {
            for (var seed = 1; seed <= 150; seed++)
            {
                var world = new World(seed);
                world.Step();
                var rows = world.Tree.Rows();
                for (var at = 0; at < rows.Count; at++)
                {
                    if (!IsUnit(rows[at])) continue;
                    var once = world.Tree.Toggle(rows[at].UnitId);
                    if (rows[at].IsOpen == null || world.Tree.IsSearch)
                    {
                        Assert.Same(world.Tree, once);
                        continue;
                    }
                    var after = once.Rows();
                    Assert.Equal(Keys(rows.Take(at + 1)), Keys(after.Take(at + 1)));
                    Assert.Equal(Keys(rows.Skip(EndOf(rows, at))), Keys(after.Skip(EndOf(after, at))));
                    Assert.Equal(Seen(world.Tree), Seen(once.Toggle(rows[at].UnitId)));
                }
            }
        }

        [Fact]
        public void Search_LeavesTheTreeAsItWas_ButTheRowThatSomebodyWentToStays()
        {
            for (var seed = 1; seed <= 150; seed++)
            {
                var world = new World(seed);
                for (var count = 0; count < 4; count++) world.Step();
                var before = world.Tree.Search("");
                var searched = before.Search("sales");
                foreach (var unit in world.Units) Assert.Same(searched, searched.Toggle(unit.Id));
                Assert.Equal(Seen(before), Seen(searched.Search("")));

                searched = (seed % 2 == 0 ? before.CloseAll() : before).Search("sales");
                foreach (var row in searched.Rows())
                    Assert.Contains(searched.Search("", row.Key).Rows(), one => one.Key == row.Key || row.Kind == TreeRowKind.MoreHeld && one.UnitId == row.UnitId);
            }
        }

        [Fact]
        public void Side_GoesOneStep_AndNeverLeavesTheTree()
        {
            for (var seed = 1; seed <= 100; seed++)
            {
                var rows = new World(seed).Tree.Rows();
                for (var at = 0; at < rows.Count; at++)
                {
                    Sideways right = UnitTree.Side(rows, at, true), left = UnitTree.Side(rows, at, false);
                    if (right.GoTo is int inside) Assert.Equal(rows[at].Depth + 1, rows[inside].Depth);
                    if (left.GoTo is int above) Assert.True(IsUnit(rows[above]) && rows[above].Depth == rows[at].Depth - 1);
                    if (left.GoTo == null && left.Toggle == null) Assert.Equal(0, rows[at].Depth);
                    if (rows[at].IsOpen is bool isOpen) Assert.Equal(rows[at].UnitId, (isOpen ? left : right).Toggle);
                }
                Assert.Null(UnitTree.Side(rows, rows.Count, true).GoTo);
            }
        }

        /* ---- what it says ---- */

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
            // In the list, each of its rows names the other ways.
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
