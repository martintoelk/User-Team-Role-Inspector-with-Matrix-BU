using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace UserTeamRoleInspector.Core
{
    public sealed class ExportTable
    {
        public const string NoRoles = "(no roles)";

        public const string NotReadable = "(not readable)";

        public ExportTable(params string[] columns)
        {
            Columns = columns;
        }

        public IReadOnlyList<string> Columns { get; }

        public List<string[]> Rows { get; } = new List<string[]>();

        public int RecordCount { get; set; }

        public int AssignmentCount { get; set; }

        /// <summary>
        /// Excel splits a CSV file at the separator of the Windows region: a semicolon in German, a comma
        /// in English.
        /// </summary>
        public string ToCsv(string separator)
        {
            var csv = new StringBuilder();
            foreach (var row in new[] { Columns }.Concat(Rows))
                csv.Append(string.Join(separator, row.Select(value => Field(value, separator)))).Append("\r\n");
            return csv.ToString();
        }

        private static readonly Regex FormulaStart = new Regex(@"(^|[,;\t\r\n])([\s""]*)(?=[=+\-@＝＋－＠])");

        private static string Field(string value, string separator)
        {
            if (string.IsNullOrEmpty(value)) return "";
            value = FormulaStart.Replace(value, "$1$2'");
            return value.Contains(separator) || value.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }

        public static string FileName(string what, string environment, DateTime date, string extension = "csv")
        {
            var name = $"{what} - {environment} - {date:yyyy-MM-dd}.{extension}";
            return string.Join("_", name.Split(Path.GetInvalidFileNameChars().Concat("\\/:*?\"<>|").ToArray()));
        }
    }
}
