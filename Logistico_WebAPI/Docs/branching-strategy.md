# Branching, versioning and CI/CD strategy

## 1. Objective

Implement Trunk-Based Development for a personal project, with a single main branch, integration exclusively through Pull Requests and production deployments exclusively through SemVer tags. Use a single GitHub Actions workflow and apply **Build Once, Deploy Many**, promoting the validated artifact from the selected commit without rebuilding.

This document establishes the requirements the AI agent must follow when implementing or modifying the strategy. Adapt build, test and deployment steps to the repository's actual technology and preserve existing configurations that do not conflict with these requirements.

## 2. Branching model

- The only permanent branch is `main`, acting as the trunk and source of truth.
- Create working branches from updated `main` and integrate them exclusively through Pull Requests targeting `main`.
- Do not create permanent `develop`, `release` or `production` branches or adopt GitFlow.
- Keep branches short-lived (ideally one or two days). Split large features into incremental changes and use feature flags where appropriate.
- Keep `main` deployable.
- Delete working branches after merging.

### 2.1. Branch naming

Formats:

```text
<type>/<description>
<type>/<scope>/<description>
```

Scope is optional. Scope and description must use English, lowercase letters, digits and kebab-case. Do not use spaces, colons or additional slashes.

| Type | Purpose | Example |
| --- | --- | --- |
| feat | New feature | feat/user-authentication |
| fix | Bug fix | fix/login-validation |
| hotfix | Urgent production fix | hotfix/payment-error |
| build | Build and dependencies | build/update-dependencies |
| chore | Maintenance | chore/clean-unused-files |
| ci | CI/CD | ci/minimal-deploy-permissions |
| docs | Documentation | docs/update-readme |
| style | Formatting without functional changes | style/format-code |
| refactor | Restructuring without functional changes | refactor/user-service |
| perf | Performance improvement | perf/optimize-queries |
| test | Tests | test/user-service-tests |

Example with scope: `ci/aws/minimal-deploy-permissions`.

Required regular expression for validating the PR source branch name:

```regex
^(feat|fix|hotfix|build|chore|ci|docs|style|refactor|perf|test)/([a-z0-9]+(-[a-z0-9]+)*/)?[a-z0-9]+(-[a-z0-9]+)*$
```

### 2.2. Protecting main

Configure branch protection or rulesets according to repository capabilities:

- Prohibit direct pushes, force pushes and deletion of main.
- Require a Pull Request and successful CI checks before merging.
- Required checks: branch name, PR title, build, tests and applicable static analysis.
- Maintain linear history and allow only Squash and merge.
- Configure automatic branch deletion after merging.
- Do not require third-party approvals while the project has only one developer.
- Do not allow integration requirement bypasses for ordinary workflows, including hotfixes.

If the platform or plan cannot enforce a protection, report the limitation explicitly; do not pretend it is active.

## 3. Commit and Pull Request convention

Use Conventional Commits:

```text
<type>[optional scope]: <description>
```

Examples:

```text
feat(auth): implement jwt authentication
fix(api): handle invalid responses
ci(aws): configure minimal deploy permissions
refactor: simplify repository implementation
docs: update deployment documentation
feat(api)!: change authentication contract
```

Allowed types are the same as for branches. Scope is optional; identify breaking changes with `!` or the `BREAKING CHANGE:` footer.

Validate the PR title and configure Squash and merge so the resulting commit message preserves that title. Do not confuse Conventional Commits syntax with branch naming syntax.

## 4. Versioning and tags

Apply Semantic Versioning 2.0.0. Deployable tags use `vMAJOR.MINOR.PATCH`:

- MAJOR: breaking changes to the public contract.
- MINOR: backward-compatible functionality.
- PATCH: backward-compatible fix.

Valid examples: `v1.0.0`, `v1.2.0`, `v1.2.1`.

Strict validation regex:

```regex
^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$
```

- Only stable version tags may deploy to production.
- Alpha, beta, RC, build-metadata, malformed or leading-zero tags are not deployable.
- Recommend annotated tags; always resolve the actual commit SHA, not the tag object SHA.
- Published tags are immutable: prohibit modification and deletion.
- Restrict release tag creation to authorized identities.
- A tag must point to a commit in main's history with a valid artifact.
- Do not automatically create tags on every merge: publishing a tag represents the explicit decision to release a version.

## 5. Single CI/CD pipeline

Keep all orchestration in a single workflow:

```text
.github/workflows/ci-cd.yml
```

Do not split CI and CD into independent workflows. Use jobs, conditions and dependencies to execute only the stages needed for the event.

