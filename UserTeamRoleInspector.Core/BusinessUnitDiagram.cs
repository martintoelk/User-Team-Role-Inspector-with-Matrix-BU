using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace UserTeamRoleInspector.Core
{
    public sealed class BusinessUnitDiagram
    {
        private const int Width = 220, Height = 80, ColumnGap = 60, RowGap = 20;

        private const int MaxNameLength = 80;

        private static readonly Regex Unprintable = new Regex(@"[\u0000-\u001f\ufffe\uffff]|[\ud800-\udbff](?![\udc00-\udfff])|(?<![\ud800-\udbff])[\udc00-\udfff]");

        private sealed class Box
        {
            public string Name;
            public string Details;
            public bool IsDisabled;
            public Box Parent;
            public int Level;
            public double Y;
            public readonly List<Box> Children = new List<Box>();
        }

        private readonly List<Box> _boxes = new List<Box>();

        public BusinessUnitDiagram(ExportTable businessUnits)
        {
            var open = new Stack<Box>();
            foreach (var row in businessUnits.Rows)
            {
                var level = int.Parse(row[1]);
                while (open.Count >= level) open.Pop();
                var parent = open.Count > 0 ? open.Peek() : null;
                var isDisabled = row[4] == "Yes";
                var name = row[2] ?? "";
                var box = new Box
                {
                    Name = Unprintable.Replace(name.Length > MaxNameLength ? name.Substring(0, MaxNameLength - 1) + "…" : name, " "),
                    Details = $"{Count(row[5], "enabled user")}, {Count(row[7], "team")}{(isDisabled ? ", disabled" : "")}"
                        + (row[0].StartsWith(ExportTable.NotReadable) && parent == null ? ", parent not readable" : ""),
                    IsDisabled = isDisabled,
                    Parent = parent,
                    Level = level
                };
                parent?.Children.Add(box);
                _boxes.Add(box);
                open.Push(box);
            }
        }

        private static string Count(string count, string noun) => $"{count} {noun}{(count == "1" ? "" : "s")}";

        /// <summary>Mermaid refuses more than 500 lines between boxes, or more than 50,000 characters, unless its settings are changed.</summary>
        public static bool IsTooBigForMermaid(string mermaid) =>
            mermaid.Length > 50000 || Regex.Matches(mermaid, " --> ").Count > 500;

        public string ToMermaid()
        {
            var text = new StringBuilder("flowchart LR\n");
            for (var i = 0; i < _boxes.Count; i++)
                text.Append($"    bu{i}[\"{Escape(_boxes[i].Name)}<br/>{_boxes[i].Details}\"]{(_boxes[i].IsDisabled ? ":::disabled" : "")}\n");
            var numbers = Numbers();
            foreach (var box in _boxes.Where(b => b.Parent != null))
                text.Append($"    bu{numbers[box.Parent]} --> bu{numbers[box]}\n");
            return text.Append("    classDef disabled stroke-dasharray: 4 4\n").ToString();

            string Escape(string name) => "#8288;" + Regex.Replace(name, @"[!-+\-.:-@\[-`{-~]", match => $"#{(int)match.Value[0]};");
        }

        public string ToDrawio()
        {
            Place();
            var numbers = Numbers();
            var cells = new XElement("root",
                new XElement("mxCell", new XAttribute("id", "0")),
                new XElement("mxCell", new XAttribute("id", "1"), new XAttribute("parent", "0")));
            foreach (var box in _boxes)
            {
                cells.Add(new XElement("mxCell", new XAttribute("id", "bu" + numbers[box]), new XAttribute("value", $"{box.Name}\n{box.Details}"),
                    new XAttribute("style", "rounded=1;whiteSpace=wrap;overflow=hidden;" + (box.IsDisabled
                        ? "dashed=1;fillColor=#f5f5f5;strokeColor=#666666;fontColor=#333333;"
                        : "fillColor=#dae8fc;strokeColor=#6c8ebf;fontColor=#000000;")),
                    new XAttribute("vertex", "1"), new XAttribute("parent", "1"),
                    new XElement("mxGeometry", new XAttribute("x", (box.Level - 1) * (Width + ColumnGap)), new XAttribute("y", box.Y),
                        new XAttribute("width", Width), new XAttribute("height", Height), new XAttribute("as", "geometry"))));
            }
            foreach (var box in _boxes.Where(b => b.Parent != null))
                cells.Add(new XElement("mxCell", new XAttribute("id", "line" + numbers[box]),
                    new XAttribute("style", "edgeStyle=orthogonalEdgeStyle;rounded=0;endArrow=none;exitX=1;exitY=0.5;entryX=0;entryY=0.5;"),
                    new XAttribute("edge", "1"), new XAttribute("parent", "1"),
                    new XAttribute("source", "bu" + numbers[box.Parent]), new XAttribute("target", "bu" + numbers[box]),
                    new XElement("mxGeometry", new XAttribute("relative", "1"), new XAttribute("as", "geometry"))));
            return new XElement("mxfile", new XElement("diagram", new XAttribute("name", "Business units"), new XElement("mxGraphModel", cells))).ToString();
        }

        private Dictionary<Box, int> Numbers() => _boxes.Select((box, i) => (box, i)).ToDictionary(x => x.box, x => x.i);

        /// <summary>Every box without children gets a line of its own, a parent stands in the middle of its children.</summary>
        private void Place()
        {
            var line = 0;
            foreach (var box in _boxes.Where(b => b.Children.Count == 0)) box.Y = line++ * (Height + RowGap);
            foreach (var box in Enumerable.Reverse(_boxes).Where(b => b.Children.Count > 0)) box.Y = (box.Children.First().Y + box.Children.Last().Y) / 2;
        }
    }
}
