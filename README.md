# Modernized BU Security Role Inspector — XrmToolBox plugin

A **read-only** XrmToolBox plugin with three modes, switched with the tabs **Users**, **Teams** and
**Roles** above the list on the left:

- **User mode**: pick a Dataverse user and see every security role they effectively hold —
  assigned straight to them (a **Direct Assignment**), or held because they're a member of a
  team that itself holds the role (a **Team-Derived Assignment**).
- **Team mode**: pick a team and see the roles associated straight to it, plus its member
  users.
- **Role mode**: pick a role and see who has it, directly or through a team.

Built for orgs on the **modernized business units** (matrix data-access) model, where a role's
business unit is independent of the user's or team's own business unit — so each role row also
shows the **Role Business Unit** it belongs to (and, for team-derived rows, the source team
and its **Team Business Unit**).

Two Team-Derived Assignments for the same role via two different teams show as two distinct
rows — nothing is collapsed. This tool never adds or removes anything; for bulk assign/remove
of roles on teams or users, see the sibling
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner)
plugin.

### User mode

- **Load / Refresh** (F5) loads the list that is open; a text filter above it narrows by name or
  Business Unit, and a **Hide disabled users** checkbox (checked by default) excludes disabled
  users from the list. Both persist across reloads. Each row shows the user's **Business Unit**
  alongside separate **Direct** and **Through Teams** role counts.
- Selecting a user loads their detail: name, **Business Unit**, a **Disabled** badge for disabled
  users, and how many roles they hold directly and through teams. The counts only show once they
  were read, so a missing number never looks like "no roles".
- The tabs **Cards**, **Grid** and **Hierarchy** switch how the results are shown — switching never re-queries
  Dataverse, it just re-renders what's already loaded:
  - **Grid** (two stacked grids): **Direct roles** (Role, Role Business Unit) and
    **Roles through teams** (Role, Role Business Unit, Team, Team Business Unit).
  - **Cards** (default view on load): a **Direct roles** band, then one band per source team,
    each with its assignment count. Every role is a single row carrying its Business Units as
    tags — a role held in three Business Units is one row with three tags, not three rows —
    and the user's own Business Unit is marked **(own)**.

### Team mode

- The first click on **Teams** loads the team list; the same text filter narrows by name or
  Business Unit. **Ignore agent teams** and **Ignore access teams** are checked by default;
  agent teams whose description contains `power virtual agents` and Access teams are excluded
  independently. Changing either checkbox reloads the team list. Each row shows the team's
  **Business Unit**, its Team Type, and its Roles and Members counts.
- Selecting a team loads its detail: name, Business Unit, and how many roles and members it has.
- The same tabs apply: **Grid** shows two stacked grids, **Roles of the team**
  (Role, Role Business Unit) and **Members** (Name, with a `(disabled)` suffix for
  disabled members). **Cards** shows a **Roles of the team** band — one row per role with its
  Business Units as tags, the team's own marked **(own)** — followed by a **Members**
  band listing the member users, each disabled member carrying a `Disabled` tag.

### Role mode

- The first click on **Roles** lists every security role once per business unit, because each copy is
  assigned on its own. Each row shows how many users have it directly and how many teams have it.
  **Hide roles that nobody has** is checked by default.
- Selecting a role shows who has it. The line below its name says how many different users that
  are. **Cards** lists the users with the role directly, then every team with its members. **Grid** has one row per user
  and way they get the role, and the teams below.
- **Hierarchy** marks the role's business unit and shows in which business units its users and teams are.
- Only the copy you picked counts. The same role in another business unit is another row, and the header says how many other copies there are and how many of them are in use.
- Disabled users are listed and marked. Records your privileges hide are missing from the counts.

### Give the direct roles to others

Select a user or team and click **Give the direct roles to others** at the bottom. The
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner)
opens on the same connection with these roles checked. You choose there who gets them, and nothing
changes before you confirm. For a user only the direct roles are taken over; roles through a team
come with the membership of that team.

It needs a Role Assigner version that can take over roles. An older one opens, but ignores them. Assigning
needs the usual privileges in Dataverse; this tool still only reads.

