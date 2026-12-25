# Modernized BU Security Role Inspector — XrmToolBox plugin

A **read-only** XrmToolBox plugin. The answer stands on top in one sentence, such as "Casey Brackwell has 11 roles",
and the list below says where each one comes from:

- **Users**: pick a user to see every security role they effectively hold: assigned straight to them (a **Direct
  Assignment**), or because they are a member of a team that holds the role (a **Team-Derived Assignment**).
- **Teams**: pick a team to see its roles and its members.
- **Roles**: pick a role to see who has it, directly or through a team.
- **Turn the question around**: click a role to see who has it, a member to see their roles, or **Show team**.

Built for orgs on the **modernized business units** (matrix data-access) model, where a role's
business unit is independent of the user's or team's own business unit — so each role row also
shows the **Role Business Unit** it belongs to (and, for team-derived rows, the source team
and its **Team Business Unit**).

Two Team-Derived Assignments for the same role via two different teams show as two distinct
rows — nothing is collapsed. This tool never adds or removes anything; for bulk assign/remove
of roles on teams or users, see the sibling
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner)
plugin.

### The list on the left

- **Load / Refresh** (F5) loads the list that is open. The first click on **Users**, **Teams** or **Roles** loads that
  one. A refresh drops the other lists too, because they are just as old.
- The search finds all words, in names and business units, in the sign-in name of a user and in the kind of a team, such
  as `entra group`. If the filters hide what it would find, the empty list says so. Click a column head to sort by name, business unit or
  the numbers, and again to turn the order around.
- **Hide disabled users**, **Ignore agent teams** (their description contains `power virtual agents`), **Ignore access
  teams** and **Hide roles that nobody has** are checked at first. They read nothing again.
- **All solutions**, in the list of roles, shows only the roles of one solution. This needs read access to solutions.
  Without it the roles are still there, and the button says that the solutions could not be read.
- A filter never hides the record you look at.
- Every role is listed once per business unit, because each copy is assigned on its own. Only the copy you picked
  counts. The line below the sentence says how many other copies there are and how many of them are in use.

### The answer on the right

- **List** has one group for direct roles and one per team, each with its count and business unit. **(own)** marks the
  user's or team's own business unit. Click a column head to sort. The search keeps a whole team if the team matches.
- **Hierarchy** shows the business units as a tree, with the roles of the user or team at the business unit each role
  belongs to, and how they have it. Their own business unit is marked. For a role, it shows its users and teams. Click
  one to go on with it. Depending on its access levels, a role can also reach other business units.
  In a tree of more than 20 business units, those that have nothing to do with the record are folded away. The search
  above goes through all of it, also through what is folded. Left and Right close and open.
- The numbers only show once everything was read, so a missing number never looks like "no roles".
- If the list and the answer count differently, the tool says so. Then something changed since loading, or your
  privileges hide some records.

### Give the direct roles to others

Select a user or team and click **Give the direct roles to others** at the top. The
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner)
opens on the same connection with these roles checked. You choose there who gets them, and nothing
changes before you confirm. For a user only the direct roles are taken over; roles through a team
come with the membership of that team.

It needs a Role Assigner version that can take over roles. An older one opens, but ignores them. Assigning
needs the usual privileges in Dataverse; this tool still only reads.

### Export

**Export** at the top saves a CSV file for Excel, or a diagram. It works once a list is loaded.

| File | One row per | Columns |
|------|-------------|---------|
| **Roles of all users** | assignment, direct or through a team | User, User Name, Business Unit, Disabled, Role, Role Business Unit, Assigned, Team, Team Business Unit, Team Type |
| **Roles of all teams** | assignment | Team, Business Unit, Team Type, Role, Role Business Unit |
| **Business unit hierarchy** | business unit, in the order of the tree | Path, Level, Business Unit, Parent Business Unit, Disabled, Enabled Users, Disabled Users, Teams |

- Everything is read again and the filters don't matter: disabled users and all kinds of teams are in it.
- Users and teams without a role have one row with **(no roles)**. **(not readable)** marks a role, team or parent
  that your privileges hide.
- The business unit hierarchy can also be saved as a diagram: a `.drawio` file for diagrams.net and draw.io Desktop,
  or a `.mmd` file with Mermaid text. Many Mermaid viewers refuse more than 500 lines between boxes; the tool then
  says so, and draw.io is the better choice.
- If Excel shows everything in one column, use **Data > From Text/CSV**.
- Names that Excel would run as a formula get an apostrophe in front.
- The files hold names and sign-in names of people. Store and share them accordingly.

### Good to know

- The toolbar always names the **environment** you are connected to, and the user you impersonate. After switching to
  another connection, or impersonating another user, the lists are emptied; nothing is loaded until you ask for it.
- **Cancel** ends a long load or export before its next page.
- **Keyboard:** F5 loads, Ctrl+F searches, F6 goes from part to part, Esc clears the search. Enter on a row turns the
  question around, Ctrl+C copies the row. Every row is available to screen readers, and everything follows Windows
  contrast themes.

## Install

Install from XrmToolBox's **Tool Library**: search for **"Modernized BU Security Role Inspector"**. To
build and deploy from source instead, see Build/Deploy below.

## Build

