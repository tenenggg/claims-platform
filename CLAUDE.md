# CLAUDE.md — claims-platform

Working rules for AI assistance on this project. These override default behaviour.

## Scope and time
- **5-hour hard cap** (brief targets 2–3 hours). Track time against it and flag when a slice risks overrunning.
- **Backend is the priority.** Frontend (Angular) only if time permits, after the backend is solid.
- Prioritise ruthlessly: a well-built backend with a partial frontend beats a rushed attempt at both.

## Confidentiality
- **No client branding or proprietary information anywhere**: no company names, logos, copy, or internal terminology in code, comments, docs, commit messages, or sample data.
- Project name is the neutral **`claims-platform`**.

## Running and hosting
- **Never deploy or host publicly.** No cloud deploys, tunnels, or public URLs.
- The app must start locally with `docker compose up` (infrastructure) plus **one run command per service**. Keep the README's run instructions current.

## Workflow
- **Small vertical slices.** Before each slice, show a plan (scope, files touched, tests) and **wait for approval**. Implement only what the approved slice says — no extras, no "while I'm here" changes.
- **After each slice:** run the tests, show the output, then commit with a meaningful message describing what and why.
- **Before any big decision** (architecture, service boundaries, data store, REST vs Kafka usage, libraries, contracts): present **2 options with tradeoffs** and let the user choose.
- **Challenge flawed ideas.** If the user's instruction is wrong, risky, or wasteful, say so and explain why. Don't just agree.

## Journal
- Log significant prompts and decisions in `AI_WORKING_JOURNAL.md` using the entry template there (what was proposed, accepted, challenged, overridden).
