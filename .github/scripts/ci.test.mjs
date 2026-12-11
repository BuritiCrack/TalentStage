import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp, mkdir, writeFile, readFile, readdir, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';

const helper = resolve('.github/scripts/ci.mjs');
const sha = 'a'.repeat(40);
const env = { GITHUB_SHA: sha, GITHUB_RUN_ID: '123', GITHUB_RUN_ATTEMPT: '1',
  GITHUB_EVENT_NAME: 'push', GITHUB_REF: 'refs/heads/main', GITHUB_REPOSITORY: 'owner/repo' };
const call = (command, extra = {}) => spawnSync(process.execPath, [helper, command], {
  encoding: 'utf8', env: { ...process.env, ...env, ...extra }, timeout: 10000,
});
const success = (result, output) => {
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.stdout, `${output}\n`);
  assert.equal(result.stderr, '');
};
const failure = (result, error) => {
  assert.equal(result.status, 1, result.stdout);
  assert.equal(result.stdout, '');
  assert.equal(result.stderr, `ERROR: ${error}\n`);
};
async function scratch(fn) {
  const dir = await mkdtemp(join(tmpdir(), 'ci-artifacts-'));
  try { await fn(dir); } finally { await rm(dir, { recursive: true, force: true }); }
}
async function pr(command, value) {
  await scratch(async dir => {
    const path = join(dir, 'event.json');
    await writeFile(path, JSON.stringify({ pull_request: { head: { ref: value }, title: value } }));
    const result = call(command, { GITHUB_EVENT_PATH: path });
    if (command === 'branch') {
      if (validBranches.includes(value)) success(result, 'Branch valid');
      else failure(result, 'Invalid PR branch');
    } else {
      if (validTitles.includes(value)) success(result, 'PR title valid');
      else failure(result, 'Invalid PR title');
    }
  });
}
const types = ['feat', 'fix', 'hotfix', 'build', 'chore', 'ci', 'docs', 'style', 'refactor', 'perf', 'test'];
const validBranches = [...types.map(type => `${type}/example`),
  'feat/user-authentication', 'fix/login-validation', 'hotfix/payment-error',
  'build/update-dependencies', 'chore/clean-unused-files', 'ci/minimal-deploy-permissions',
  'docs/update-readme', 'style/format-code', 'refactor/user-service',
  'perf/optimize-queries', 'test/user-service-tests',
  'ci/aws/minimal-deploy-permissions', 'feat/a', 'fix/a1/b2-c3'];
const invalidBranches = ['feature/a', 'feat/', 'feat/A', 'feat/a_b', 'feat/-a', 'feat/a-', 'feat/a--b', 'feat/a/b/c', 'feat//a', 'feat/a\n', 'feat/a b', 'feat/a:b'];
const validTitles = [...types.map(type => `${type}: description`), 'feat(auth): implement jwt authentication', 'fix(api): handle invalid responses', 'ci(aws): configure minimal deploy permissions', 'refactor: simplify repository implementation', 'docs: update deployment documentation', 'feat(api)!: change authentication contract', 'feat!: breaking change'];
for (const branch of [...validBranches, ...invalidBranches]) test(`branch ${JSON.stringify(branch)}`, () => pr('branch', branch));
for (const title of [...validTitles, 'feat/example', 'feature: no', 'Feat: no', 'feat: ', 'feat:no', 'feat(): no', 'feat: first\nsecond']) test(`title ${JSON.stringify(title)}`, () => pr('title', title));

test('tags (including deleted and malformed tags) always fail, never write output', async () => {
  await scratch(async dir => {
    const output = join(dir, 'output');
    for (const ref of ['refs/tags/v1.0.0', 'refs/tags/v01.0.0', 'refs/tags/v1.0.0-rc.1']) {
      failure(call('block-deployment', { GITHUB_REF: ref, GITHUB_OUTPUT: output }), 'Deployment blocked: hosting has not been selected; no build, candidate or deployment is permitted for tags');
    }
    assert.deepEqual(await readdir(dir), []);
  });
});

test('publication guard: main first attempt only, full SHA and numeric run identity', async () => {
  const { publicationContext } = await import('./ci.mjs');
  assert.deepEqual(publicationContext(env), { sha, runId: '123', name: `build-${sha}` });
  for (const change of [{ GITHUB_SHA: 'abc' }, { GITHUB_SHA: 'g'.repeat(40) }, { GITHUB_SHA: `${sha}\n` }, { GITHUB_RUN_ID: '' }, { GITHUB_RUN_ID: '123\n' }, { GITHUB_RUN_ATTEMPT: '2' }, { GITHUB_RUN_ATTEMPT: '20' }, { GITHUB_EVENT_NAME: 'pull_request' }, { GITHUB_REF: 'refs/tags/v1.0.0' }, { GITHUB_REF: 'refs/heads/other' }]) {
    assert.throws(() => publicationContext({ ...env, ...change }));
  }
});

test('duplicate lookup paginates, rejects expired duplicates too, and fails closed', async () => {
  const { guardDuplicate } = await import('./ci.mjs');
  const urls = [];
  const request = async path => {
    urls.push(path);
    return path.endsWith('page=1')
      ? { total_count: 101, artifacts: Array.from({ length: 100 }, () => ({ name: 'other' })) }
      : { total_count: 101, artifacts: [{ name: `build-${sha}`, expired: true }] };
  };
  await assert.rejects(guardDuplicate(env, request), /SHA artifact already exists/);
  assert.equal(urls.length, 2);
  assert.match(urls[0], /per_page=100&page=1$/);
  assert.match(urls[1], /page=2$/);
  await guardDuplicate(env, async () => ({ total_count: 0, artifacts: [] }));
  await assert.rejects(guardDuplicate(env, async () => ({})), /Invalid artifact listing/);
  await assert.rejects(guardDuplicate(env, async () => ({ total_count: 1, artifacts: [] })), /Incomplete artifact listing/);
  let reads = 0;
  await assert.rejects(guardDuplicate({ ...env, GITHUB_RUN_ATTEMPT: '2' }, async () => { reads++; }), /first attempt/);
  assert.equal(reads, 0);
});

