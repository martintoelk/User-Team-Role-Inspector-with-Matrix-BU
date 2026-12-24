using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace UserTeamRoleInspector.Core
{
    /// <summary>
    /// A table to save as a CSV file: the roles of all users or all teams with one row per assignment,
    /// or the business units.
    /// </summary>
    public sealed class ExportTable
    {
        /// <summary>In the Role column of a user or team without any role, so that nobody is missing.</summary>
        public const string NoRoles = "(no roles)";

        /// <summary>For a record that an assignment points to, but that the caller may not read.</summary>
        public const string NotReadable = "(not readable)";

        public ExportTable(params string[] columns)
        {
            Columns = columns;
        }

        public IReadOnlyList<string> Columns { get; }

        public List<string[]> Rows { get; } = new List<string[]>();

        /// <summary>How many users, teams or business units there are.</summary>
        public int RecordCount { get; set; }

        /// <summary>How many role assignments there are. Rows with <see cref="NoRoles"/> are none.</summary>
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
            // Excel would run a name like =HYPERLINK(...) as a formula. Also one after a separator inside the
            // name, even with quotes between, because the file can be opened where Excel splits at another one.
            value = FormulaStart.Replace(value, "$1$2'");
            return value.Contains(separator) || value.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }

        /// <summary>The environment is only named here, so that the columns stay the same for a comparison.</summary>
        public static string FileName(string what, string environment, DateTime date, string extension = "csv")
        {
            var name = $"{what} - {environment} - {date:yyyy-MM-dd}.{extension}";
            return string.Join("_", name.Split(Path.GetInvalidFileNameChars().Concat("\\/:*?\"<>|").ToArray()));
        }
    }
}
