# CI and SHA-addressed candidates, without deployment

The only workflow is [ci-cd.yml](../../.github/workflows/ci-cd.yml). It validates PRs and publishes candidates from `main`; **no event deploys**. The later human hosting decision supersedes, for now, the release stages of the [original document](branching-strategy.md), which is preserved without changes to its requirements. Section 7.1 is outside this implementation: no OIDC, IAM, environment or concurrency configuration is created.

## Quick path

1. For future work, start from updated `main` and create a short-lived `<type>/<description>` or `<type>/<scope>/<description>` branch.
2. Open a PR to `main` with a Conventional Commit title; fix checks before Squash and merge.
3. After integration, review the **CI/CD** run and its **Verified candidate** summary. A candidate is validated only if the entire run completes successfully.
4. Keep the receipt to identify the exact package. Do not create a tag to deploy: even `v1.0.0` explicitly fails until hosting is defined.

| Event | Validation and build | Candidate | Deployment |
| --- | --- | --- | --- |
| PR to `main`, including title edits | Branch, title, helper tests, build, analyzers and .NET tests | None | No |
| Non-deletion push to `main` | Helper, build, analyzers and .NET tests | `build-<SHA completo>`, first attempt only | No |
| `v*` tag push, including deletion | Explicit blocking job; no build | None | Blocked with error |

The original-language placeholder `build-<SHA completo>` is retained as a literal: it denotes the full SHA.

The `v*` filters do not validate SemVer. Because all tags are blocked, release validation, candidate download and fictitious production integration are not implemented. Tags outside the filter have no deployment path either.

## Stages and dependencies

GitHub Actions represents stages as independent jobs, not steps within one job:

```text
PR / main:  1. Validation → 2. Build, test and package
Tag v*:     3. Deploy (blocked until hosting is selected) → explicit error
```

| Stage | Responsibility | Dependency |
| --- | --- | --- |
| `validate` | PR branch/title conventions, helper/workflow tests and initial candidate guard on `main` | None |
| `build` | Build, analyzers and .NET tests; candidate packaging and publication only on `main` | `needs: validate` |
| `deployment-blocked` | Reject tags without building, downloading artifacts or deploying | Independent: must fail even when CI stages do not apply to the tag |

If validation fails or is canceled, Build does not start. Each job has its own runner: shared disk is not assumed. Build and packaging stay together to reuse exactly the compiled binaries, without transferring `bin/obj` or rebuilding. Publishing an Actions artifact **is not deployment**. No empty stage is added to pretend deployment succeeded.

Future deployment, once hosting is authorized, must consume the existing SHA-addressed candidate, never rebuild it. That design remains deferred: currently PRs and pushes to `main` skip Deploy, while tags run their explicit blocker.

## Checks and conventions

The checks to require in GitHub are **1. Validation** and **2. Build, test and package**. They replace the earlier names **Branch and PR title** and **Build, tests and static analysis**: if those were already required, update external protections before integration. This change does not modify repository settings. A failure prevents that job from completing successfully. There is no `continue-on-error`.

Allowed types: `feat`, `fix`, `hotfix`, `build`, `chore`, `ci`, `docs`, `style`, `refactor`, `perf`, `test`.

- Branch: exact regex from the original document, optional scope, lowercase letters/digits and kebab-case. Examples: `feat/user-authentication`, `ci/aws/minimal-deploy-permissions`. Additional slashes, spaces and empty hyphen-separated segments are rejected.
- Title: `<type>[optional scope][!]: <description>`. Examples: `fix(api): handle invalid responses`, `feat(api)!: change authentication contract`. The description cannot be empty. This is not branch syntax.
- PR inputs are read as JSON from `GITHUB_EVENT_PATH`, never as shell code.

Ubuntu is used to allow directory symbolic-link tests without elevation. The .NET 8 solution is built once in `Release`, with `EnableNETAnalyzers=true`, `RunAnalyzersDuringBuild=true`, `AnalysisLevel=8.0` and `CodeAnalysisTreatWarningsAsErrors=true`. Enabled analyzer diagnostics block the build; no new formatting baseline is imposed and compiler or NuGet warnings are not indiscriminately treated as errors. Tests use `--no-build --no-restore -c Release`.

Backend and frontend are published sequentially with the same configuration and `--no-build --no-restore`. Build, .NET tests and packaging occur in the Build stage to reuse binaries; Validation runs earlier on another runner. No publication job rebuilds. The application, SQL, SeedDb and production services are not run. Production secrets are not injected into build or publish.

## Identity and retention

The final package contains `backend/`, `frontend/` and `manifest.json`. The manifest records the full SHA, run ID and SHA256 of every final file in both components, including hidden files. Empty components and links/special files within them are rejected. The manifest is created exclusively, without rewriting.

`actions/upload-artifact` publishes with `retention-days: 15`, `overwrite: false` and `if-no-files-found: error`. The verified summary combines official outputs with `GET /repos/{owner}/{repo}/actions/artifacts/{artifact_id}`:

