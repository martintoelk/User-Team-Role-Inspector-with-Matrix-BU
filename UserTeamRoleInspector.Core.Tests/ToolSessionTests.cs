using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UserTeamRoleInspector.Core.Tests
{
    public class ToolSessionTests
    {
        private static readonly SessionJob[] Kinds = { SessionJob.Load, SessionJob.Read, SessionJob.Detail, SessionJob.Write };

        /// <summary>
        /// A tool that uses the session as the plugins do: it remembers which environment every job
        /// and every row came from, and which jobs are still running in the background.
        /// </summary>
        private sealed class World
        {
            public readonly ToolSession Session = new ToolSession();
            private readonly Dictionary<int, (SessionJob Kind, char Env)> _running = new Dictionary<int, (SessionJob, char)>();
            private char _env = 'A';
            private char? _rows;
            private int _newest;
            private int? _shown;

            /// <summary>0-3 start a job, 4 switches, 5-8 end the nth running job well, 9-12 end it with an error.</summary>
            public void Do(int move)
            {
                if (move < 4)
                {
                    if (!Session.TryStart(Kinds[move], out var ticket)) return;
                    Assert.DoesNotContain(_running.Values, job => job.Kind != SessionJob.Detail && IsLive(job));
                    Assert.True(Kinds[move] == SessionJob.Load || _rows == _env, "Started on rows of another environment.");
                    _running[ticket] = (Kinds[move], _env);
                    _newest = ticket;
                    _shown = null;
                }
                else if (move == 4)
                {
                    _env = _env == 'A' ? 'B' : 'A';
                    Session.ConnectionSwitched();
                    _rows = null; // The plugins clear their lists here.
                    _shown = null;
                }
                else
                {
                    var tickets = _running.Keys.OrderBy(t => t).ToList();
                    var n = (move - 5) % 4;
                    if (n >= tickets.Count) return;
                    var (kind, env) = _running[tickets[n]];
                    _running.Remove(tickets[n]);
                    if (Session.End(tickets[n], succeeded: move < 9))
                    {
                        Assert.Equal(_env, env);
                        if (kind == SessionJob.Load) _rows = env;
                        if (kind == SessionJob.Detail) _shown = tickets[n];
                    }
                }

                if (Session.Phase == SessionPhase.Ready) Assert.Equal(_env, _rows);
                if (_shown != null) Assert.Equal(_newest, _shown);
            }

            private bool IsLive((SessionJob Kind, char Env) job) => job.Kind != SessionJob.Detail;
        }

        [Fact]
        public void EveryOrderOfFiveEvents_NeverMixesEnvironmentsOrOverlapsJobs()
        {
            const int moves = 13, length = 5;
            var phases = new HashSet<SessionPhase>();
            for (var code = 0; code < (int)Math.Pow(moves, length); code++)
            {
                var world = new World();
                for (int i = 0, rest = code; i < length; i++, rest /= moves)
                    world.Do(rest % moves);
                phases.Add(world.Session.Phase);
            }
            Assert.Equal(3, phases.Count);
        }

        [Fact]
        public void RandomLongRuns_KeepTheSameRules()
        {
            var random = new Random(1);
            for (var run = 0; run < 2000; run++)
            {
                var world = new World();
                for (var i = 0; i < 60; i++) world.Do(random.Next(13));
            }
        }

        [Fact]
        public void OnlyALoadMayStart_WithoutUsableRows()
        {
            var session = new ToolSession();
            Assert.Equal(SessionJob.Load, Kinds.Single(session.MayStart));

            Load(session);
            Assert.True(Kinds.All(session.MayStart));

            session.ConnectionSwitched();
            Assert.Equal(SessionJob.Load, Kinds.Single(session.MayStart));
        }

        [Fact]
        public void SwitchingThereAndBack_DoesNotMakeAJobValidAgain()
        {
            var session = new ToolSession();
            Load(session);
            Assert.True(session.TryStart(SessionJob.Load, out var ticket));
            session.ConnectionSwitched();
            session.ConnectionSwitched();
            Assert.True(session.IsCurrent(ticket));
            Assert.False(session.IsValid(ticket));
            Assert.False(session.End(ticket, succeeded: true));
            Assert.Equal(SessionPhase.Stale, session.Phase);
        }

        [Fact]
        public void AReplacedDetail_CannotShowOrEndAnything()
        {
            var session = new ToolSession();
            Load(session);
            session.TryStart(SessionJob.Detail, out var first);
            session.TryStart(SessionJob.Detail, out var second);
            Assert.False(session.End(first, succeeded: true));
            Assert.True(session.IsCurrent(second));
            Assert.True(session.End(second, succeeded: true));
        }

        private static void Load(ToolSession session)
        {
            Assert.True(session.TryStart(SessionJob.Load, out var ticket));
            Assert.True(session.End(ticket, succeeded: true));
        }
    }
}