test('manifest hashes final backend/frontend files and preserves outputs on rejection', async () => {
  await scratch(async dir => {
    for (const name of ['backend', 'frontend']) {
      await mkdir(join(dir, name));
      await writeFile(join(dir, name, 'app.txt'), name);
    }
    success(call('manifest', { CANDIDATE_DIR: dir }), 'Manifest created');
    const manifest = JSON.parse(await readFile(join(dir, 'manifest.json'), 'utf8'));
    assert.deepEqual(manifest, { sha, runId: '123', files: ['backend', 'frontend'].map(name => ({
      path: `${name}/app.txt`, sha256: createHash('sha256').update(name).digest('hex'),
    })) });
    const before = await readFile(join(dir, 'manifest.json'), 'utf8');
    failure(call('manifest', { CANDIDATE_DIR: dir, GITHUB_RUN_ATTEMPT: '2' }), 'Candidate publication requires the first attempt; integrate a new main commit');
    assert.equal(await readFile(join(dir, 'manifest.json'), 'utf8'), before);
    assert.equal(await readFile(join(dir, 'backend/app.txt'), 'utf8'), 'backend');
  });
  await scratch(async dir => {
    failure(call('manifest', { CANDIDATE_DIR: dir }), 'Candidate must contain nonempty backend and frontend directories');
    assert.deepEqual(await readdir(dir), []);
  });
});

const digest = 'b'.repeat(64);
const metadataEnv = { ...env, ARTIFACT_ID: '456', ARTIFACT_DIGEST: digest };
const artifact = { id: 456, name: `build-${sha}`, expired: false, digest: `sha256:${digest}`,
  created_at: '2026-06-01T10:00:00Z', expires_at: '2026-06-16T10:00:00Z',
  workflow_run: { id: 123, head_sha: sha, head_branch: 'main' } };
test('metadata verifies official identity, digest and actual retention before summary', async () => {
  const { verifyMetadata } = await import('./ci.mjs');
  const result = verifyMetadata(metadataEnv, artifact);
  assert.deepEqual(result, { sha, runId: '123', artifactId: '456', name: `build-${sha}`,
    createdAt: artifact.created_at, expiresAt: artifact.expires_at, digest: `sha256:${digest}` });
  for (const change of [{ id: 789 }, { name: 'build-other' }, { expired: true }, { digest: `sha256:${'c'.repeat(64)}` }, { digest: undefined }, { created_at: '' }, { expires_at: '2026-06-17T10:00:00Z' }, { expires_at: artifact.created_at }, { workflow_run: { id: 124, head_sha: sha, head_branch: 'main' } }, { workflow_run: { id: 123, head_sha: 'c'.repeat(40), head_branch: 'main' } }, { workflow_run: undefined }]) {
    assert.throws(() => verifyMetadata(metadataEnv, { ...artifact, ...change }));
  }
  assert.throws(() => verifyMetadata({ ...metadataEnv, ARTIFACT_ID: '' }, artifact));
  assert.throws(() => verifyMetadata({ ...metadataEnv, ARTIFACT_DIGEST: '' }, artifact));
  assert.throws(() => verifyMetadata({ ...metadataEnv, ARTIFACT_DIGEST: `${digest}\n` }, { ...artifact, digest: `sha256:${digest}\n` }));
});

test('metadata command writes exact verified receipt, leaves summary unchanged on rejection', async () => {
  const { run } = await import('./ci.mjs');
  await scratch(async dir => {
    const summary = join(dir, 'summary.md');
    const runtime = { ...metadataEnv, GITHUB_STEP_SUMMARY: summary };
    const paths = [];
    const request = async path => { paths.push(path); return artifact; };
    assert.equal(await run('metadata', runtime, request), 'Artifact metadata verified');
    assert.deepEqual(paths, ['/repos/owner/repo/actions/artifacts/456']);
    const before = await readFile(summary, 'utf8');
    assert.equal(before, `## Verified candidate\n\n\`\`\`json\n${JSON.stringify({ sha, runId: '123', artifactId: '456', name: `build-${sha}`, createdAt: artifact.created_at, expiresAt: artifact.expires_at, digest: `sha256:${digest}` }, null, 2)}\n\`\`\`\n`);
    for (const invalid of [{ ...artifact, id: 789 }, { ...artifact, digest: undefined }]) {
      await assert.rejects(run('metadata', runtime, async () => invalid));
      assert.equal(await readFile(summary, 'utf8'), before);
    }
    await assert.rejects(run('metadata', runtime, async () => { throw new Error('API unavailable'); }), /API unavailable/);
    assert.equal(await readFile(summary, 'utf8'), before);
    success(call('help'), 'Usage: node .github/scripts/ci.mjs <branch|title|guard|manifest|metadata|block-deployment|help>');
    failure(call('guard', { GITHUB_RUN_ATTEMPT: '2' }), 'Candidate publication requires the first attempt; integrate a new main commit');
    assert.equal(await readFile(summary, 'utf8'), before);
  });
});
