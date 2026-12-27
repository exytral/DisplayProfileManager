# Keep the selected profile after a refresh

## Overview

Refreshing the profile list cleared the selection, so Details went blank. The refresh now selects the same profile again when it still exists.

## Changes

- Restore the selection by profile ID after a refresh. Previously, the refresh replaced the list and dropped it.
- Clear Details only when the selected profile no longer exists. Previously, every refresh cleared it.

## Validation

- Added two tests: the profile still exists, and the profile was deleted.
- All 2,353 managed tests passed in Release/x64.
- Checked by hand on Windows 11 with 20 profiles. Not checked with a screen reader.

## AI assistance

OpenAI GPT models helped write the tests. I wrote the fix, reviewed the tests, and did the manual check.

## Review checklist

- [x] The change is focused, and any formatting or refactoring it includes is listed under Changes.
- [x] Deterministic tests were added or updated where practical for changed behavior.
- [x] `CHANGELOG.md` was updated for notable behavior, compatibility, dependency, packaging, or developer-facing changes when applicable.
- [x] User-facing/current-state documentation was updated when applicable.
- [x] The validation reported above reflects the exact submitted changes.
