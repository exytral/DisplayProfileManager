# Pull Request Style

A pull request description tells a reviewer what changed, why, and what was checked. `CHANGELOG.md` holds the technical detail and `RELEASE-NOTES.md` speaks to users, so the description repeats neither.

Start from the example that fits:

- [Feature release](examples/PULL-REQUEST-FEATURE-RELEASE.md) — a `2.x.0` release with several areas and adapted contributions.
- [Fix release](examples/PULL-REQUEST-FIX-RELEASE.md) — a `2.x.y` release built around one or two corrections.
- [Single change](examples/PULL-REQUEST-CHANGE.md) — a contribution or a repository fix outside a release.

The examples show structure and tone. Their features, numbers, and names are made up.

## Title

- A release uses the version, a colon, and its main subjects, in the same order as the headings under `Changes`, the changelog, and the release notes. The release commit uses the same text.
- A single change names the behavior it adds or corrects.
- The top heading in each example is the pull request title. Leave it out of the description.

## Structure

Every pull request, including a release, uses these second-level headings in this order:

1. `Overview`
2. `Changes`
3. `Attribution`, when the change uses someone else's work, report, or testing
4. `Validation`
5. `AI assistance`, when AI materially assisted
6. `Review checklist`

`.github/pull_request_template.md` provides them.

## Overview

- Say what the change adds or corrects in one to three short paragraphs.
- In a release pull request, which the maintainer opens, write "This release" rather than the version, which is already included in the title. A contribution describes its change in its own words.
- Include anything users must do before or after upgrading, but leave out advice that would fit every update, such as making backups.
- For a correction, explain what went wrong and what happens now.

## Changes

- In a release or another large change, group bullets under third-level headings named for a subsystem or surface.
- Order the headings, and the bullets under each one, by how much the change affects users. Put build and documentation changes last.
- Start each bullet with a verb that says what the change does. Do not use a bold lead-in; that form belongs to the changelog and release notes.
- Keep a bullet to one change and at most two sentences.
- When a bullet changes existing behavior, say what happened before, starting with "Previously".
- When a bullet corrects something, also say what caused it and how the change fixes it. Name the first affected release when it is known.
- Explain what a setting does when its name does not, and which one wins when two settings affect each other.
- List a feature's parts in the same order here, in the changelog, and in the release notes. When the parts are controls, use the order of the interface.
- When a bullet mentions a failure or warning, say whether the rest still runs.
- Give the reason for a choice a reviewer would question, such as a missing platform or a removed setting.
- Name the exact condition instead of writing that something happens when it is safe or possible.
- Put a side effect in the bullet for the change that causes it. Leave out behavior that did not change.
- Compare only with the previous release, and check each statement about it against that release's source. Never list a feature the previous release did not have as part of its behavior.
- Leave out problems introduced and fixed within the same cycle.
- Leave exact status messages, control layout, and value ranges to the changelog.

## Attribution

- Thank each person in a separate paragraph, and link their profile and the work.
- Name what they contributed: code, a fix, a report, a measurement, or testing.
- Say whether the change includes the work unchanged or adapts it, and what the adaptation changed. This belongs here, not under `Changes`.
- Keep the wording consistent with the changelog, release notes, and `README.md`.

## Validation

- In a release, lead with the managed test count in bold as passed/total, from the exact source submitted.
- List only checks that ran, and say what hardware testing exercised.
- State what was not tested, including hardware nobody had.
- Leave out private profile names, device models of the test machine, and approval steps. An independent source review may be named, without who did it or how many rounds it took. Pull request checks report their own results.

## AI Assistance

- Name the company that makes the AI and its model family, not the application used to run it. A release always states this.
- Say what the models contributed to, then what the author directed, tested, and reviewed. Always include both parts, and claim only what the author did.
- A release may use two short paragraphs instead of the template's labels.

## Review Checklist

- Check an item only when it is true for the submitted change. Otherwise leave it open and explain why.
- Submit a release only when every item is true.
- Do not add, reword, or remove items in one pull request. Change the template instead.
