using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class DeskTests
    {
        private static readonly UserItem Ada = new UserItem { Id = Guid.NewGuid(), Name = "Ada", BusinessUnitName = "West", DirectCount = 1, TeamCount = 1 };
        private static readonly UserItem Bob = new UserItem { Id = Guid.NewGuid(), Name = "Bob", BusinessUnitName = "East", TeamCount = 5, IsDisabled = true };
        private static readonly TeamItem Agents = new TeamItem { Id = Guid.NewGuid(), Name = "Agents", IsAgentTeam = true };
        private static readonly RoleItem Unused = new RoleItem { Id = Guid.NewGuid(), Name = "Unused" };

        private static readonly Dictionary<Mode, IReadOnlyList<IRecord>> Lists = new Dictionary<Mode, IReadOnlyList<IRecord>>
        {
            [Mode.User] = new IRecord[] { Ada, Bob }, [Mode.Team] = new IRecord[] { Agents }, [Mode.Role] = new IRecord[] { Unused }
        };

        private static Desk With(params Mode[] modes)
        {
            var desk = new Desk();
            foreach (var mode in modes) desk.Loaded(mode, Lists[mode], new BusinessUnitItem[0], null);
            return desk;
        }

        private static Answer AnswerFor(IRecord record) =>
            record is UserItem user ? Answer.Of(user, new UserRoleInspectionResult { UserName = user.Name })
            : record is TeamItem team ? Answer.Of(team, new TeamDetailResult())
            : Answer.Of((RoleItem)record, new RoleDetailResult(), new RoleItem[0]);

        [Fact]
        public void Rows_HideWhatTheCheckboxesSay_ButNeverTheChosenRecord()
        {
            var desk = With(Mode.User, Mode.Team, Mode.Role);
            Assert.Equal(new[] { Ada }, desk.Rows());

            foreach (var hidden in new IRecord[] { Bob, Agents, Unused })
            {
                desk.Want(new Target(hidden is UserItem ? Mode.User : hidden is TeamItem ? Mode.Team : Mode.Role, hidden.Id, hidden.Name));
                Assert.DoesNotContain(hidden, desk.Rows());
                Assert.Equal(NextStep.Read, desk.Next(out var record));
                desk.ReadStarts(record);
                Assert.Contains(hidden, desk.Rows());
            }
        }

        [Fact]
        public void Rows_SearchAndSort_AndWhatTheySay()
        {
            var desk = With(Mode.User);
            desk.HidesDisabled = false;
            string Shown() => string.Join(" | ", desk.Rows().Select(desk.Spoken));
            string Sorted(string header)
            {
                desk.Sort(desk.Columns.Select(column => column.Header).ToList().IndexOf(header));
                return string.Concat(desk.Rows().Select(row => row.Name[0]));
            }

            const string ada = "Ada, West, 2 roles, 1 direct role", bob = "Bob, disabled, East, 5 roles, 0 direct roles";
            Assert.Equal(ada + " | " + bob, Shown());
            Assert.Equal("BA", Sorted("Name"));
            Assert.Equal("AB", Sorted("Name"));
            Assert.Equal("BA", Sorted("Business unit"));
            Assert.Equal("AB", Sorted("Business unit"));
            Assert.Equal("AB", Sorted("Roles"));
            Assert.Equal("BA", Sorted("Roles"));
            Assert.Equal("BA", Sorted("Direct"));
            Assert.Equal("AB", Sorted("Direct"));
            Assert.Equal("5", desk.CellOf(desk.Rows()[1], 2));
            desk.Find = "a west";
            Assert.Equal(new[] { Ada }, desk.Rows());
        }

        [Fact]
        public void Rows_AreFoundBySignInNameAndKind_AndSayWhy()
        {
            UserItem User(string name, string signIn, bool isDisabled = false) => new UserItem { Id = Guid.NewGuid(), Name = name, SignInName = signIn, IsDisabled = isDisabled };
            var desk = new Desk { HidesDisabled = false, IgnoresAccessTeams = false };
            desk.Loaded(Mode.User, new IRecord[] { User("Ann", "ann@contoso.com"), User("Ann", "ann2@contoso.com", true), User("Bo", "bo@contoso.com") }, new BusinessUnitItem[0], null);
            string[] Found(string find)
            {
                desk.Find = find;
                return desk.Rows().Select(row => string.Join(" | ", new[] { row.Name }.Concat(desk.RemarksOf(row).Select(remark => remark.Text)))).ToArray();
            }

            // Only people with the same name need it, and those who were found by just that.
            Assert.Equal(new[] { "Ann | ann@contoso.com", "Ann | disabled | ann2@contoso.com", "Bo" }, Found(""));
            Assert.Equal(new[] { "Bo" }, Found("bo"));
            Assert.Equal(new[] { "Bo | bo@contoso.com" }, Found("BO@"));
            Assert.Equal(new[] { "Ann | disabled | ann2@contoso.com" }, Found("disabled"));
            desk.HidesDisabled = true;
            Assert.Empty(Found("ann2"));
            Assert.Equal("No user matches the search or filters. The filters hide 1 that the search would find.", desk.WhyNoRecords);
            Found("zzz");
            Assert.Equal("No user matches the search or filters.", desk.WhyNoRecords);

            desk.Open(Mode.Team);
            desk.Loaded(Mode.Team, new IRecord[] { new TeamItem { Id = Guid.NewGuid(), Name = "Owner" }, new TeamItem { Id = Guid.NewGuid(), Name = "Group", IsGroupTeam = true }, new TeamItem { Id = Guid.NewGuid(), Name = "Deal", IsAccessTeam = true } }, new BusinessUnitItem[0], null);
            Assert.Equal(new[] { "Owner", "Group | Entra group", "Deal | access team" }, Found(""));
            Assert.Equal(new[] { "Group | Entra group" }, Found("entra"));
        }

        [Theory]
        [InlineData(false, "ab--")]
        [InlineData(true, "ba--")]
        public void Rows_WithoutABusinessUnit_AreLastInBothDirections(bool isDown, string expected)
        {
            var desk = new Desk();
            desk.Loaded(Mode.User, new[] { "", "b", null, "a" }.Select(unit => (IRecord)new UserItem { Id = Guid.NewGuid(), Name = "X", BusinessUnitName = unit }).ToList(), new BusinessUnitItem[0], null);
            desk.Sort(1);
            if (isDown) desk.Sort(1);
            Assert.Equal(expected, string.Concat(desk.Rows().Select(row => string.IsNullOrEmpty(row.BusinessUnitName) ? "-" : row.BusinessUnitName)));
        }

        [Fact]
        public void ASolution_ShowsOnlyItsRoles_ButNeverHidesTheChosenOne_AndIsGoneWithTheNextList()
        {
            var crm = new SolutionItem { Id = Guid.NewGuid(), Name = "CRM" };
            RoleItem Role(string name, params SolutionItem[] solutions) => new RoleItem { Id = Guid.NewGuid(), Name = name, UserCount = 1, Solutions = solutions };
            RoleItem inside = Role("Inside", crm), outside = Role("Outside");
            var desk = new Desk();
            void Load(params RoleItem[] roles) => desk.Loaded(Mode.Role, roles, new BusinessUnitItem[0], null);
            desk.Open(Mode.Role);
            Load(inside, outside);
            Assert.Same(crm, Assert.Single(desk.Solutions));

            desk.Solution = crm;
            Assert.Equal(new[] { inside }, desk.Rows());
            desk.ReadStarts(outside);
            Assert.Equal(new[] { inside, outside }, desk.Rows());
            // A refresh keeps it as long as it is there.
            desk.LoadStarts();
            Load(inside, outside);
            Assert.Equal(new[] { inside }, desk.Rows());
            Load(outside);
            Assert.Null(desk.Solution);
            Load(new RoleItem { Id = Guid.NewGuid(), Name = "Unknown", UserCount = 1 });
            Assert.Null(desk.Solutions);

            Load(inside);
            desk.Solution = crm;
            desk.Open(Mode.Role);
            Assert.Null(desk.Solution);
            desk.Solution = crm;
            desk.Switched();
            Assert.Null(desk.Solution);
        }

        [Fact]
        public void ItSaysWhatItWaitsFor_AndWhatIsMissingToGiveRoles()
        {
            var desk = With(Mode.User, Mode.Role);
            Assert.Equal("Which roles does somebody have? Select a user to see its roles. This tool only reads.", $"{desk.Sentence} {desk.Facts}");
            Assert.Equal("Select the user whose roles you want to give to others.", desk.WhyNothingToGive);

            desk.ReadStarts(Ada);
            Assert.Equal("Reading the roles of Ada...", desk.Sentence);
            Assert.Equal("Wait until the roles have been read.", desk.WhyNothingToGive);
            desk.ReadFails();
            Assert.Equal("The roles of Ada could not be read", desk.Sentence);
            Assert.Equal("The message below says why. Click the user to try again.", desk.Facts);

            var direct = new Assignment { RoleId = Unused.Id, RoleName = "Unused", Source = AssignmentSource.Direct };
            desk.ReadStarts(Ada);
            desk.ReadEnds(Answer.Of(Ada, new UserRoleInspectionResult { UserName = "Ada", Assignments = { direct } }));
            Assert.Equal("Ada has 1 role", desk.Sentence);
            Assert.Null(desk.WhyNothingToGive);
            Assert.Equal("Give the direct role to others", desk.GiveText);

            desk.Open(Mode.Role);
            Assert.StartsWith("Click Users or Teams", desk.WhyNothingToGive);
            Assert.Equal("Give roles to others", desk.GiveText);
        }

        [Fact]
        public void ARequestSurvivesAFailedLoad_AndTheFirstConnection_ButNotASwitch()
        {
            var desk = new Desk();
            desk.Want(new Target(Mode.User, Bob.Id, "Bob"));
            desk.Switched();   // the first connection
            desk.LoadStarts(); // and it fails
            Assert.Equal(NextStep.Load, desk.Next(out _));

            desk.LoadStarts();
            desk.Loaded(Mode.User, Lists[Mode.User], new BusinessUnitItem[0], null);
            Assert.Equal(NextStep.Read, desk.Next(out var record));
            Assert.Same(Bob, record);

            desk.Switched();
            Assert.Equal(NextStep.None, desk.Next(out _));
        }

        /* ---- every order of events ---- */

        private enum Event { OpenUsers, OpenTeams, WantBob, WantAgents, WantNobody, Load, LoadEnds, LoadFails, LoadCancelled, Read, ReadEnds, ReadFails, Export, ExportStops, Switch }

        /// <summary>The desk together with the session that says what may run, as the control uses them.</summary>
        private sealed class Tool
        {
            public readonly Desk Desk = new Desk();
            public readonly ToolSession Session = new ToolSession();
            private int _ticket;
            private Mode _loading;
            private IRecord _reading;
            private int _environment;
            private int _started;
            public Target Asked;

            private void Load()
            {
                if (!Session.TryStart(SessionJob.Load, out _ticket)) return;
                Desk.LoadStarts();
                _loading = Desk.Mode;
                _started = _environment;
            }

            private void Read(IRecord record)
            {
                if (!Session.TryStart(SessionJob.Detail, out _ticket)) return;
                Asked = null;
                Desk.ReadStarts(record);
                _reading = record;
            }

            private void GoOn()
            {
                if (Session.Job == SessionJob.Load || Session.Job == SessionJob.Read) return;
                switch (Desk.Next(out var record))
                {
                    case NextStep.Load: Load(); break;
                    case NextStep.Read: Read(record); break;
                    case NextStep.Missing: Desk.GiveUp(); Asked = null; break;
                }
            }

            /// <summary>False if this can't happen now.</summary>
            public bool Do(Event e)
            {
                var isLocked = Session.Job == SessionJob.Load || Session.Job == SessionJob.Read;
                switch (e)
                {
                    case Event.OpenUsers:
                    case Event.OpenTeams:
                        if (isLocked) return false;
                        Session.CancelDetail();
                        Asked = null;
                        Desk.Open(e == Event.OpenUsers ? Mode.User : Mode.Team);
                        if (Desk.HasLists && !Desk.HasList(Desk.Mode)) Load();
                        return true;
                    case Event.WantBob:
                    case Event.WantAgents:
                    case Event.WantNobody:
                        Session.CancelDetail();
                        Asked = e == Event.WantBob ? new Target(Mode.User, Bob.Id, "Bob") : e == Event.WantAgents ? new Target(Mode.Team, Agents.Id, "Agents") : new Target(Mode.User, Guid.NewGuid(), "Nobody");
                        Desk.Want(Asked);
                        GoOn();
                        return true;
                    case Event.Load:
                        if (isLocked) return false;
                        Load();
                        return true;
                    case Event.LoadEnds:
                    case Event.LoadFails:
                    case Event.LoadCancelled:
                        if (Session.Job != SessionJob.Load) return false;
                        var isSwitched = !Session.IsValid(_ticket);
                        var isUsable = Session.End(_ticket, e == Event.LoadEnds);
                        if (isUsable)
                        {
                            Assert.Equal(_environment, _started);
                            Desk.Loaded(_loading, Lists[_loading], new BusinessUnitItem[0], null);
                        }
                        if (Desk.GoesOnAfter(_loading, isUsable, isSwitched, e == Event.LoadCancelled)) GoOn();
                        return true;
                    case Event.Read:
                        if (isLocked || Desk.List.Count == 0) return false;
                        Read(Desk.List[0]);
                        return true;
                    case Event.ReadEnds:
                    case Event.ReadFails:
                        if (Session.Job != SessionJob.Detail) return false;
                        var isShown = Session.IsValid(_ticket);
                        Session.End(_ticket, e == Event.ReadEnds);
                        if (!isShown) return true;
                        if (e == Event.ReadEnds) Desk.ReadEnds(AnswerFor(_reading));
                        else Desk.ReadFails();
                        return true;
                    case Event.Export:
                        if (!Desk.HasLists || !Session.TryStart(SessionJob.Read, out _ticket)) return false;
                        // An export drops a record that is still being read.
                        if (Desk.IsReading) Desk.Drop();
                        return true;
                    case Event.ExportStops:
                        if (Session.Job != SessionJob.Read) return false;
                        var hasEnvironment = Session.IsValid(_ticket);
                        Session.End(_ticket, succeeded: false);
                        if (Desk.GoesOnAfter(null, false, !hasEnvironment, hasEnvironment)) GoOn();
                        return true;
                    default:
                        var wasLoaded = Desk.HasLists;
                        Session.ConnectionSwitched();
                        Desk.Switched();
                        _environment++;
                        if (Session.Phase != SessionPhase.Empty || wasLoaded) Asked = Desk.Wanted == null ? null : Asked;
                        Assert.False(Desk.HasLists);
                        Assert.Null(Desk.Chosen);
                        return true;
                }
            }

            public void Check()
            {
                Assert.True(Desk.Answer == null || Desk.Answer.Target.Id == Desk.Chosen.Id && !Desk.IsReading && !Desk.HasFailed);
                Assert.True(Desk.Chosen == null || Desk.List.Contains(Desk.Chosen), "the chosen record is in the list of the mode");
                Assert.True(Desk.Chosen == null || Desk.Rows().Contains(Desk.Chosen), "a filter hides the chosen record");
                Assert.True(!Desk.IsReading || Session.Job == SessionJob.Detail, "reading for ever");
                Assert.False(Desk.IsReading && Desk.HasFailed);
                Assert.True(Desk.Wanted == null || Desk.Wanted.Mode == Desk.Mode, "its list is the one that is open");
                Assert.Same(Asked, Desk.Wanted);
                // Only a load that was not successful leaves a request waiting without anything running.
                Assert.True(Desk.Wanted == null || Session.Job == SessionJob.Load || Session.Job == SessionJob.Read || !Desk.HasList(Desk.Wanted.Mode), "a request waits for nothing");
            }
        }

        [Fact]
        public void InEveryOrderOfEvents_WhatIsOnScreenBelongsTogether()
        {
            var all = (Event[])Enum.GetValues(typeof(Event));
            var count = 0;

            void Go(List<Event> before)
            {
                foreach (var next in all)
                {
                    var tool = new Tool();
                    var events = before.Concat(new[] { next }).ToList();
                    var isPossible = true;
                    try
                    {
                        foreach (var e in events) isPossible = tool.Do(e);
                        if (!isPossible) continue;
                        tool.Check();
                    }
                    catch (Exception e)
                    {
                        throw new Exception(string.Join(", ", events) + ": " + e.Message, e);
                    }
                    count++;
                    if (events.Count < 5) Go(events);
                }
            }

            Go(new List<Event>());
            Assert.True(count > 10000, count.ToString());
        }
    }
}
