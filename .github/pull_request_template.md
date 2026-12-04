## Summary

_What does this change do, and why?_

## Related Issues

_e.g. "Closes #1234", "Refs #1234". Write "None" if not applicable._

## Type of Change

- [ ] Bug fix (non-breaking change that fixes an issue)
- [ ] New feature (adds functionality)
- [ ] **Results change:** a user's pairs, counts or pass/fail will differ (see AGENTS.md, *A change to comparison semantics*)
- [ ] Documentation only

## Target Branch

_Confirm which branch this targets (`master` unless the maintainer has said otherwise)._

## AI Usage Disclosure

- [ ] No AI tools were used in this PR.
- [ ] AI tools were used:
  - **Tools / where used:** _e.g. Claude Code for the port and its tests_
  - [ ] I've read and understood every changed line as if I wrote it myself, and confirm: no patient data shared, no
    licence-incompatible content (contributions are MIT; see CONTRIBUTING.md, and THIRD-PARTY-NOTICES.md for ported code).

---

## PR Procedure

### Coder Tasks

- [ ] `dotnet build DicomStrictCompare/DicomStrictCompare.slnx` builds without new warnings.
- [ ] `dotnet test DicomStrictCompare/DicomStrictCompare.slnx` passes, or the PR says which failures existed before.
- [ ] **If results change:** the README says so, a test shows it, and the summary above says whose numbers move.
- [ ] Ported code is named in `THIRD-PARTY-NOTICES.md` (source, file, commit) and its licence checked.
- [ ] Hover text for any new control or column is in `apps/DSC.Shared/HelpText.cs`, used by both windows.
- [ ] Docs updated under `docs/` if a column, option or behaviour changed.
- [ ] Test data is phantom or test-patient only, never real patient data, even anonymized.
- [ ] No secrets, debug output or stray `Console.WriteLine` left in.

### Review Code

- [ ] Reviewer verifies the target branch.
- [ ] For non-trivial changes: pulled the branch, ran it locally in both windows, and confirmed it works as described.
- [ ] Reads through all changed files for anything weird or unintended.
- [ ] Logic is correct; edge cases and error handling considered.
