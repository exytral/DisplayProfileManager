# General Documentation Style

Shared writing and formatting rules for project documentation. Document-specific rules live in the corresponding style file.

## Prose

- Prefer concise, direct sentences.
- Avoid filler, repetition, vague qualifiers, and unnecessary marketing language.
- Do not make unsupported claims.
- Avoid ambiguous pronouns when more than one referent is possible.
- Say each constraint once unless repeating it serves a different audience or preserves important context.
- Preserve established project terminology and user-facing labels.
- State a rule so it stands without an example, in style guides, engineering documents, and comments. A rule that needs an example is not clear yet. Complete sample documents belong in `styles/examples/`. User guides may still show commands, syntax, and sample files the reader uses.
- Use American spelling in documentation, source, comments, and user-facing text. Names defined by Windows or another platform keep their own spelling. `dotnet run --project tools/Style -- fix` converts the forms it lists in comments and documents and reports them in names and literals.
- Put a comma before the `and` or `or` that ends a list of three or more items. Published changelog and release note entries keep their wording.

## Formatting

- Use headings to improve navigation, not merely to add structure.
- Prefer a bold lead-in followed by an em dash for explanatory bullets where the document type calls for it.
- Use Markdown consistently with the surrounding document.
- Keep examples representative of supported current behavior when documenting current functionality.

## Terminology

- Use `DPM` only in the established proper nouns DPM Builder, DPM Theme Builder, DPM Shortcut Builder, and `DPM_IpcPipe`.
- Use established application terminology consistently across documentation.
- When application terminology differs intentionally from Windows terminology, make the distinction explicit.
- Use `or later` for version and compatibility floors. Use `newer` for comparative prose.

## Documentation Boundaries

- `CHANGELOG.md` records technical history.
- `RELEASE-NOTES.md` records user-facing release history.
- Pull request descriptions record what a change does and how it was checked.
- User guides document current behavior and usage.
- Source-code comment conventions are defined separately in `styles/SOURCE.md`.