| Receipt field | Verification |
| --- | --- |
| `sha`, `runId`, `name` | Full SHA and current push run on `main`; exact name `build-<sha>` |
| `artifactId` | Exact ID returned by upload and the API |
| `createdAt`, `expiresAt` | Actual API dates, later expiration and maximum 15-day window |
| `digest` | SHA256 of the official archive, matching output and API |

Verification also checks that the artifact is not expired and that `workflow_run.id`, `head_sha` and `head_branch` match the expected source. Missing or incorrect metadata and API errors fail closed; estimates do not replace the source. The ZIP digest and per-file hashes serve different purposes and must not be confused. The publication ID/date are known only after upload, so the receipt appears in the summary, not in the earlier manifest.

If upload completes but subsequent verification fails, a published **unvalidated** artifact may remain: that failed run does not establish a valid candidate. It is not automatically deleted or replaced; integrate a new commit into `main`.

### Retries and duplicates

- `run_attempt > 1` never publishes, even if the first attempt failed before upload. Recovery: a new commit integrated and validated on `main`; no late rerun to renew dates.
- Before build and again immediately before upload, the repository artifact list is queried by name, traversing pages of 100. Any duplicate found, even expired, blocks publication. Incomplete or changing responses also block it.
- `overwrite: false` prevents replacement within a run; **by itself it does not guarantee immutability across runs**. The query is not an atomic reservation: it does not cover races between two first runs for the same SHA or artifacts already deleted from the API. External `main` protections must be maintained and alternative runs for the same SHA must not be generated. No permanent uniqueness registry or external immutable storage is promised.
- The API may impose shorter retention through repository policy; actual expiration is recorded and never manually extended. After expiration, generate another candidate from a new commit, not a rebuild in a release workflow.

Calls only read the official API and use the Actions token, without changing workflow permissions. If existing restrictions prevent artifact reads, the guard fails; repository settings are not automatically relaxed.

## Local checks

From the root, with Node 24 and an SDK compatible with net8.0:

```bash
node --test .github/scripts/ci.test.mjs .github/scripts/ci-workflow.test.mjs
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
dotnet test Logistico_WebAPI/Logistico_WebAPI.sln --no-build --no-restore -c Release
dotnet publish Logistico_WebAPI/LogisticoWebAPI.Backend/LogisticoWebAPI.Backend.csproj --no-build --no-restore -c Release
dotnet publish Logistico_WebAPI/LogisticoWebAPI.Frontend/LogisticoWebAPI.Frontend.csproj --no-build --no-restore -c Release
git diff --check
```

Without `-o`, local publications go to `bin/Release/.../publish`, ignored by Git. In CI the candidate lives in `runner.temp`. `CANDIDATE_DIR` is defined in the `env` of publication and manifest steps: GitHub allows the `runner` context there, but not in `jobs.<job>.env`. Helper tests use system temporary directories with teardown cleanup and API fixtures; they do not upload real artifacts. `node .github/scripts/ci.mjs help` lists commands. `guard` requires GitHub context and a read token; `manifest` uses `CANDIDATE_DIR`; `metadata` uses `ARTIFACT_ID`, `ARTIFACT_DIGEST` and `GITHUB_STEP_SUMMARY`. Do not run these commands manually with production credentials.

To validate GitHub syntax and context availability before pushing, use [actionlint](https://github.com/rhysd/actionlint) 1.7.7:

```bash
actionlint -shellcheck= -pyflakes= .github/workflows/ci-cd.yml
```

This command validates the workflow, including expression contexts; it neither runs jobs nor uploads artifacts. The flags disable only external ShellCheck and Pyflakes integrations, not GitHub Actions validation.

## Pending external configuration (not applied or verifiable here)

No `gh` is available and modifying remote settings is not authorized. This file and workflow **do not activate** the following rules:

- [ ] Protect `main`: require PRs, prohibit direct pushes/force pushes/deletion, require linear history and checks **1. Validation** and **2. Build, test and package**. No ordinary bypass, including hotfixes; no third-party approval requirement for a single developer.
- [ ] Allow only Squash and merge, preserve the PR title as the resulting message and enable automatic deletion of integrated branches.
- [ ] Protect published tags against modification/deletion and restrict creation to authorized identities. Recommend annotated tags when releases are authorized.
- [ ] Check rule availability for the plan and permissions, Actions API read access and retention policy. Report any actual limitation.
- [ ] Decide hosting and separately authorize future release, environment and IAM design. No configuration for those systems is created in this unit.

The current topology is not automatically migrated either: `origin/main` was cached at the initial commit and the existing application had 129 additional commits. This branch starts from `18d8119` to preserve it. Integrating that history into `main` and planning the migration PR are later manual decisions; no fetch/merge/reset occurred and protections are not claimed to be active.

## Delivery limits

Official actions are pinned to immutable SHAs verified through `git ls-remote` against their official repositories (`v4` refs); updating a pin requires rechecking upstream and running tests. Local validation does not replace a real GitHub Actions run: upload, metadata availability and remote policy remain pending independent verification. Local commits and branches are organized into reviewable slices. No branches are published and no tags, PRs, releases, infrastructure or deployments are created without specific authorization.
