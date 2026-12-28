# Source Style

Canonical source-code style reference for the project. These rules describe recurring source conventions established by the reviewed codebase; incidental variation remains acceptable unless a rule below establishes a clear reason to change it.

## Style Tool

`tools/Style` applies the mechanical rules in this guide to every file, old or new. `dev-style.ps1` in the repository root runs `fix`, or `check` with `-Check`. To run the tool directly, use the repository root:

- `dotnet run --project tools/Style -- fix` makes every automatic fix, then lists what is left to fix by hand.
- `dotnet run --project tools/Style -- check` lists the findings without changing files. The `Style` test category runs the same check, so a finding fails the **Check source layout** step in pull request builds.
- `dotnet run --project tools/Style -- report` adds one-time advisories. They are not enforced; review each one.
- `dotnet run --project tools/Style -- spelling` uses the Windows en-US dictionary to suggest British spellings that are missing from the tool's list. `audit` lists entries whose American form the dictionary rejects, and `probe <word>` checks one word.
- A checkout may list path prefixes the tool skips in an optional `.style-exclude` file at the repository root.

It fixes line width, wrapping, `&&` and `||` placement, `=>` and empty bodies, braces, early escapes, blank lines, heading comments, periods in log and exception messages, test attributes, XAML attribute alignment, Markdown table columns, the layout, release links, and starting test counts of the changelog, solution items, and spelling in comments and documents. It reports a list of three or more items without a comma before its last `and` or `or`. Every tracked file outside a project folder belongs in the solution folder for its directory; a project missing from the solution is reported. A British spelling in a name or literal is reported, not fixed, because it may be a saved, registry, API, or resource name. In `CHANGELOG.md`, it also reports version headings, release links, sections, entries, and version links that break `styles/CHANGELOG.md`. It reports the rest with the file, line, and rule. `dotnet format` covers the `.editorconfig` rules, including redundant qualifiers and casts.

## General Source Structure

- Prefer source organization that makes the type or file easy to scan.
- Keep simple types and small files compact.
- Group related members or declarations when the relationship is meaningful and recurring.
- Keep declarations close to the members that implement or expose the same responsibility.
- Keep a local declaration adjacent to the statement or block that directly consumes it. Use a blank line when the following code begins a distinct conceptual step, not merely because a declaration precedes control flow.
- Treat technical declaration groups, responsibility groups, and access-oriented groups as distinct structural purposes.
- Structural markers should reduce navigation cost rather than add ceremony.
- Keep a line within 160 columns, or 250 for an expression-bodied member, accessor, or local function (`=>`). A wrapped statement, header, signature, argument list, or element joins onto one line when the joined line fits; the style tool does this.
- Split a wider line by its structure: one parameter, argument, condition, operand, or chained call per line. Never leave several items on one line and the rest on the next. Open a wide initializer or lambda block before splitting anything inside it. The style tool splits these.
- Neighboring declarations of the same kind share one layout. When one native declaration in a group, or one overload, is split, the others with three or more parameters are split too, except `=>` members.
- A long string literal, or a pattern of constant values such as `value is 1 or 2`, stays on one line, even past 160 columns. A list wider than that has one item per line, including a list of plain strings or numbers.
- Existing variation is evidence rather than an automatic defect, except for the mechanical rules the style tool applies to every file.
- Where these rules leave a choice, a file can have its own local style, including comment capitalization, section labels, and the order of members. Follow the file you are in.
- Generated source is a separate ownership category and is not evidence for hand-maintained source style.
- Hand-maintained text source files end with a final newline; generated outputs retain generator ownership.
- Supporting formats should use their native organizational mechanisms rather than being forced into C# conventions.
- Prefer collection expressions (`[]`, `[item]`, `[.. sequence]`) for arrays and sequence-like collection targets when the target type is explicit or otherwise unambiguous and the intended semantics, allocation behavior, and concrete API contract are equivalent. Retain an explicit constructor or `new[]` when capacity, comparer, copy behavior, concrete runtime type, overload resolution, type inference, null behavior, or clarity would materially differ. Do not replace `var` with an explicit type solely to enable a collection expression.
- In hand-maintained C#, use one blank line for a conceptual boundary; do not use multiple consecutive blank lines as extra section spacing.
- In hand-maintained C#, a member that spans more than one line, not counting its attributes, has one blank line before and after it. Consecutive one-line members of the same kind stay together, with a blank line only where a group ends. The style tool fixes the blank lines around multi-line members and the one blank line after the using directives. Grouping one-line members is left to review.

