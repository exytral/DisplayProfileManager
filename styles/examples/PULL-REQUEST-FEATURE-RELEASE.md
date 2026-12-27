# 7.1.0: Profile folders and scheduled switching

## Overview

This release adds folders for organizing profiles and optional scheduled switching. It also corrects profile order after an import.

Profiles move to format 12. Existing profiles upgrade automatically on first launch, and earlier versions cannot open the upgraded files.

## Changes

### Profile folders

- Add folders to the profile list, with each profile belonging to one folder or none.
- Keep profile hotkeys, shortcuts, and identity unchanged when a profile moves between folders.
- Return profiles to the main list when their folder is deleted.

### Scheduled switching

- Add an off-by-default schedule to each profile.
- Skip a scheduled switch while another profile is being applied, and report it as a warning. Two switches at once could leave the displays in a mixed state.

### Reliability

- Keep the saved profile order after an import by adding imported profiles at the end. Previously, an import sorted the whole list by name.

### Build and dependencies

- Update the test framework and the pinned build actions.

## Attribution

Thanks to [@contributor-a](https://example.com/contributor-a) for [PR #101](https://example.com/pull/101) (profile folders). This release adapts that work to the existing profile storage and adds the return of profiles when a folder is deleted.

Thanks to [@contributor-b](https://example.com/contributor-b) for [reporting the import order problem](https://example.com/issues/102) with a log and steps to reproduce it.

## Validation

- **2,345/2,345** managed Release/x64 tests passed, along with the native ShellExt and Builder tests.
- Application and ShellExt release builds passed for x64, x86, and ARM64.
- Runtime testing on Windows 11 covered moving profiles between folders, a scheduled switch, and the format upgrade.
- Scheduled switching was not tested while the PC resumes from sleep.
- Independent source review covered the changes.

## AI assistance

OpenAI GPT models contributed to implementation, regression tests, technical review, and documentation.

The maintainer directed development, made product and architecture decisions, performed Windows runtime validation, reviewed the final public changes, and retains final review and release responsibility.

## Review checklist

- [x] The change is focused, and any formatting or refactoring it includes is listed under Changes.
- [x] Deterministic tests were added or updated where practical for changed behavior.
- [x] `CHANGELOG.md` was updated for notable behavior, compatibility, dependency, packaging, or developer-facing changes when applicable.
- [x] User-facing/current-state documentation was updated when applicable.
- [x] The validation reported above reflects the exact submitted changes.