### Export

**Export** at the bottom saves a CSV file for Excel, or a diagram. It works once a list is loaded.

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

### In all modes

- **Hierarchy**, next to **Grid** and **Cards**, shows the business units as a tree. For the selected user or team it
  marks their own business unit and names their roles at the business unit each role belongs to. Depending on its
  access levels, a role can also reach others. For a role, see Role mode.
- The toolbar and the bar at the bottom always name the **environment** you are connected to. The bar is **deep red** when
  you marked the connection in XrmToolBox with a text that contains "prod". After switching to another
  connection, or impersonating another user, the lists are emptied and say so; nothing is loaded until you ask for it.
- An empty list says why it is empty.
- **Keyboard:** F5 loads, Tab reaches everything including the toolbar, and the arrow keys, Page
  Up/Down, Home and End move through the cards row by row. Every card row is available to screen
  readers, and the cards follow Windows contrast themes.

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
2. Pick **Users**, **Teams** or **Roles** from the toggle above the master list (Users by default).
3. Click **Load / Refresh Users** (the button names the mode you are in).
4. Optionally type in the filter box above the list to narrow by name or Business Unit. In
  User mode, disabled users are hidden by default; uncheck **Hide disabled users** to include
  them. In Team mode, **Ignore agent teams** and **Ignore access teams** are checked by default;
  uncheck either one to include that team category while preserving the other filter.
5. Select a user, team or role — its detail and results load automatically.
6. In User mode, read the header: name, Business Unit, a **Disabled** badge if the user
   is disabled, and the counts of direct roles and roles through teams. Toggle **Grid | Cards** to switch how
   the results are shown; both reflect the same underlying data, so switching is instant and
   never re-queries Dataverse.
7. In Team mode, read the header: name, Business Unit, and the counts of roles and
   members, with the team's roles and its member users below — as banded cards or as two grids,
   whichever the toggle is set to.

### Opened from the Role Assigner

This tool can also be opened *for you*, already pointed at a record. In the companion tool
[Modernized BU Security Role Assigner](https://github.com/martintoelk/Modernized-BU-Security-Role-Assigner),
selecting a team or user and clicking **Inspect in Role Inspector** hands it to this tool over
XrmToolBox's message bus: this tool opens (or comes to the front) on the same connection,
switches to Users or Teams to match, loads that list if it hasn't been loaded yet, and selects
the record.

Because a leftover filter — or **Hide disabled users**, which is on by default — could be hiding
the very row you asked for, both are cleared when a handoff arrives.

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
| `UserTeamRoleInspector.Core/CardRows.cs` | What the card view shows and what a screen reader says for each row; keyboard movement between rows |
| `UserTeamRoleInspector.Core/RoleHandoff.cs` | The payload both role tools send each other over the message bus |
| `UserTeamRoleInspector.Core/UserTeamRoleInspector.Core.csproj` | Class library (net48), no WinForms/XTB dependency |
| `UserTeamRoleInspector/Plugin.cs` | XrmToolBox export/metadata (the plugin factory) |
| `UserTeamRoleInspector/UserTeamRoleInspectorControl.cs` | UI wiring, threading (`WorkAsync`), User/Team/Role mode switch, calls into Core |
| `UserTeamRoleInspector/UserTeamRoleInspectorControl.Designer.cs` | WinForms UI (master-detail layout, mode and view toggles) |
| `UserTeamRoleInspector/OtherTool.cs` | Finds the installed Role Assigner under its new or old name |
| `UserTeamRoleInspector/CardListView.cs` | Self-drawn, self-scrolling card list: section bands with counts, one row per role, Business Units as tags |
| `UserTeamRoleInspector/Look.cs` | The look shared by all six role tools |
| `UserTeamRoleInspector/EnvironmentInfo.cs` | How the connected environment is named, and whether it is production |
| `UserTeamRoleInspector/UserTeamRoleInspector.csproj` | SDK-style project (net48, WinForms), references Core |

## License

[MIT](LICENSE)