## Imports, Includes, and Declaration Scope

### C#

- Keep file-level using directives in three groups: System namespaces, framework/third-party namespaces, then DisplayProfileManager namespaces.
- Separate nonempty using groups with exactly one blank line and keep no blank lines within a group.
- Sort ordinary using directives alphabetically within each group.
- Drop a namespace or type qualifier that a using directive or the enclosing type already supplies (IDE0001, IDE0002); `dotnet format` removes it.
- Alias directives belong to the group of their target and follow ordinary directives in that group; sort aliases alphabetically.
- `using static` directives belong to the group of their target and follow ordinary and alias directives in that group; sort them alphabetically by target.
- Aliases and static imports are appropriate when they resolve a real naming collision or intentionally expose a coherent API surface; do not remove them merely for stylistic uniformity.
- Do not introduce global usings solely to reduce file-level directives.
- Remove unused using directives only through semantic compiler/Roslyn evidence plus build/test verification; text search is not sufficient.
- For repository-wide build-based IDE0005 audits, explicitly enable the diagnostic and set `GenerateDocumentationFile=true`; Roslyn otherwise suppresses IDE0005 for this project. Confirm the audit path is active rather than treating an empty diagnostic result as proof that no unused usings exist. Keep this an audit/validation setting rather than enabling documentation generation project-wide solely for style cleanup.
- Method/block `using` declarations and statements are resource-lifetime constructs and remain at the narrowest scope that owns the resource.
- After the final file-level using group, use exactly one blank line before the namespace or first declaration.

### Declaration scope

- Keep ordinary local declarations at the narrowest useful scope and near first meaningful use; do not hoist locals to the beginning of a method for stylistic symmetry.
- Promote local state to field, static, or type scope only when lifetime, identity, reuse, shared state, or recurring semantic ownership requires it.
- Promote `const` or `static readonly` values according to semantic ownership rather than repeated literal occurrence alone.
- Pattern variables and `out var` declarations remain in the narrowest useful control-flow scope.
- Native locals follow the same narrow-scope rule rather than C89-style top-of-function declaration blocks.

### Native includes

- In `.cpp` files, place the matching header first, followed by other project-local headers, standard-library headers, then Windows/SDK/platform headers.
- Separate nonempty include groups with exactly one blank line and alphabetize stable groups. Preserve platform include ordering when an actual SDK dependency requires it.
- Headers include what their declarations directly require and must not depend on incidental include order from a consumer.
- In headers, group direct standard-library requirements first, Windows/SDK/platform requirements second, and project-local requirements third, with one blank line between nonempty groups.
- Use forward declarations only when they materially reduce dependency without obscuring ownership or requiring fragile incomplete-type assumptions.
- Remove unused native includes only with compile-proven validation; text-level symbol search is not sufficient.
- Resource scripts retain resource-compiler/platform include ordering rather than inheriting the C++ source grouping mechanically.
- After the completed include/front-matter block, use exactly one blank line before the first unrelated declaration or namespace.
- Platform/link pragmas directly associated with include front matter may remain adjacent to that block.

### Python imports

- Keep top-level imports in standard-library, third-party, then local/project groups, with one blank line between nonempty groups and alphabetical ordering by module path within each group.
- Keep an import local only when its availability or deferred loading is part of the behavior; otherwise place it in the appropriate top-level group.
- Remove unused imports only when usage is unambiguous and preserve optional/platform import boundaries.
- The top-level import block follows the module docstring and precedes module constants/resources.
- When module paths tie, ordinary `import module` precedes `from module import ...`.
- Imported names inside one `from ... import ...` statement do not require alphabetization.
- After the final top-level import group, use exactly one blank line before the next structural comment or declaration.

## Members and Ordering

