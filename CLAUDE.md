# CLAUDE.md — claims-platform

Working rules for AI assistance on this project. They override default behaviour.

## Scope and time
- **5-hour hard cap.** Track time against it and flag early when a slice risks overrunning.
- **Backend is the priority.** Frontend only if time permits, after the backend is solid.

## Confidentiality
- **Never include any client name, logo, branding or proprietary wording anywhere**: code, docs, comments, commit messages, seed or sample data.
- The project name is **`claims-platform`**.
- Never commit absolute local paths (for example in IDE settings, build output or generated files), because they can reveal names outside the repo.

## Running and hosting
- **Never deploy or host publicly.** No cloud deploys, tunnels or public URLs.
- The app must run locally with `docker compose` plus simple run commands. Keep the run instructions in the README current.

## Workflow
- **Small vertical slices.** Before each slice, show a plan (scope, files touched, tests) and **wait for approval**. Implement only what the slice says and do not touch other areas.
- **After each slice:** run the tests, show the output, **wait for an OK**, then commit with a meaningful message.
- **Before any big decision** (architecture, service boundaries, data model, data store, REST vs Kafka usage, libraries, contracts): present **2 options with tradeoffs** and let the user choose.
- **Challenge flawed ideas.** If an instruction is wrong, risky or wasteful, say so and explain why. Do not just agree.

## Journal
- Record significant prompts and decisions in `AI_WORKING_JOURNAL.md` using its entry template.

## Reference material
- Any idea taken from a public reference repo must be flagged in the relevant journal entry. No code is copied from it.

## Pre-submission checklist
- [x] Scan the whole repo and the full git history for the client name, branding and absolute local paths.
- [x] Confirm a fresh clone starts using only the README commands.
