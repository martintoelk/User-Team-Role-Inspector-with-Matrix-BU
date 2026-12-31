using System;
using System.Collections.Generic;
using System.Linq;

namespace UserTeamRoleInspector.Core
{
    public class RoleHandoff
    {
        private const string Prefix = "xtbrolehandoff:";
        private const string Version = "1";

        public string Entity { get; set; }

        public Guid Id { get; set; }

        public string Name { get; set; }

        public Guid? BusinessUnitId { get; set; }

        public string BusinessUnitName { get; set; }

        public IReadOnlyList<Guid> RoleIds { get; set; } = new Guid[0];

        /// <summary>What is sent to the Role Assigner.</summary>
        public string ToPayload() =>
            $"{Prefix}v={Version}&entity={Entity}&id={Id:D}&name={Uri.EscapeDataString(Name ?? "")}&roles={string.Join(",", RoleIds.Select(id => id.ToString("D")))}";

        /// <summary>
        /// Reads a handoff off a <c>MessageBusEventArgs.TargetArgument</c>. Answers false for anything that is
        /// not one of ours.
        /// </summary>
        public static bool TryParse(object payload, out RoleHandoff handoff)
        {
            handoff = null;

            if (!(payload is string text)) return false;
            if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return false;

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in text.Substring(Prefix.Length).Split('&'))
            {
                if (pair.Length == 0) continue;
                var split = pair.IndexOf('=');
                if (split <= 0) continue;
                values[pair.Substring(0, split)] = pair.Substring(split + 1);
            }

            if (!values.TryGetValue("v", out var version) || version != Version) return false;
            if (!values.TryGetValue("entity", out var entity) || entity.Length == 0) return false;
            if (!values.TryGetValue("id", out var rawId)) return false;
            if (!Guid.TryParse(rawId, out var id) || id == Guid.Empty) return false;

            handoff = new RoleHandoff
            {
                Entity = Unescape(entity),
                Id = id,
                Name = values.TryGetValue("name", out var name) ? Unescape(name) : null,
                BusinessUnitId = values.TryGetValue("buid", out var rawBuId) && Guid.TryParse(rawBuId, out var buId) && buId != Guid.Empty
                    ? buId
                    : (Guid?)null,
                BusinessUnitName = values.TryGetValue("bu", out var bu) ? Unescape(bu) : null
            };
            return true;
        }

        private static string Unescape(string value)
        {
            try { return Uri.UnescapeDataString(value); }
            catch (UriFormatException) { return value; }
        }
    }
}
