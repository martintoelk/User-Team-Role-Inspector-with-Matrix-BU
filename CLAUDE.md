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

## What is on the screen

`UserTeamRoleInspector.Core/Desk.cs` is the second state machine: the lists, the record that is shown, being read or
could not be read, and the one that was asked for. `DeskTests` runs it with `ToolSession` through every order of events.

- Change the desk, then call `ShowDesk`. No handler writes to the screen itself, except for the message line (`Notice.cs`).
- Never a count that wasn't read. In a permissions tool, a zero is a claim. `Answer` is made at once from everything
  that was read, so there is never half an answer.
- No filter hides the chosen record.
- A record that was asked for (`Desk.Wanted`) survives a load that is running, fails or is cancelled. Only the user's
  next choice, the answer or another environment takes it away.
- A role is one business unit's copy. `Answer.Facts` says how many others there are.
- `Look.cs`, `Mirror*.cs`, `StopBar.cs` and `EnvironmentInfo.cs` are the design shared by all three XrmToolBox role tools,
  the last two apart from their namespace. Don't change them here alone. No other file sets a colour of its own.
- `UnitTree.cs` is the third state machine: the tree of business units, what is folded, and its search. `UnitTreeTests`
  checks its rules in random trees. `UnitList` only draws its rows.
- In a `RowList` the first cell is the whole row in words, because that is all a screen reader gets. With a contrast
  theme Windows draws the rows.
- Meaning is never only a color: the own business unit says "(own)".
- Texts and behaviour are the same as in the Power Platform ToolBox version (`user-team-role-inspector-toolkit`).

## Inter-tool handoff

`UserTeamRoleInspectorControl` implements XrmToolBox's `IMessageBusHost` so "Modernized BU Security
Role Assigner" can open this tool on a specific team or user, and so that **Give the direct roles to
others** can open the Assigner with a user's or team's roles.

- Sending: the payload holds the record and role ids; the Assigner reads the names again. `OtherTool`
  picks the installed name, because the host matches it exactly and the Assigner was renamed. The
  version under the old name can't take over roles, so then nothing is sent and the user is told.
- Only what is on screen and fully read can be given (`Desk.WhyNothingToGive`): direct roles of a user, roles of
  a team. A change of the selection, mode or connection takes it away.
- The payload is a **string** with a documented format, read and written by
  `UserTeamRoleInspector.Core/RoleHandoff.cs`. The sender has its own copy of the format in its
  own repo; nothing is shared at build time, so the two must be kept in step by hand.
  `RoleHandoffTests` on both sides parses/produces the *same literal payloads* for that reason -
  a round-trip test through one side's own encoder would stay green through a breaking change.
- Delivery is synchronous with the tool being shown, so on a cold launch `OnIncomingMessage` can
  land before there is a `Service` or any loaded list. It becomes `Desk.Wanted`, and `GoToWanted` takes the
  next step to it: once there is a connection (via `ExecuteMethod`) and after every job. A list that failed or was
  cancelled is not tried again by itself, so that can't loop.
- Anything it can't act on - a non-string payload, another tool's payload, a future format
  version, a record kind this build doesn't show - is ignored rather than surfaced as an error.
- The full research behind this, including the host's own broker source, is in the sender's repo
  at `docs/research/xrmtoolbox-inter-plugin-communication.md`.

## Code comments

- Never write code comments.
- JSDoc and C# `///` may only describe functions and their parameters. Never use them to explain or excuse a decision.
