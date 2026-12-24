# Modernized BU Security Role Inspector

An XrmToolBox plugin (read-only) with three modes, switched with tabs above the list:

- **User mode**: for a selected Dataverse user, reports every security role they effectively
  hold and where each one comes from: assigned straight to the user, or inherited through
  membership in a team that itself holds the role.
- **Team mode**: for a selected team, reports the roles associated straight to that team and
  the users who are its members.
- **Role mode**: for a selected role in one business unit, reports the users and teams that have it.

Built for orgs on the **modernized business units** (matrix data-access) model, where a role's
business unit is independent of the user's or team's own business unit.

## Language

**Direct Assignment**:
A security role associated straight to the user via `systemuserroles`.
_Avoid_: Personal role, own role.

**Team-Derived Assignment**:
A security role the user effectively holds because it's associated (via `teamroles`) to a
team the user is a member of (via `teammembership`). Carries the source team as part of its
identity, not just the role.
_Avoid_: Inherited role, indirect role. "Team-Derived" is the term in code and docs; on screen it
says "Through Teams", the same words as in the Power Platform ToolBox version.

**Assignment**:
The umbrella term for a row in the inspector's results: either a Direct Assignment or a
Team-Derived Assignment. Two Assignments are distinct rows even if they name the same Role,
as long as their source differs (e.g. Direct vs. via Team A vs. via Team B).
_Avoid_: Grant, entitlement.

**Role Business Unit**:
The business unit that owns the specific role instance in an Assignment. Under the modernized
model a user or team can hold a role whose Business Unit differs from their own.
_Avoid_: Role's BU (fine in prose, but keep "Role Business Unit" as the field/column name).

**Team Business Unit**:
The business unit a team belongs to (`team.businessunitid`), shown alongside a Team-Derived
Assignment's source team so the reader can see it's a different axis from the Role Business
Unit.

**User Home Business Unit**:
The business unit the selected user themselves belongs to (`systemuser.businessunitid`).
Shown for context; distinct from any Role Business Unit or Team Business Unit in the results.

**Source**:
Which path an Assignment came through: `Direct`, or `Team` (naming the specific team). Drives
the groups of the answer.

**Team Role** (Team mode):
A security role associated straight to a team via `teamroles` - the same fact a Team-Derived
Assignment reports from the user's side, shown here from the team's side instead. Carries the
role's own Business Unit, same as a Direct Assignment.

**Handoff**:
A message between this tool and "Modernized BU Security Role Assigner". The Assigner sends one from
its **Inspect in Role Inspector** button to open this tool on a team or user. This tool sends one from
**Give the direct roles to others**, which adds the ids of the roles to take over. It arrives through XrmToolBox's `IMessageBusHost` broker as a string payload
(`RoleHandoff`), not an object: the two tools are separately built assemblies that cannot name
each other's types. The host cold-launches this tool if it isn't open, and delivers the message
*immediately* after showing it — possibly before there is a connection or any loaded data — so a
handoff waits as the wanted record (`Desk.Wanted`) until it can be opened.
_Avoid_: Deep link, integration message.

**Answer**:
Everything about the chosen user, team or role: one sentence, the facts below it, and groups that say where each row
comes from. Every row can **turn the question around**: it opens the role, user or team it names.
_Avoid_: Card, detail page.

**Holder** (Role mode):
A user who has the selected role, directly or as a member of a team that has it. A user with several
ways to the role is one Holder in the total and one row per way in the lists.
_Avoid_: Role member, assignee.

**Team Member** (Team mode):
A user who belongs to a team via `teammembership`. Team mode's picker/detail carries no
Assignment or Source concept - it reports the team's own roles and its member users, not
"assignments" in the User mode sense.
