# 7.1.1: Correct folder order after restart

## Overview

This release corrects profile folders returning to alphabetical order after a restart.

Display Profile Manager saved the new order only when a folder was renamed. Moving a folder now saves the order immediately.

## Changes

### Profile folders

- Save the folder order as soon as a folder moves. Previously, since 7.1.0, it was saved only when a folder was renamed.
- Restore the previous order in the window when the save fails. Previously, the window kept showing an order that was not saved.

### Repository maintenance

- Document how folder order is stored.

## Validation

- **2,351/2,351** managed Release/x64 tests passed, including six new folder order tests.
- Application and ShellExt release builds passed for x64, x86, and ARM64.
- Runtime testing on Windows 11 reproduced the problem in 7.1.0 and confirmed the correction after a restart.
- Folder order was not tested with profiles synchronized between two PCs.
- Independent source review covered the changes.

## AI assistance

OpenAI GPT models contributed to diagnosis, implementation, and regression tests.

The maintainer directed development, performed Windows runtime validation, reviewed the final public changes, and retains final review and release responsibility.

## Review checklist

- [x] The change is focused, and any formatting or refactoring it includes is listed under Changes.
- [x] Deterministic tests were added or updated where practical for changed behavior.
- [x] `CHANGELOG.md` was updated for notable behavior, compatibility, dependency, packaging, or developer-facing changes when applicable.
- [x] User-facing/current-state documentation was updated when applicable.
- [x] The validation reported above reflects the exact submitted changes.
