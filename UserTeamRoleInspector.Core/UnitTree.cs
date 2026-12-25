using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace UserTeamRoleInspector.Core
{
    /// <summary>A role, user or team that belongs to a business unit.</summary>
    public sealed class Held
    {
        public Held(Target opens, string note, Guid unitId, string unitName, bool isDisabled = false)
        {
            Opens = opens;
            Note = note;
            UnitId = unitId;
            UnitName = unitName ?? "";
            IsDisabled = isDisabled;
        }

        public Target Opens { get; }
        public string Name => Opens.Name ?? "";
        /// <summary>How the record has it, such as "Direct, through team Sales".</summary>
        public string Note { get; }
        public Guid UnitId { get; }
        public string UnitName { get; }
        public bool IsDisabled { get; }
    }

    /// <summary>What the tree shows about the selected record.</summary>
    public sealed class Marks
    {
        public Marks(Mode mode, Guid homeId, string homeName, IEnumerable<Held> held, bool isMerged = false)
        {
            IsRole = mode == Mode.Role;
            HomeId = homeId;
            HomeName = homeName ?? "";
            HomeText = $"{(IsRole ? "Role" : mode == Mode.Team ? "Team" : "User")}'s business unit";
            Held = held.ToList();
            Hint = IsRole ? $"What the role reaches depends on its own business unit, {HomeName}, and on its access levels."
                : "Depending on its access levels, a role can also reach others." + (isMerged ? " A role held in several ways is shown once." : "");
        }

        internal bool IsRole { get; }
        public Guid HomeId { get; }
        internal string HomeName { get; }
        /// <summary>How to call the business unit of the record.</summary>
        internal string HomeText { get; }
        public IReadOnlyList<Held> Held { get; }
        internal string Hint { get; }

        /// <summary>"Direct, through teams A, B". A business unit and its default team have the same name, so it says "team".</summary>
        internal static string Ways(bool isDirect, IEnumerable<string> teams)
        {
            var names = teams.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var through = names.Count == 0 ? "" : $"through {(names.Count > 1 ? "teams" : "team")} {string.Join(", ", names)}";
            return !isDirect ? AddonMirror.Text.Capital(through) : names.Count == 0 ? "Direct" : "Direct, " + through;
        }
    }

    public enum TreeRowKind
    {
        Unit,
        Held,
        /// <summary>Stands for what is left out of a long list.</summary>
        MoreHeld,
        /// <summary>Stands for business units that have nothing to do with the record.</summary>
        MoreUnits
    }

    /// <summary>One row on the screen.</summary>
    public sealed class TreeRow
    {
        public TreeRowKind Kind { get; internal set; }
        /// <summary>Unique in the tree.</summary>
        public string Key { get; internal set; }
        /// <summary>The business unit, or the one that the row is in. Empty for one that stands for the top.</summary>
        public Guid UnitId { get; internal set; }
        /// <summary>The search found this row itself, and not only something below it.</summary>
        public bool IsHit { get; internal set; }
        /// <summary>0 at the top. What a business unit has is one step further in.</summary>
        public int Depth => Guides.Count;
        /// <summary>For every step in, whether the line beside it goes on below this row. The last one is that of the row itself.</summary>
        public IReadOnlyList<bool> Guides { get; internal set; }

        public string Name { get; internal set; }
        /// <summary>Something to notice, such as that it is disabled.</summary>
        public IReadOnlyList<string> Remarks { get; internal set; } = new string[0];
        /// <summary>That it is the record's own business unit. Empty for all others.</summary>
        public string Home { get; internal set; } = "";
        /// <summary>What is in a business unit, or how the record has a role.</summary>
        public string Note { get; internal set; } = "";
        /// <summary>Null if nothing below it can be shown.</summary>
        public bool? IsOpen { get; internal set; }
        /// <summary>A search shows everything it found, so there is nothing to close.</summary>
        public bool IsFixed { get; internal set; }
        public bool IsQuiet { get; internal set; }
        /// <summary>For how many a row stands.</summary>
        public int Count { get; internal set; }
        public Held Held { get; internal set; }

        /// <summary>The whole row in words. The list of Windows tells a screen reader nothing about a tree, so the row does.</summary>
        public string Spoken => string.Join(", ", new[] { Name, Home }.Concat(Remarks).Concat(new[]
        {
            Note, Kind == TreeRowKind.Unit ? $"level {Depth + 1}" : "", IsOpen == null || IsFixed ? "" : IsOpen.Value ? "open" : "closed"
        }).Where(text => text.Length > 0));
    }

    /// <summary>What an arrow key to the side does.</summary>
    public struct Sideways
    {
        /// <summary>To open or close.</summary>
        public Guid? Toggle;
        /// <summary>The row to go to.</summary>
        public int? GoTo;
    }

    /// <summary>
    /// The business units as a tree, with what the selected record has in each of them. A state machine without a screen:
    /// which branches are closed, which long lists are shown in full, and the search. Every step gives a new tree. The Power
    /// Platform ToolBox version has the same in src/domain/unitTree.ts.
    /// <para>What always holds (UnitTreeTests):</para>
    /// <list type="bullet">
    /// <item>What isn't on the screen is below a closed row, counted by a row that stands for it, or not found.</item>
    /// <item>At first nothing that belongs to the record is hidden, except the end of a long list.</item>
    /// <item>A business unit that could not be read is there too, or it would look as if there were no such roles.</item>
    /// <item>A search changes nothing about what is open. When it ends, all is as before.</item>
    /// </list>
    /// </summary>
    public sealed class UnitTree
    {
        private const string Unread = "not readable, or new";
        /// <summary>A longer list only shows its start, or it would push the next business unit far away.</summary>
        public const int Long = 10;
        private const int Start = 8;
        /// <summary>Up to here the whole tree is there at first.</summary>
        private const int Small = 20;
        /// <summary>So many quiet business units beside each other are still shown one by one in a larger tree.</summary>
        private const int Few = 3;

        private sealed class Node
        {
            public Guid Id;
            public string Name;
            public List<string> Remarks;
            public int Depth;
            public List<Held> Held;
            public readonly List<Node> Children = new List<Node>();
            /// <summary>Neither it nor anything below it has to do with the record.</summary>
            public bool IsQuiet;

            public string Key => KeyOf(Id);
            public string MoreKey => Key + "/more";
            public bool CanOpen => Held.Count + Children.Count > 0;
        }

        private static readonly StringComparer Order = StringComparer.CurrentCultureIgnoreCase;
        /// <summary>The order of the kinds in a business unit.</summary>
        private static readonly Mode[] Kinds = { Mode.Role, Mode.Team, Mode.User };

        private readonly List<Node> _roots;
        /// <summary>All of them, in the order of the tree.</summary>
        private readonly List<Node> _all;
        private readonly Marks _marks;
        /// <summary>Business units that were read, without those that are only known from a role, user or team.</summary>
        private readonly int _count;
        private readonly HashSet<string> _closed;
        /// <summary>The keys of the rows that stood for more and were clicked.</summary>
        private readonly HashSet<string> _full;

        private UnitTree(UnitTree from, HashSet<string> closed, HashSet<string> full, string find)
        {
            _roots = from._roots;
            _all = from._all;
            _marks = from._marks;
            _count = from._count;
            _closed = closed;
            _full = full;
            Find = find;
        }

        /// <param name="units">In the order of the tree, each followed by those below it.</param>
        /// <param name="marks">Null: no record is selected.</param>
        public UnitTree(IEnumerable<BusinessUnitItem> units, Marks marks = null)
        {
            _marks = marks;
            _roots = new List<Node>();
            var byUnit = (marks?.Held ?? new Held[0]).ToLookup(one => one.UnitId);
            List<Held> HeldIn(Guid id) => byUnit[id].OrderBy(one => Array.IndexOf(Kinds, one.Opens.Mode)).ThenBy(one => one.Name, Order).ToList();
            var path = new List<Node>();
            var known = new HashSet<Guid>();
            foreach (var unit in units)
            {
                var depth = Math.Max(0, Math.Min(unit.Level - 1, path.Count));
                var remarks = new List<string>();
                if (unit.Level == 1 && unit.ParentId != null) remarks.Add("parent not readable");
                if (unit.IsDisabled) remarks.Add("disabled");
                var node = new Node { Id = unit.Id, Name = unit.Name ?? "", Remarks = remarks, Depth = depth, Held = HeldIn(unit.Id) };
                path.RemoveRange(depth, path.Count - depth);
                (depth > 0 ? path[depth - 1].Children : _roots).Add(node);
                path.Add(node);
                known.Add(unit.Id);
            }
            _count = known.Count;
            if (marks != null)
                _roots.AddRange(new[] { (Id: marks.HomeId, Name: marks.HomeName) }.Concat(marks.Held.Select(one => (Id: one.UnitId, Name: one.UnitName)))
                    .Where(unit => !known.Contains(unit.Id)).GroupBy(unit => unit.Id).Select(same => same.First()).OrderBy(unit => unit.Name, Order)
                    .Select(unit => new Node { Id = unit.Id, Name = unit.Name, Remarks = new List<string> { Unread }, Held = HeldIn(unit.Id) }).ToList());
            _all = All(_roots).ToList();
            // From below, so that every business unit already knows about those in it.
            foreach (var node in Enumerable.Reverse(_all))
                node.IsQuiet = marks != null && node.Id != marks.HomeId && node.Held.Count == 0 && node.Children.All(child => child.IsQuiet);
            Find = "";
            _full = new HashSet<string>();
            // In a large tree, branches that have nothing to do with the record start closed.
            _closed = new HashSet<string>(_all.Where(node => IsLarge && node.CanOpen && node.IsQuiet).Select(node => node.Key));
        }

        public string Find { get; }

        public bool IsSearch => MirrorModel.WordsIn(Find).Length > 0;

        public int Count => _count;

        private bool IsLarge => _marks != null && _count > Small;

        /// <summary>The key of the row of the record's own business unit. Null without a record.</summary>
        public string HomeKey => _marks == null ? null : KeyOf(_marks.HomeId);

        private static string KeyOf(Guid id) => id.ToString("N");

        /// <summary>The business units at the top have no row above them.</summary>
        private static string UnitsKey(Node parent) => parent?.Key + "/units";

        private static IEnumerable<Node> All(IEnumerable<Node> nodes) => nodes.SelectMany(node => new[] { node }.Concat(All(node.Children)));

        private static List<Node> PathTo(IEnumerable<Node> nodes, string key)
        {
            foreach (var node in nodes)
            {
                var path = node.Key == key ? new List<Node>() : PathTo(node.Children, key);
                if (path == null) continue;
                path.Insert(0, node);
                return path;
            }
            return null;
        }

        /* ---- what somebody does ---- */

        public UnitTree Toggle(Guid id)
        {
            // A search shows everything it found, so there is nothing to close.
            if (IsSearch || !_all.Any(node => node.Id == id && node.CanOpen)) return this;
            var closed = new HashSet<string>(_closed);
            if (!closed.Remove(KeyOf(id))) closed.Add(KeyOf(id));
            return new UnitTree(this, closed, _full, Find);
        }

        /// <summary>Shows what a row stands for.</summary>
        public UnitTree Fill(string key) => new UnitTree(this, _closed, new HashSet<string>(_full) { key }, Find);

        public UnitTree OpenAll() => new UnitTree(this, new HashSet<string>(), new HashSet<string>(_all.SelectMany(node => new[] { node.MoreKey, UnitsKey(node) })) { UnitsKey(null) }, Find);

        /// <summary>The top stays open, or nothing would be left to look at.</summary>
        public UnitTree CloseAll() => new UnitTree(this, new HashSet<string>(_all.Where(node => node.Depth > 0 && node.CanOpen).Select(node => node.Key)), new HashSet<string>(), Find);

        /// <param name="at">The key of the row that somebody went to in the search. It stays on the screen when the search ends.</param>
        public UnitTree Search(string text, string at = null)
        {
            var isEnd = MirrorModel.WordsIn(text).Length == 0;
            var path = at == null || !isEnd ? null : PathTo(_roots, at.Split('/')[0]);
            if (path == null) return new UnitTree(this, _closed, _full, text);
            // Opens whatever hides the row.
            var closed = new HashSet<string>(_closed);
            var full = new HashSet<string>(_full);
            var isInside = at.Contains("/");
            for (var step = 0; step < path.Count; step++)
            {
                if (step < path.Count - 1 || isInside) closed.Remove(path[step].Key);
                if (path[step].IsQuiet) full.Add(UnitsKey(step > 0 ? path[step - 1] : null));
            }
            if (isInside) full.Add(path.Last().MoreKey);
            return new UnitTree(this, closed, full, text);
        }

        /* ---- what is on the screen ---- */

        private static string Counted(IReadOnlyCollection<Held> held) => string.Join(", ", Kinds
            .Select(kind => (Noun: Desk.NounOf(kind), Count: held.Count(one => one.Opens.Mode == kind))).Where(each => each.Count > 0)
            .Select(each => AddonMirror.Text.Plural(each.Count, each.Noun)));

        /// <summary>From top to bottom.</summary>
        public List<TreeRow> Rows()
        {
            var words = MirrorModel.WordsIn(Find);
            var isSearch = words.Length > 0;
            bool Matches(params string[] texts) => words.All(word => texts.Any(text => MirrorModel.Has(text, word)));
            string HomeOf(Node node) => node.Id == _marks?.HomeId ? _marks.HomeText : "";
            bool IsUnit(Node node) => Matches(node.Remarks.Concat(new[] { node.Name, HomeOf(node) }).ToArray());
            // A business unit that matches by itself keeps everything it has.
            List<Held> HeldOf(Node node) => !isSearch || IsUnit(node) ? node.Held
                : node.Held.Where(one => Matches(node.Remarks.Concat(new[] { node.Name, one.Name, one.Note, one.IsDisabled ? "disabled" : "" }).ToArray())).ToList();
            var found = new Dictionary<Node, List<Held>>();
            foreach (var node in Enumerable.Reverse(_all))
            {
                var held = HeldOf(node);
                if (!isSearch || held.Count > 0 || node.Children.Any(found.ContainsKey) || IsUnit(node)) found[node] = held;
            }

            var rows = new List<TreeRow>();
            // What a business unit has comes first, then those below it, and what is left out at the end.
            void Add(Node parent, List<Node> nodes, List<Held> held, IReadOnlyList<bool> guides)
            {
                var some = held.Count > Long && !_full.Contains(parent.MoreKey) ? held.Take(Start).ToList() : held;
                var quiet = isSearch || !IsLarge || _full.Contains(UnitsKey(parent)) ? 0 : nodes.Count(node => node.IsQuiet);
                var units = quiet > Few ? nodes.Where(node => !node.IsQuiet).ToList() : nodes;
                int heldLeft = held.Count - some.Count, unitsLeft = nodes.Count - units.Count;
                var left = some.Count + units.Count + (heldLeft > 0 ? 1 : 0) + (unitsLeft > 0 ? 1 : 0);
                TreeRow Line(TreeRowKind kind, string key, string name)
                {
                    var row = new TreeRow { Kind = kind, Key = key, Name = name, UnitId = parent?.Id ?? Guid.Empty, IsHit = isSearch, Guides = parent == null ? guides : guides.Concat(new[] { --left > 0 }).ToArray() };
                    rows.Add(row);
                    return row;
                }
                foreach (var one in some)
                {
                    var row = Line(TreeRowKind.Held, $"{parent.Key}/{one.Opens.Mode}/{one.Opens.Id:N}", one.Name);
                    row.Held = one;
                    row.Note = one.Note;
                    if (one.IsDisabled) row.Remarks = new[] { "disabled" };
                }
                if (heldLeft > 0) Line(TreeRowKind.MoreHeld, parent.MoreKey, $"Show {heldLeft:N0} more").Count = heldLeft;
                foreach (var node in units)
                {
                    var own = found[node];
                    var inside = node.Children.Where(found.ContainsKey).ToList();
                    var isOpen = isSearch || !_closed.Contains(node.Key);
                    var hidden = All(isOpen ? node.Children.Where(child => !found.ContainsKey(child)) : node.Children).ToList();
                    var below = isOpen ? new List<Held>() : hidden.SelectMany(one => one.Held).ToList();
                    var row = Line(TreeRowKind.Unit, node.Key, node.Name);
                    row.UnitId = node.Id;
                    row.IsHit = isSearch && IsUnit(node);
                    row.Remarks = node.Remarks;
                    row.Home = HomeOf(node);
                    row.IsQuiet = node.IsQuiet;
                    row.IsFixed = isSearch;
                    row.IsOpen = (isSearch ? own.Count + inside.Count > 0 : node.CanOpen) ? isOpen : (bool?)null;
                    row.Note = string.Join(", ", new[]
                    {
                        own.Count < node.Held.Count ? $"{own.Count:N0} of {Counted(node.Held)}" : Counted(node.Held),
                        below.Count > 0 ? Counted(below) + " below" : hidden.Count > 0 ? AddonMirror.Text.Plural(hidden.Count, isSearch ? "other business unit" : "business unit") + " below" : ""
                    }.Where(text => text.Length > 0));
                    if (isOpen) Add(node, inside, own, row.Guides);
                }
                if (unitsLeft > 0) Line(TreeRowKind.MoreUnits, UnitsKey(parent), $"Show {unitsLeft:N0} other business units").Count = unitsLeft;
            }
            Add(null, _roots.Where(found.ContainsKey).ToList(), new List<Held>(), new bool[0]);
            return rows;
        }

        /// <summary>Whether there is something to open (true) or to close (false) everywhere at once. Null: neither.</summary>
        public static bool? OpensAll(IReadOnlyCollection<TreeRow> rows) =>
            rows.Any(row => row.Kind == TreeRowKind.MoreHeld || row.Kind == TreeRowKind.MoreUnits || row.IsOpen == false) ? true
            : rows.Any(row => row.Depth > 0 && row.IsOpen == true) ? false : (bool?)null;

        /// <summary>What the arrows to the sides do in a tree: open, close, or go to the row above or the first one inside.</summary>
        public static Sideways Side(IReadOnlyList<TreeRow> rows, int at, bool isRight)
        {
            if (at < 0 || at >= rows.Count) return new Sideways();
            var row = rows[at];
            var isOpen = row.IsFixed ? null : row.IsOpen;
            if (isOpen == !isRight) return new Sideways { Toggle = row.UnitId };
            if (isRight) return at + 1 < rows.Count && rows[at + 1].Depth > row.Depth ? new Sideways { GoTo = at + 1 } : new Sideways();
            for (var to = at - 1; to >= 0; to--)
                if (rows[to].Depth < row.Depth) return new Sideways { GoTo = to };
            return new Sideways();
        }

        /// <summary>The line above the tree. Empty without a record.</summary>
        public string Places
        {
            get
            {
                if (_marks == null) return "";
                var used = _all.Where(node => node.Held.Count > 0).ToList();
                var unread = used.Count(node => node.Remarks.Contains(Unread));
                return (_marks.IsRole ? "Users and teams with this role are in" : "Roles belong to")
                    + $" {used.Count - unread:N0} of {AddonMirror.Text.Plural(_count, "business unit")}"
                    + (unread > 0 ? $" and {(_marks.IsRole ? "in" : "to")} {unread:N0} that you may not read" : "") + $". {_marks.Hint}";
            }
        }
    }
}
