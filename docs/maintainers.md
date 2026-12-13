# Maintainer guide

**English** · [Español](maintainers.es.md)

Release and CI internals for CyberSnap maintainers. The user-facing build steps stay in the [README](../README.md).

## Local verification

`pwsh -NoProfile -File scripts/Invoke-CiSteps.ps1` reproduces the checks from the `verify-capture-tools` workflow on a local machine. It runs the four localization guards first, then builds the smoke project once and runs each workflow step, writing one log per step and a `summary.txt` with the outcome and duration.

For a translation or UI-text change, the guards alone are enough and finish in about a minute: `pwsh -NoProfile -File scripts/Invoke-CiSteps.ps1 -Only localization,untranslated-text,missing-xaml-text,hardcoded-ui-text`.

Use `-Background` for the full run; it returns immediately and the summary file shows progress. The guards are selected by the same names listed in `scripts/Invoke-CiSteps.ps1`, and their rows show `checks=n/a` because they report a verdict rather than a pass count.

## Installer verification

Run [Verify Windows installer](https://github.com/CyberGems/CyberSnap/actions/workflows/verify-installer.yml) manually to check installation, startup at a real Windows logon, and uninstallation in a disposable Windows VM. The checks use standard accounts with UAC credential prompts enabled and retain the installer and diagnostic logs for seven days as Actions artifacts, without creating a release. The optional `installer_run_id` reuses an earlier test installer only when packaging sources are unchanged. `scripts/Test-Installer.ps1` is intended exclusively for those hosted VMs and rejects normal local execution.

## Winget release cycle

`CyberGems.CyberSnap` is published in the winget community source. The first submission, PR [#449919](https://github.com/microsoft/winget-pkgs/pull/449919), was opened on 2026-10-10 for v1.25.1 and merged on 2026-12-10. The delay was the volunteer moderator queue, not a validation failure: the CLA was signed on the opening day, validation passed, and eight automated moderation reminders were posted before a moderator verified and approved it.

A fork can stay behind upstream. GitHub serves the newer upstream commit through the fork, but a tree that exists only upstream is not a valid `base_tree` for a write in the fork, and the API answers HTTP 422 `base_tree is not a valid tree oid`. The script fast-forwards the fork's `master` to upstream before it builds the submission branch; that is `syncForkMaster` in `.github/scripts/submit-winget.mjs`, added by PR [#12](https://github.com/CyberGems/CyberSnap/pull/12). Keep the step when the kit moves to another app.

When a submission carries the `Validation-Completed` label it is in the moderator queue. A new commit removes that label and restarts the review, so the workflow deliberately freezes the queued PR. The v1.26.0, v1.27.0 and v1.28.0 releases ran the workflow successfully but skipped updating that PR. This is why the feed can be several releases behind GitHub.

After a merge:

- Confirm the published version and hash with `winget show --id CyberGems.CyberSnap --exact --source winget`.
- Check that `License` in the published locale manifest matches the repository SPDX identifier. The 1.25.1 manifest used `GPL-3.0-or-later`; the 1.28.1 manifest uses `GPL-3.0-only`, matching the repository.
- The next stable release creates a fresh submission for its version. There is no pending PR to update once the current one merges.

Review times in the community source are unpredictable. Do not promise a fixed turnaround for version PRs. PR [#503235](https://github.com/microsoft/winget-pkgs/pull/503235) was the first version-only submission here to merge on its own: it opened on 2026-12-11 at 04:31 UTC, passed its ten checks, and merged at 05:45 UTC, 74 minutes later. Treat that as one measurement, not a rule.

### Replacing a defective queued version

Automatic release submissions still freeze a PR with `Validation-Completed`. If its installer has a confirmed defect, publish a corrected stable release with a higher version and its own installer assets first. Never replace a binary at the old URL or reuse the old version number. The explicit exception below restarts validation and review; it does not guarantee the same review priority.

Run the submission workflow manually, supplying all three replacement fields:

```powershell
gh workflow run submit-winget.yml --repo CyberGems/CyberSnap -f release_tag="v{version}" -f replace_queued_pr="{number}" -f replace_queued_version="{defective-version}" -f replacement_reason="{reason}"
```

- `release_tag` identifies the latest published stable release, which must be newer than the queued version.
- `replace_queued_pr` identifies the exact existing PR. The script refuses missing, mismatched or multiple pending package PRs instead of creating another one or closing duplicates.
- `replace_queued_version` must match the defective version currently in that PR.
- `replacement_reason` is a nonempty, single-line explanation of at most 1000 characters. It is recorded in the managed PR description while preserving reviewer notes.

The script pauses review by converting the PR to a draft, advances its existing branch with a non-forced commit, verifies the version, file set and manifest blob hashes, then restores review readiness. A PR that was already a draft stays a draft.

If replacement or verification fails after pausing, inspect the PR and leave it in draft until the corrected manifests are confirmed; retrying an already recorded replacement makes no further writes or automatic draft changes.

For local use, pass `--replace-queued-pr`, `--replace-queued-version` and `--replacement-reason` alongside `--manifest-directory`. Hosted release, push and pull-request events cannot request the exception.

The token needs access to the owned fork and upstream PRs, including `workflow` when the branch incorporates upstream workflow changes. The default flow also checks the freeze again before updating a branch, so validation completing during a run cannot silently unfreeze it.

When copying the kit to another app, carry the updated script, policy tests, manual workflow inputs and PR test step together. These changes belong to the reference kit; sibling apps need their own reviewed update before the new inputs are available there.

## About icon synchronization

Before compiling each release, CI refreshes the About icons from the official app repositories listed in `scripts/SuiteIconSources.json`. It checks catalog coverage, PNG decoding, file size, and square dimensions for the entire batch before replacing any image. A missing or invalid source stops the release; source URLs and SHA256 hashes appear in the job summary. The [icon verification workflow](https://github.com/CyberGems/CyberSnap/actions/workflows/verify-suite-icons.yml) tests this process without publishing a release.

When preparing a release locally, run `pwsh -NoProfile -File scripts/Sync-SuiteIcons.ps1` before building and tagging. Review the changed PNGs and include them in the release preparation commit. Add `-Check` to detect stale copies without changing files. For offline development, `-Source Local` reads the canonical assets in sibling app checkouts (or `-ProjectsRoot <folder>`).

The reusable Windows action at `.github/actions/sync-suite-icons` supports the other suite apps through a repository-relative JSON configuration (`config` input). Its `destinations` list names the icon folders, and `catalogs` lists source files and regular expressions with the app slug in capture group 1. Optional `start` / `end` markers scope a rule to the About list; `exclude` matches entries filtered out by the UI, such as the current app in a shared catalog. The shared source registry must cover every displayed app. Callers pin the action to a reviewed commit; all images are validated before any destination changes.