Requires Visual Studio 2022 (or `dotnet` SDK) with the **.NET Framework 4.8** targeting pack
and the **.NET desktop development** workload.

```
dotnet restore
dotnet build -c Release
```

Output: `UserTeamRoleInspector\bin\Release\UserTeamRoleInspector.dll` (plus
`UserTeamRoleInspector.Core.dll`, which it depends on).

## Deploy (from a source build)

Copy `UserTeamRoleInspector.dll` **and** `UserTeamRoleInspector.Core.dll` into the XrmToolBox
plugins folder:

```
%AppData%\MscrmTools\XrmToolBox\Plugins
```

Don't copy the SDK / XrmToolBox assemblies from `bin` — the host already ships those, and
copying them can cause version conflicts. Restart XrmToolBox; the plugin appears as
**Modernized BU Security Role Inspector**.

## Use

1. Open the plugin and connect to an environment.
2. Click **Load / Refresh**.
3. Pick **Users**, **Teams** or **Roles**, and select one in the list.
4. Read the sentence on top and where each row comes from. Click a row to turn the question around.

### Opened from the Role Assigner

This tool can also be opened *for you*, already pointed at a record. In the companion tool
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner),
selecting a team or user and clicking **Inspect in Role Inspector** hands it to this tool over
XrmToolBox's message bus: this tool opens (or comes to the front) on the same connection,
switches to Users or Teams to match, loads that list if it hasn't been loaded yet, and selects
the record.

A checkbox such as **Hide disabled users** never hides the record you asked for. If a load fails or is cancelled
meanwhile, the next **Load / Refresh** still goes to it.

## Terminology

See `CONTEXT.md` for the full glossary; the short version:

| Term | Meaning |
|------|---------|
| Direct Assignment | A role associated straight to the user (`systemuserroles`) |
| Team-Derived Assignment ("Through Teams" on screen) | A role the user holds via a team they're a member of (`teammembership` + `teamroles`); carries the source team as part of its identity |
| Role Business Unit | The business unit that owns that specific role instance |
| Team Business Unit | The business unit the source team belongs to |
| User Home Business Unit | The business unit the selected user belongs to |
| Source | Which path an Assignment came through: `Direct` or `Team` (naming the team) |
| Team Role (Team mode) | A role associated straight to a team (`teamroles`) |
| Team Member (Team mode) | A user who belongs to a team (`teammembership`) |

## Files

| File | Purpose |
|------|---------|
| `UserTeamRoleInspector.Core/TeamRoleInspectionService.cs` | Query/aggregation logic (direct + team-derived roles for User mode, team roles + members for Team mode, holders for Role mode), depends only on `IOrganizationService` |
| `UserTeamRoleInspector.Core/Models.cs` | `UserItem`, `Assignment`, `UserRoleInspectionResult`, `AssignmentSource`, `TeamItem`, `TeamRoleItem`, `TeamMemberItem`, `TeamDetailResult`, `RoleItem`, `RoleTeamItem`, `RoleDetailResult` |
| `UserTeamRoleInspector.Core/ExportTable.cs` | The exported table and how it becomes a CSV file; no library needed |
| `UserTeamRoleInspector.Core/BusinessUnitDiagram.cs` | Draws the business unit hierarchy for draw.io and Mermaid |
| `UserTeamRoleInspector.Core/ToolSession.cs` | State machine: which connection the rows belong to and which read may run or be shown |
| `UserTeamRoleInspector.Core/Desk.cs` | State machine: the lists, the record that is shown or being read, and the one that was asked for |
| `UserTeamRoleInspector.Core/Answer.cs` | Everything about one record, in sentences and groups |
| `UserTeamRoleInspector.Core/UnitTree.cs` | State machine: the tree of business units, what is folded, the search, and what a screen reader says for each row |
| `UserTeamRoleInspector.Core/Mirror*.cs` | The shared Mirror design without a screen; this tool uses its search and texts |
| `UserTeamRoleInspector.Core/RoleHandoff.cs` | The payload both role tools send each other over the message bus |
| `UserTeamRoleInspector.Core/UserTeamRoleInspector.Core.csproj` | Class library (net48), no WinForms/XTB dependency |
| `UserTeamRoleInspector/Plugin.cs` | XrmToolBox export/metadata (the plugin factory) |
| `UserTeamRoleInspector/UserTeamRoleInspectorControl.cs` | Threading (`WorkAsync`), other tools, exports; shows what the desk says |
| `UserTeamRoleInspector/UserTeamRoleInspectorControl.Designer.cs` | Toolbar, buttons and message lines |
| `UserTeamRoleInspector/InspectorView.cs` | The screen: sentence, list and answer |
| `UserTeamRoleInspector/OtherTool.cs` | Finds the installed Role Assigner under its new or old name |
| `UserTeamRoleInspector/UnitList.cs` | Shows that tree as rows of a list |
| `UserTeamRoleInspector/Look.cs`, `Mirror*.cs`, `StopBar.cs` | The design shared by all XrmToolBox role tools |
| `UserTeamRoleInspector/EnvironmentInfo.cs` | How the connected environment is named, and whether it is production |
| `UserTeamRoleInspector/UserTeamRoleInspector.csproj` | SDK-style project (net48, WinForms), references Core |

## License

[MIT](LICENSE)