- Type-level constants, static state, and instance state commonly appear before constructors and operational members.
- Constructors generally precede operational methods when an explicit constructor is needed.
- Public properties, events, and API members may appear before implementation details when that improves discoverability.
- Related declarations should remain together when they form a meaningful domain group.
- Methods with materially different responsibilities should be grouped by responsibility rather than alphabetically or by access modifier.
- Private helpers may remain adjacent to the responsibility they support or in a final implementation group.
- Nested types may be placed with foundational declarations, technical interop declarations, a file-level type region, or remain unsectioned when the structure is already clear.
- Do not infer a universal access-modifier-first or member-kind-first sequence from a single file.
- WPF code-behind favors lifecycle and UI responsibility order.
- Test fixtures favor behavioral progression.
- Test builders use conceptual property order and place `Build()` last.
- Native source uses responsibility-oriented declaration and implementation order.
- Python tooling uses semantic module organization.
- Closely parallel files should use equivalent member, method, and responsibility ordering when they implement the same structure; differences should reflect real responsibility differences rather than incidental drift.

### Authoritative ordering within a stated structure

When a table or ordered list intentionally represents a specific structure:

- Explicit model-structure tables should follow authoritative model declaration order.
- Persisted structures should follow serialized member order only when serialization order itself is being documented.
- User-facing UI descriptions should follow actual presentation order.
- Execution and pipeline descriptions should follow actual causal execution order.

This does not establish universal source-member ordering. Logical capability lists, examples, inventories, and domain groupings may use an order chosen for clarity.

## Control Flow, Signatures, and Braces

