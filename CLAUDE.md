## Agent skills

### Issue tracker

Issues live as GitHub Issues in `martintoelk/User-Team-Role-Inspector-with-Matrix-BU`, via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Domain docs

Single-context layout (root `CONTEXT.md` + `docs/adr/`). See `docs/agents/domain.md`.

## What may run when

`UserTeamRoleInspector.Core/ToolSession.cs` is a state machine that knows which connection the rows
belong to and what is running. XrmToolBox guards neither: `WorkAsync` starts a worker per call and
leaves the tool usable, and a switched connection only raises `ConnectionUpdated`.

- Every read goes through `Run` in the control. A result is only shown if the connection is still the
  same and nothing newer replaced it.
- Give `ExecuteMethod` only a named method without overloads. Without a connection the host finds the
  method again by name, so a lambda or an overload throws. `ExecuteMethodTests` checks this.
- `ToolSession.cs` is the same file, apart from its namespace, in all three XrmToolBox role tools.

## What the UI promises

- Never a count that wasn't read: before a load, after a switch, while reading and after a failed
  read the header has no numbers (`ShowHeader` hides them, `ShowCounts` brings them back). In a
  permissions tool, a zero is a claim.
- `Look.cs` is the design shared by all six role tools, and `EnvironmentInfo.cs` names the environment. Both are the
  same files, the second apart from its namespace, in all three XrmToolBox tools. No other file sets a colour of its own.
- `Notice.cs` decides what the line below the toolbar says: errors, what was saved, and what is missing before a
  button can work. The same file, apart from its namespace, is in the other two tools. Only a question is a box.
- A role is one business unit's copy. `CardRows.OtherCopies` says how many others there are.
- An empty list says why, in the list and beside it (`WhyEmpty`).
- `CardListView` paints itself, so whatever it shows must also reach `CardRow.Spoken`, which its
  accessible rows read out, and must look right with `_highContrast` on.
- Meaning is never only a color: the own business unit says "(own)".
- The empty-list label sits next to the ListView, not in it; a ListView paints over its children.

## Inter-tool handoff

`UserTeamRoleInspectorControl` implements XrmToolBox's `IMessageBusHost` so "Modernized BU Security
Role Assigner" can open this tool on a specific team or user, and so that **Give the direct roles to
others** can open the Assigner with a user's or team's roles.

- Sending: the payload holds the record and role ids; the Assigner reads the names again. `OtherTool`
  picks the installed name, because the host matches it exactly and the Assigner was renamed. The
  version under the old name can't take over roles, so then nothing is sent and the user is told.
- Only what is on screen and fully read can be given (`SetGiveable`): direct roles of a user, roles of
  a team. A change of the selection, mode or connection takes it away.

- The payload is a **string** with a documented format, read and written by
  `UserTeamRoleInspector.Core/RoleHandoff.cs`. The sender has its own copy of the format in its
  own repo; nothing is shared at build time, so the two must be kept in step by hand.
  `RoleHandoffTests` on both sides parses/produces the *same literal payloads* for that reason -
  a round-trip test through one side's own encoder would stay green through a breaking change.
- Delivery is synchronous with the tool being shown, so on a cold launch `OnIncomingMessage` can
  land before there is a `Service` or any loaded list. It only stashes `_pendingHandoff`;
  `OpenHandoff` does the work. It is called again once there is a connection (via `ExecuteMethod`)
  and after every load (`_loaded` is what stops that looping on an empty environment).
- Anything it can't act on - a non-string payload, another tool's payload, a future format
  version, a record kind this build doesn't show - is ignored rather than surfaced as an error.
- The full research behind this, including the host's own broker source, is in the sender's repo
  at `docs/research/xrmtoolbox-inter-plugin-communication.md`.