```yaml
name: CI/CD

on:
  pull_request:
    branches:
      - main
  push:
    branches:
      - main
    tags:
      - 'v*'
```

The `v*` filter is an event filter, not SemVer validation. Validate the strict regular expression before deploying. Tag deletion events must never deploy.

| Event | Validation | Build and tests | Artifact | Deploy |
| --- | --- | --- | --- | --- |
| Pull Request to main | Yes | Yes | Do not publish candidate | No |
| Push to main through merge | Yes | Yes | Publish candidate by SHA | No |
| Valid SemVer tag push | Validate tag, SHA and provenance | No | Retrieve existing candidate | PROD only |

### 5.1. Proposed jobs

| Job | Event | Responsibility |
| --- | --- | --- |
| validate-branch | pull_request | Validate source branch and PR title |
| validate-code | pull_request, push to main | Lint, static analysis and other validations |
| build | pull_request, push to main | Restore, build and run tests |
| publish-artifact | push to main | Package and publish the validated artifact |
| validate-release | tag push | Validate SemVer, commit and provenance |
| retrieve-artifact | tag push | Select and verify the exact artifact |
| deploy-production | tag push | Deploy the artifact without rebuilding |

Job names are illustrative. Build, test and publication stages may be grouped into one job to retain generated files on the same runner. If using separate jobs, explicitly transfer files: runner file systems are not shared. Do not repeat the build to publish an artifact.

Ensure dependencies between conditional jobs do not accidentally skip required checks or deployment. Do not use conditions that allow failures to be ignored.

## 6. Artifact generation and retention

When code is integrated into main:

1. Run validations, build and tests on the resulting merge SHA (not the PR branch SHA).
2. Generate the final deployable package.
3. Publish it only if required validations succeeded.
4. Identify it by the full commit SHA.
5. Store it in GitHub Actions for a maximum of 15 days from publication.

Convention:

```text
build-<commit-sha>
```

Example parameters for the official upload action:

```yaml
with:
  name: build-${{ github.sha }}
  path: ./publish
  retention-days: 15
  if-no-files-found: error
  overwrite: false
```

Adapt the path to the actual project. Pin third-party and official actions to verified immutable revisions where possible.

Record SHA, run ID, artifact ID, publication date, expiration and checksum/digest. The release artifact must be immutable. Do not select artifacts by name without verifying their source run. On retries, avoid overwriting the published artifact and do not use late retries to artificially extend the original publication window.

## 7. Production deployment

The only deployable environment is `production`.

When a tag is published:

1. Verify the event publishes a release tag and that it meets stable SemVer.
2. Resolve the full SHA of the commit the tag points to (including annotated tags).
3. Obtain the necessary history and verify the commit belongs to `origin/main`; for example, using `git merge-base --is-ancestor <sha> origin/main`.
4. Query runs of workflow `ci-cd.yml` filtered by:
   - expected workflow;
   - `event=push`;
   - `branch=main`;
   - `head_sha=<sha>`;
   - conclusion `success`.
5. Locate the unexpired `build-<sha>` artifact within the valid run. Resolve its ID and run ID unambiguously. Block deployment if provenance is ambiguous.
6. Download it through the GitHub Actions API or official download action, specifying the run ID and a token with Actions read permission.
7. Check package identity and integrity. Use a verifiable digest/checksum and abort on mismatch. Do not rely solely on download-tool warnings.
8. Deploy the validated bytes of the original artifact **without rebuilding, republishing from source or substituting the latest artifact**.
9. Run post-deployment checks and record the tag, SHA, source run ID, artifact ID and deployment result.

Example run query (outline; adapt to the repository):

```bash
gh api --method GET \
  "repos/$GITHUB_REPOSITORY/actions/workflows/ci-cd.yml/runs" \
  -f branch=main -f event=push -f status=success -f head_sha="$COMMIT_SHA"
```

A tag may point to a commit before main's HEAD, provided it is integrated into main and has an eligible artifact. Do not use main's current HEAD as the deployment source.

### 7.1. Security and concurrency control

- Apply least privilege to GITHUB_TOKEN per job (for example, `contents: read` and `actions: read` only where needed).
- Restrict `id-token: write`, the `production` environment and AWS OIDC authentication to the authorized deployment job.
- Configure an AWS OIDC trust policy specific to the repository and authorized production context; protect the environment and limit allowed tags. If the plan cannot enforce this control, report the limitation before enabling deployment.
- PR and build jobs must not receive production credentials.
- Validate event inputs as data; do not interpolate them directly as shell code.
- Serialize production deployments through a shared concurrency group; do not cancel an ongoing deployment. Do not assume this guarantees FIFO order or retains every pending run.
- Fail closed on any invalid validation. Do not grant production credentials before release checks pass.