- `try`, `catch`, and `finally` always use braces.
- When `OperationCanceledException` is expected and intentionally ignored with a genuinely empty body, use the compact one-line `{ }` form, including filtered cancellation catches.
- When cancellation performs control flow, logging, state mutation, or any other work, keep the normal multiline catch body. Code following the catch does not change the compact empty-catch form.
- Do not add a narrating comment solely to explain an otherwise self-evident expected cancellation swallow. This compact form does not generalize to arbitrary empty `catch { }` blocks.
- Single-statement conditional and loop bodies may remain unbraced when the body is simple and the surrounding structure remains clear.
- A bare `return;`, `break`, `continue`, or `throw` is an escape: unbraced, on its condition line unless that line would pass 160 columns. The form follows from the statement, so it needs no judgment. The style tool moves an escape onto its `if` line when the `if` has no `else`.
- A conditional branch that returns a value or expression is a branch result and uses braces rather than the compact early-escape form. This includes sentinel values, outcome/enum values, collections, tuples, and delegated method results. The style tool braces these branches, an assertion inside a test control-flow body, and any unbraced body that spans lines.
- Multi-statement conditional and loop bodies use braces.
- Multi-statement conditional bodies use normal multiline brace/body layout; do not pack multiple statements inside a single-line `{ ... }` body. The style tool reports these.
- Keep simple `if`, `else if`, `for`, `foreach`, and `while` headers on one line when they remain readily readable.
- Break a control-flow header only when the condition is genuinely long or complex and the stacked form makes its logical structure easier to scan. Do not split routine loop initializer/condition/increment syntax across lines merely for width.
- Signatures, invocations, assertions, log calls, and LINQ chains follow the column limits in [General Source Structure](#general-source-structure).
- An empty method or constructor body is `{ }` on the header line.
- An expression-bodied member (`=>`) stays on one physical line. Lambdas are not covered by this rule. A block body whose single statement fits as `=>` within 250 columns becomes `=>`, and a wider `=>` member becomes a block body, with `return` when it returns a value. The style tool converts both.
- When a `&&` or `||` condition spans lines, end each line with the operator and align the next operand under the first one. The style tool fixes this in C# and reports it in C++.
- Returns that conclude meaningful work or establish the method's resulting value remain visually separated from preceding work according to the local method structure.

## C# Identifier Naming
- Methods, properties, events, types, and constants use **PascalCase**.
- Local variables and parameters use **camelCase**.
- Private non-constant fields use the underscore-prefixed camelCase convention, including `static readonly` ones. A WPF `DependencyProperty` field keeps the `NameProperty` form, and native structures keep their native field names.
- Existing identifiers should only be changed when they actually violate the applicable convention. The style tool reports a wrong first letter.

## Properties and Model Organization

- Model classes may group properties by domain concept.
- Persisted properties should remain in a coherent domain order when that order reflects the model structure.
- Runtime-only state may be grouped separately when the distinction improves navigation.
- Use short structural comments for logical property categories only when they materially improve navigation.
- Do not require category comments or a fixed property sequence for every model.
- Serialization attributes belong directly with the property they configure.

## Regions and Structural Grouping

- Regions are optional.
- Small or straightforward types should generally remain unsectioned.
- Larger classes may use regions for clearly separable responsibilities, lifecycle or API groupings, technical declarations, or other boundaries that materially improve navigation.
- Region names should describe the actual structural purpose.
- Equivalent sibling files should use the same region names and ordering when they expose the same responsibilities; do not standardize files whose responsibilities genuinely differ.
- Do not introduce a region solely because another class uses the same name.
- Do not create empty or purely cosmetic regions. The style tool reports empty ones. Avoid one-member regions unless the member completes a meaningful parallel or technical declaration structure that improves navigation.
- A private helper may remain outside an access-oriented region when adjacency is clearer.
- Technical interop declarations may be grouped separately from runtime operations when that materially reduces navigation cost.
- Technical interop groups may be organized by mechanism or by coherent native subsystem.
- When a technical declaration block uses separate mechanism-oriented groups, the general ordering tendency is **P/Invoke → Enums → Structures → Constants**.
- That ordering is a group-local tendency, not a universal file template and not a requirement that every interop-heavy file use all four groups.
- A coherent subsystem-oriented interop region may contain both declarations and the methods that directly implement or support that subsystem.
- Multiple substantial types in one file may use file-level type regions when the grouping materially improves navigation.
- Test fixtures generally remain unregioned unless a genuinely separable behavioral group benefits from a region.
- Native source files do not need region directives when declaration and implementation order already provides navigation.
- Supporting formats use their native structural mechanisms.

### Region decision standard

Structure should follow responsibility and reduce navigation cost. Legitimate forms include compact unsectioned files, file-level regions for multiple substantial types, responsibility-oriented regions, access or API-oriented regions, technical declaration regions, coherent subsystem interop regions, and narrow interop regions in UI code-behind.

No universal region template is required.

## Comments

- Prefer no comment when names and structure are sufficient.
- Use comments for rationale, invariants, compatibility, ownership, sequencing, or context that cannot be inferred reliably from source.
- Keep comments concise and direct.
- Write one short sentence on one line without a period. A reason that needs more belongs in `docs/engineering`. The style tool reports periods, second sentences, and consecutive comment lines in C# and C++.
- Do not explain what the user sees, how a control behaves, or what a test does; the code, the wiki, and the test name cover those.
- Avoid comments that merely restate a name, call, condition, or obvious assignment.
- Structural comments are appropriate when they materially improve navigation through dense declarations, methods, resources, configuration, or generated/template boundaries.
- Short category markers may label dense declaration groups when the category is meaningful and stable.
- A top-level comment may label a contiguous declaration group; it is not permission to place a heading above an individual method or type. The style tool moves a comment above one block-bodied method, constructor, or local function into its body; move it further down to the line it explains, or delete it. It reports a comment above a type, above an `=>` member, or at the top of a type. Credit for adapted code goes in `THIRD-PARTY-LICENSES.md`. A comment above a field or property stays only when it gives a reason or native layout the code cannot show; `report` lists each one for review.
- For complex methods, place rationale near the line or block it explains.
- Do not repeat the same constraint in multiple nearby comments.
- Comments should not address the reader directly.
- Comments that merely duplicate adjacent logging or status text should generally be removed.
- Equivalent structural comments in parallel source or XAML files should use the same wording and placement when they identify the same responsibility.
- Generated-source ownership notices remain structural metadata.

## Logging

- Declare the logger with other class static state, normally near the top of the type.
- Use `LoggerHelper.GetLogger()`.
- Keep logging close to the operation or decision it describes.
- Prefer concise developer-facing messages with useful context.
- When a log explains that an operation is being bypassed, prefer `Skipping <operation> -> <reason>` so the skipped responsibility is named before the reason.
- Use the appropriate log level.
- Do not add comments merely to repeat a log message.
- A log or exception message has no final period. Write a failed action as "Failed to …".

## Error Handling

- Prefer boolean success/failure or strongly typed result objects when callers need explicit outcome state.
- Log failures with useful operation or device context rather than swallowing them silently.
- Degrade gracefully where practical; enumeration or discovery failures should not crash the application when an empty result is a safe fallback.
- Check native and P/Invoke return codes explicitly; Windows success constants remain part of the boundary contract.

## Capability and Supporting Types

Source files vary in size and responsibility within their capability or supporting area.

### Small models and utilities

Small models, parsers, value types, and utility classes may remain unsectioned.

### Larger managers and services

Large managers and services may use functional or API-oriented regions when those groups materially improve navigation. Exact sequencing remains responsibility-driven.

### Settings and configuration types

Configuration models may group properties by application concern. Settings-management classes may separate public mutations from accessors when the API is large enough to benefit from that division.

### Compact supporting types

Small stateless or narrowly scoped supporting types may remain unsectioned.

### Technical interop types

Interop-heavy types may separate technical declarations from runtime operations when the grouping improves navigation. Mechanism-oriented and subsystem-oriented structures are both valid.

### Access-oriented and hybrid regions

Types with substantial technical declaration front matter may use access-oriented regions when that structure materially improves navigation. Such regions are organizational boundaries, not literal inventories of every member matching the label.

## WPF Code-Behind

WPF windows and controls follow responsibility-oriented source principles while adding UI-specific lifecycle and event-handler structure.

- Keep logger and instance state near the top, followed by the constructor.
- Initialization and setup commonly follow the constructor.
- Group lifecycle methods, event handlers, and feature helpers by UI responsibility when that improves navigation.
- Public methods used by `App` or another window may remain adjacent to the feature they expose.
- Event handlers may remain unregioned in medium-sized windows and controls.
- A technical subsystem may use a dedicated region containing its declarations and implementing methods.
- Do not introduce responsibility regions solely because a code-behind file is large.
- Lifecycle overrides may appear near the operations they support or near the end of the type.
- UI helper methods may remain adjacent to the handlers they support.
- Shared UI-opacity constants should be used in C# when an opacity value represents a recurring application-state semantic; control-template, presentation-hierarchy, effect-specific, and one-off visual opacities should remain local to their visual layer.
- A repeated local presentation value may use a local named constant when it represents one coherent visual semantic within that responsibility; it does not need to become a shared application-state abstraction merely because it recurs.
- Lower local opacity may establish a deliberate information hierarchy within a view; that hierarchy remains local rather than becoming a shared application-state opacity.

## View Models and Converters

- Small view models and converters generally remain unregioned.
- View models may place backing fields and the constructor first, followed by model projections, mutable UI state, notification events, and notification helpers.
- Converter classes should remain compact.

## XAML

- Place local resources before the visual tree.
- Group resources by functional UI role rather than alphabetically.
- Organize the visual tree by layout and user-facing responsibility.
- Use short structural comments for substantial visual sections. Name the section in Title Case, as in `<!-- Slider -->`; put usage notes in `styles/GUI.md`.
- When a start tag spans lines, line each further attribute up with the first attribute of the element. The style tool fixes this.
- Equivalent visual sections in parallel XAML files should use the same structural comment wording and placement unless the structures materially differ.
- Keep repeated controls and nested templates ordered according to visual or component hierarchy.
- Event-handler attributes remain with the control declaration they serve.
- Preserve intentional local overrides of shared styles.

### Theme resource dictionaries

Packaged color dictionaries use a stable semantic order:

1. Base Colors
2. System Accent
3. Window Backgrounds
4. Content & Control Backgrounds
5. Borders & Separators
6. Interaction States
7. Primary Button (Accent)
8. Secondary Button
9. Status Buttons
10. Title Bar Extras
11. Text Brushes
12. Tooltips
13. Effects

Related dictionaries should preserve this category order where the same resource families exist. Resource keys do not need alphabetical ordering.

`Base.xaml` groups shared control styles by UI control or function. Exact style ordering is functional rather than alphabetical.

## Tests

- Test fixtures use `[TestClass]`.
- Test methods use `[TestMethod]` and `[TestCategory("Unit")]`, or the category of their class. Name a test class for its subject, not an issue or review number. The style tool replaces `[DataTestMethod]`, adds a missing category, and reports a numbered class name.
- `Unit` is the only project-wide category currently established.
- Data-driven tests use `[TestMethod]` with `[DataRow]`; otherwise there is no project-wide parameterized convention.
- Related test classes may share a source file when they form a coherent subject family.
- Test files and fixtures should use durable subject names. Avoid tying a general schema or migration fixture to one current schema number when the file is expected to accumulate later-version coverage; prefer a general schema/migration subject and order cases by behavioral progression.
- Test methods are ordered by responsibility and behavioral progression rather than alphabetically.
- The dominant naming pattern is `Subject_Condition_ExpectedResult`.
- Very small tests may use shorter names where the containing class supplies an unambiguous subject.
- Arrange / Act / Assert should remain clear when a test contains distinct phases, without requiring literal comments.
- Keep simple assertions, production calls, and one-lambda test expressions on one line when they remain readily readable, even when moderately long. Use multiline argument layout for block lambdas, structured collection literals, or genuinely complex argument groups that materially benefit from vertical structure; do not wrap a simple assertion or call solely for width.
- Reusable fixture builders normally appear before the tests that use them.
- Builders are top-level `internal sealed` types, keep the subject-under-construction field near the top, expose fluent configuration methods, and place `Build()` last.
- Builder method order is conceptual rather than alphabetical.
- Unit tests should avoid filesystem I/O and other machine-specific dependencies when practical. Controlled filesystem access is acceptable when inherent to an existing production seam, provided the test remains deterministic, self-contained, and does not depend on pre-existing machine state. Do not redesign production architecture solely to eliminate such access.
- Unit tests should not directly depend on registry access, P/Invoke, or live display hardware.
- Reflection and controlled in-memory singleton manipulation are acceptable when required to isolate pure behavior.
- Test comments should explain regression intent or unusual platform behavior rather than restate assertions.
- A single-statement test control-flow body that performs an assertion or intentionally fails the test uses braces; trivial fixture/data-population bodies may remain unbraced.
- Avoid pinning unit tests to the current release/version literal when release tooling already validates the canonical version and the behavior can be tested against assembly metadata instead.
- Fixtures and examples must be intentionally synthetic. Never copy or derive hardware IDs, monitor identities, profile/theme names, paths, logs, or other personal environment data from an owner or contributor.
- When an exact fixture value is incidental, use the standard fixture set below. Keep a different value only when its shape, boundary, bit pattern, case, or identity is itself under test, and give it no real-world meaning. For other incidental scalars prefer small obvious values such as `0`, `1`, and `2`. Preserve platform-required string syntax around these values. Do not use real vendor PNP or PCI identifiers, brands, models, or scenario names as filler; the published demo profiles in `docs/demo` are the only exception. The style tool reports these words in test strings and comments.

| Value               | Standard set                                                                                                                                |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| Manufacturer (EDID) | `MAN` under test, `DEV` for a different maker                                                                                               |
| Product code        | `1001`, `1002`; `9999` for one no display has; `0000` only where an empty code is under test; `100A`/`100a` where letter case is under test |
| Target ID           | `11`, `22`, `33`, `44`; `999` for one no display has; packed or bit-pattern IDs such as `0x10007` only where the packing is under test      |
| Adapter LUID        | `1`/`2`, or `0x111`/`0x222`                                                                                                                 |
| GDI device name     | `DISPLAY1`, `DISPLAY2`, … numbered in order, with the `\\.\` prefix where the API needs it                                                  |
| Display name        | `Monitor`, or a word naming its role in the test (`Source`, `Clone`, `Moved`)                                                               |
| Profile             | `Profile`, `Profile A`, `Profile B`, `Profile C`, or a word naming its role in the test (`Previous`, `Failed`)                              |
| Theme               | `Theme`, `Theme A`, `Theme B`                                                                                                               |
| Audio endpoint      | `Speakers`, `Microphone`; product name `DEV`, as in `Microphone (DEV Microphone)`                                                           |
| Hardware ID         | `USB\VID_1001&PID_1002`, `HDAUDIO\FUNC_01&VEN_1001&DEV_1002`; instance suffixes like `9&1A2B3C4D&0&0000`                                    |
| File                | `script.ps1`, `color.icc`, `wallpaper.jpg`                                                                                                  |

## Native C++

- Keep small native files compact and unsectioned.
- Put the opening brace of a function, type, namespace, `extern "C"` block, or control-flow body on its own line. Name functions in PascalCase, except entry points the runtime names, such as `wmain`. The style tool reports the braces.
- Group COM interface declarations with the interfaces they implement.
- Keep primary COM lifetime and interface methods together before private helpers.
- Keep secondary COM types together when they form a distinct implementation unit.
- Native source does not need C#-style regions.
- Apply the general value-returning branch brace rule to native HRESULT, boolean, pointer, collection, and other expression returns; compact unbraced form is reserved for the trivial control-flow escapes allowed by the general rule.
- Comments explain security boundaries, compatibility, sequencing, ownership, or native API constraints.
- Native interop declarations may be grouped through declaration order rather than region directives.

## Miscellaneous and Supporting Source

Supporting source formats use their native organization.

### Python tooling

- Keep module structure semantic.
- Keep imports together.
- Group constants and resources semantically.
- Place deterministic parsing, transformation, and validation helpers before UI orchestration where practical.
- Use concise semantic section comments in large modules.
- Use leading underscores for private state and methods.
- Do not introduce artificial C#-style regions.
- Preserve intentional generated templates and embedded data.
- Behavioral anomalies are not automatically style evidence.

### MSBuild

Use semantic declarative grouping and preserve load-bearing output-path, platform, reference, and packaging relationships.

### Visual Studio solution metadata

Preserve projects, solution folders, `SolutionItems`, mappings, nesting, and global metadata as native solution structure.

### Assembly metadata

Keep using directives first, group assembly attributes by semantic purpose where useful, and keep version attributes together.

### Generated C#

Generated files should not be manually normalized during style cleanup. Changes originate from their inputs or generators.

### PowerShell

Use native staged procedural structure with concise comments around meaningful stages and non-obvious Windows or process behavior.

### Inno Setup

Preserve native section order and packaging relationships. The established section order is common constants, version constants/fallback, target architecture, architecture-specific constants, `[Setup]`, `[Languages]`, `[Tasks]`, `[InstallDelete]`, `[Files]`, `[Icons]`, `[Run]`, `[UninstallRun]`, `[Code]`.

### Application manifest

Preserve XML hierarchy and schema requirements. Do not alphabetize semantic XML.

### NLog configuration

Preserve root attributes → variables → targets → rules.

### Repository ignore configuration

`.gitignore` is a repository-policy file organized by functional categories. Keep related patterns together and do not alphabetize patterns merely for appearance.

## Cross-Layer Reconciliation

- Responsibility-driven grouping is the strongest common convention.
- Regions are optional and should reduce navigation cost.
- Access-oriented regions are organizational, not literal partitions.
- Technical interop declarations may be grouped narrowly or by coherent subsystem.
- The general ordering tendency within a mechanism-oriented technical declaration group is P/Invoke → Enums → Structures → Constants, but the group itself may appear wherever the file's responsibility-oriented organization requires.
- Model properties may use semantic category comments without requiring category regions.
- UI code-behind favors runtime responsibility order.
- Tests favor behavioral progression.
- Native ShellExt uses declaration and implementation order.
- XAML follows visual hierarchy and semantic resource ordering.
- Python uses semantic module sections.
- Supporting formats use their native section and group mechanisms.
- Generated source is excluded from hand-authored style inference.
- No universal declaration-before-method, public-before-private, or region-name template is supported across every layer.

## Final Conformance Pass

The final source-style cleanup is a separate pass after the style standard has been established.

It should:

1. apply the finalized rules to the applicable source tree;
2. identify only confirmed violations of applicable rules;
3. patch only changes the rules actually require;
4. preserve intentional layer- and type-specific variation;
5. exclude generated source from manual normalization;
6. keep correctness fixes separate from style-only changes;
7. re-check the resulting tree against the rules after the patch.

The pass should not treat every difference between files as a violation.
