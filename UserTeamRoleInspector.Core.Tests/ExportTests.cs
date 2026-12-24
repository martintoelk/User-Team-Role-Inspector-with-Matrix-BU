using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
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

        /// <summary>Root > (1. "A" <b>, East > Deep), one without a readable parent.</summary>
        private static BusinessUnitDiagram Diagram()
        {
            var table = new ExportTable();
            table.Rows.Add(new[] { "Root", "1", "Root", null, "No", "1", "0", "2" });
            table.Rows.Add(new[] { "", "2", "1. \"A\" <b> & \u0001ß", "Root", "Yes", "0", "0", "1" });
            table.Rows.Add(new[] { "", "2", "East", "Root", "No", "3", "0", "1" });
            table.Rows.Add(new[] { "", "3", "Deep", "East", "No", "0", "0", "0" });
            table.Rows.Add(new[] { "(not readable) > Lost", "1", "Lost", "Hidden", "No", "0", "0", "0" });
            return new BusinessUnitDiagram(table);
        }

        [Fact]
        public void Mermaid_HasEveryBusinessUnitBelowItsParent_AndNoNameIsMarkup()
        {
            Assert.Equal(string.Join("\n",
                "flowchart LR",
                "    bu0[\"#8288;Root<br/>1 enabled user, 2 teams\"]",
                "    bu1[\"#8288;1#46; #34;A#34; #60;b#62; #38;  ß<br/>0 enabled users, 1 team, disabled\"]:::disabled",
                "    bu2[\"#8288;East<br/>3 enabled users, 1 team\"]",
                "    bu3[\"#8288;Deep<br/>0 enabled users, 0 teams\"]",
                "    bu4[\"#8288;Lost<br/>0 enabled users, 0 teams, parent not readable\"]",
                "    bu0 --> bu1",
                "    bu0 --> bu2",
                "    bu2 --> bu3",
                "    classDef disabled stroke-dasharray: 4 4",
                ""), Diagram().ToMermaid());
        }

        [Fact]
        public void Diagrams_TakeAnyName()
        {
            var table = new ExportTable();
            table.Rows.Add(new[] { "", "1", "A\uFFFE\uD83DB \uD83D\uDE00" + new string('x', 200), null, "No", "0", "0", "0" });
            var diagram = new BusinessUnitDiagram(table);

            var name = ((string)XElement.Parse(diagram.ToDrawio()).Descendants("mxCell").Last().Attribute("value")).Split('\n')[0];
            Assert.StartsWith("A  B \uD83D\uDE00x", name);
            Assert.EndsWith("x…", name);
            Assert.Equal(80, name.Length);
        }

        [Fact]
        public void AStoppedExport_ReadsNoFurtherPage()
        {
            var stop = new CancellationTokenSource();
            stop.Cancel();
            Assert.Throws<OperationCanceledException>(() => new TeamRoleInspectionService(_fake, stop.Token).ExportUsers());
        }

        [Fact]
        public void Mermaid_SaysWhenItIsTooBig()
        {
            var table = new ExportTable();
            table.Rows.Add(new[] { "", "1", "Root", null, "No", "0", "0", "0" });
            for (var i = 0; i < 500; i++) table.Rows.Add(new[] { "", "2", "U", "Root", "No", "0", "0", "0" });
            Assert.False(BusinessUnitDiagram.IsTooBigForMermaid(new BusinessUnitDiagram(table).ToMermaid()));
            table.Rows.Add(table.Rows[1]);
            Assert.True(BusinessUnitDiagram.IsTooBigForMermaid(new BusinessUnitDiagram(table).ToMermaid()));
        }

        [Fact]
        public void Drawio_HasEveryBusinessUnit_WithoutOverlap_AndConnectedToItsParent()
        {
            var cells = XElement.Parse(Diagram().ToDrawio()).Descendants("mxCell").ToList();
            var boxes = cells.Where(c => (string)c.Attribute("vertex") == "1").ToList();

            Assert.Equal(new[] { "Root", "1. \"A\" <b> &  ß", "East", "Deep", "Lost" }, boxes.Select(b => ((string)b.Attribute("value")).Split('\n')[0]));
            Assert.Equal(5, boxes.Select(b => (string)b.Element("mxGeometry").Attribute("x") + "/" + (string)b.Element("mxGeometry").Attribute("y")).Distinct().Count());
            Assert.Equal(new[] { "0/50", "280/0", "280/100", "560/100", "0/200" }, boxes.Select(b => (string)b.Element("mxGeometry").Attribute("x") + "/" + (string)b.Element("mxGeometry").Attribute("y")));
            Assert.Equal(new[] { "bu0>bu1", "bu0>bu2", "bu2>bu3" }, cells.Where(c => (string)c.Attribute("edge") == "1").Select(c => (string)c.Attribute("source") + ">" + (string)c.Attribute("target")));
        }

        [Theory]
        [InlineData("plain", "plain")]
        [InlineData("a;b", "\"a;b\"")]
        [InlineData("a,b", "a,b")]
        [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
        [InlineData("two\nlines", "\"two\nlines\"")]
        [InlineData("=1+1", "'=1+1")]
        [InlineData("@x;y", "\"'@x;y\"")]
        [InlineData("Sales,=1+1,x", "Sales,'=1+1,x")]
        [InlineData("Sales;=1+1", "\"Sales;'=1+1\"")]
        [InlineData(" ＝1", " '＝1")]
        [InlineData("A - B, C-D", "A - B, C-D")]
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

        /// <summary>Reads a file like Excel: quotes only count at the start of a value, and what follows them is added.</summary>
        private static IEnumerable<string> ReadLikeExcel(string csv, char separator)
        {
            for (var at = 0; at <= csv.Length; at++)
            {
                var value = "";
                if (at < csv.Length && csv[at] == '"')
                {
                    for (at++; at < csv.Length; at++)
                    {
                        if (csv[at] != '"') value += csv[at];
                        else if (at + 1 < csv.Length && csv[at + 1] == '"') value += csv[at++];
                        else break;
                    }
                    at++;
                }
                while (at < csv.Length && csv[at] != separator && csv[at] != '\r' && csv[at] != '\n') value += csv[at++];
                yield return value;
            }
        }

        [Fact]
        public void Csv_NeverMakesAFormula_WhicheverSeparatorItIsOpenedWith()
        {
            var random = new Random(1);
            const string signs = "a,;\t\r\n\" =+-@＝'";
            string Name() => new string(Enumerable.Range(0, random.Next(8)).Select(_ => signs[random.Next(signs.Length)]).ToArray());
            for (var run = 0; run < 20000; run++)
            {
                var table = new ExportTable("A", "B");
                table.Rows.Add(new[] { Name(), Name() });
                foreach (var separator in new[] { ",", ";" })
                    foreach (var opened in ",;\t")
                        Assert.All(ReadLikeExcel(table.ToCsv(separator), opened), value => Assert.DoesNotMatch(@"^\s*[=+\-@＝＋－＠]", value));
            }
        }

        [Fact]
        public void Diagrams_HaveEveryBusinessUnitOnce_AfterItsParent_WithoutOverlap()
        {
            var random = new Random(2);
            for (var run = 0; run < 100; run++)
            {
                var fake = new FakeOrganizationService();
                var ids = Enumerable.Range(0, 1 + random.Next(25)).Select(_ => Guid.NewGuid()).ToArray();
                // -2 is no parent, -1 one that may not be read.
                var parents = ids.Select((_, i) => i == 0 ? -2 : random.Next(i + 1) - 1).ToArray();
                foreach (var i in Enumerable.Range(0, ids.Length).OrderBy(_ => random.Next()))
                {
                    var unit = new Entity("businessunit", ids[i]) { ["name"] = "Unit " + i, ["isdisabled"] = false };
                    if (parents[i] != -2)
                        unit["parentbusinessunitid"] = new EntityReference("businessunit", parents[i] < 0 ? Guid.NewGuid() : ids[parents[i]]) { Name = "Unit " + parents[i] };
                    fake.Seed(unit);
                }

                var table = new TeamRoleInspectionService(fake).ExportBusinessUnits();
                var order = table.Rows.Select(r => int.Parse(r[2].Substring(5))).ToList();
                Assert.Equal(Enumerable.Range(0, ids.Length), order.OrderBy(i => i));

                var diagram = new BusinessUnitDiagram(table);
                Assert.Equal(
                    order.Select((unit, row) => (unit, row)).Where(x => parents[x.unit] >= 0).Select(x => $"bu{order.IndexOf(parents[x.unit])} --> bu{x.row}"),
                    diagram.ToMermaid().Split('\n').Where(line => line.Contains(" --> ")).Select(line => line.Trim()));

                var boxes = XDocument.Parse(diagram.ToDrawio()).Descendants("mxGeometry").Where(g => g.Attribute("x") != null)
                    .Select(g => (X: (double)g.Attribute("x"), Y: (double)g.Attribute("y"), Height: (double)g.Attribute("height"))).ToList();
                Assert.Equal(ids.Length, boxes.Count);
                foreach (var column in boxes.GroupBy(b => b.X))
                    Assert.All(column.OrderBy(b => b.Y).Zip(column.OrderBy(b => b.Y).Skip(1), (a, b) => b.Y - a.Y - a.Height), gap => Assert.True(gap >= 0));
            }
        }
    }
}