## 8. Failures and edge cases

| Case | Expected result |
| --- | --- |
| PR from invalid branch | Failed check; prevent merge |
| PR or push to main with failing tests | Do not publish candidate |
| Invalid tag | Do not deploy |
| Tag on commit outside main | Do not deploy |
| Main build pending | Do not deploy; wait for a bounded period or rerun the release job later |
| Missing or expired artifact | Block; do not rebuild automatically |
| Artifact from PR or another commit | Reject |
| Failed source run | Reject |
| Incorrect digest | Reject |
| Previously published tag | Do not modify it; retry the original run where appropriate |
| Production failure | Record and follow the authorized recovery procedure |

If the artifact expired, release a new candidate integrated, validated and packaged through the regular main workflow. Do not move the tag or generate a replacement build within the deployment workflow.

## 9. Hotfixes and rollback

- Hotfixes start from main, use `hotfix/<description>`, pass the same checks and integrate through PRs.
- Publish a new SemVer tag after merging and successfully generating the artifact.
- Do not skip validations for an urgent fix.
- Remember that a hotfix from main may include changes not yet deployed. Use feature flags and keep main deployable.

The 15-day retention limits availability of the original GitHub Actions artifact. If rollback is needed beyond this period, retaining actually released packages separately in immutable release storage is recommended (for example, S3 or ECR depending on the architecture), without extending candidate retention.

This independent retention is a recommendation still to be defined, not authorization to create infrastructure or add another workflow. Any rollback mechanism must follow the tag-based deployment policy and reuse exactly the original artifact; for example, rerun an authorized release run if the package is still available. Do not move or reuse a tag to point to another commit. Review migration compatibility before reverting.

## 10. Example workflow

The original-language placeholder `<commit-sha-validado>` below is retained as a literal from the original command example.

```bash
git switch main
git pull --ff-only origin main
git switch -c ci/minimal-deploy-permissions

# Make the changes
git add .
git commit -m "ci: configure minimal deploy permissions"
git push -u origin ci/minimal-deploy-permissions

# Create a PR, wait for checks and execute Squash and merge.
# Wait for the main workflow to publish the candidate successfully.

git switch main
git pull --ff-only origin main
git tag -a v1.1.0 <commit-sha-validado> -m "Release v1.1.0"
git push origin v1.1.0
```

Publishing the tag triggers a new run of the same workflow. That run retrieves the artifact from the earlier run associated with the SHA and deploys it.

## 11. Agent acceptance criteria

- [ ] A single CI/CD workflow orchestrates this strategy.
- [ ] main only allows integration through PRs with required checks.
- [ ] Branch naming and PR titles are validated.
- [ ] Only Squash and merge is allowed and integrated branches are deleted.
- [ ] PRs run CI but neither publish a production candidate nor deploy.
- [ ] Merging to main generates and publishes a SHA-addressed validated artifact with 15-day retention.
- [ ] Merging to main never deploys to production.
- [ ] Only a stable, authorized SemVer tag associated with main may trigger deployment.
- [ ] The exact artifact from a successful main run is retrieved, even when later commits exist.
- [ ] No rebuilding occurs during deployment.
- [ ] A missing, expired or incorrectly sourced artifact blocks deployment.
- [ ] Production permissions are restricted to the deployment job.
- [ ] Versions and artifacts are immutable and deployments are traceable.
- [ ] Positive and negative scenarios are checked without actual test deployments to production.

## 12. Implementation instructions

Before modifying the project, inspect its structure, local instructions, workflows, build/test commands and existing deployment mechanism. Reuse existing components and avoid introducing unnecessary services, environments or dependencies. Do not create tags, merge PRs or execute real deployments without specific authorization. Report rules requiring external configuration (branch/tag protection, environment and IAM) and check which could be applied.

## References

- Git: https://git-scm.com/docs/git-check-ref-format
- Conventional Commits: https://www.conventionalcommits.org/en/v1.0.0/
- SemVer: https://semver.org/
- GitHub Actions - workflow runs: https://docs.github.com/en/rest/actions/workflow-runs
- GitHub Actions - artifacts: https://docs.github.com/en/rest/actions/artifacts
- GitHub upload-artifact: https://github.com/actions/upload-artifact
- GitHub download-artifact: https://github.com/actions/download-artifact
