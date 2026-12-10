import { readFile, writeFile, appendFile, readdir } from 'node:fs/promises';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import { pathToFileURL } from 'node:url';

const branchPattern = /^(feat|fix|hotfix|build|chore|ci|docs|style|refactor|perf|test)\/([a-z0-9]+(-[a-z0-9]+)*\/)?[a-z0-9]+(-[a-z0-9]+)*$/;
const titlePattern = /^(feat|fix|hotfix|build|chore|ci|docs|style|refactor|perf|test)(\([^()\r\n]+\))?!?: \S[^\r\n]*$/;
const fullSha = /^[a-f0-9]{40}$/;
const positiveId = /^[1-9][0-9]*$/;
const checksum = /^[a-f0-9]{64}$/;
function requireThat(condition, message) {
  if (!condition) throw new Error(message);
}

export function publicationContext(env) {
  requireThat(env.GITHUB_EVENT_NAME === 'push' && env.GITHUB_REF === 'refs/heads/main', 'Candidate publication requires a push to main');
  requireThat(env.GITHUB_RUN_ATTEMPT === '1', 'Candidate publication requires the first attempt; integrate a new main commit');
  requireThat(fullSha.test(env.GITHUB_SHA ?? ''), 'Invalid full commit SHA');
  requireThat(positiveId.test(env.GITHUB_RUN_ID ?? ''), 'Invalid run ID');
  return { sha: env.GITHUB_SHA, runId: env.GITHUB_RUN_ID, name: `build-${env.GITHUB_SHA}` };
}

function repositoryPath(env) {
  requireThat(/^[a-zA-Z0-9_.-]+\/[a-zA-Z0-9_.-]+$/.test(env.GITHUB_REPOSITORY ?? ''), 'Invalid repository');
  return `/repos/${env.GITHUB_REPOSITORY}/actions/artifacts`;
}

// Read only. A failed response is never interpreted as absence of an artifact.
function apiReader(env) {
  return async path => {
    requireThat(Boolean(env.GITHUB_TOKEN), 'Missing Actions API token');
    const response = await fetch(`https://api.github.com${path}`, {
      headers: { Authorization: `Bearer ${env.GITHUB_TOKEN}`, Accept: 'application/vnd.github+json',
        'X-GitHub-Api-Version': '2022-11-28' },
      signal: AbortSignal.timeout(30000), redirect: 'error',
    });
    requireThat(response.ok, `GitHub artifact API failed (${response.status})`);
    return response.json();
  };
}

export async function guardDuplicate(env, request = apiReader(env)) {
  const { name } = publicationContext(env);
  const path = repositoryPath(env);
  let seen = 0;
  let expected;
  for (let page = 1; ; page++) {
    const data = await request(`${path}?name=${name}&per_page=100&page=${page}`);
    requireThat(Number.isSafeInteger(data.total_count) && data.total_count >= 0 && Array.isArray(data.artifacts), 'Invalid artifact listing');
    expected ??= data.total_count;
    requireThat(expected === data.total_count, 'Artifact listing changed during lookup; publication blocked');
    requireThat(data.artifacts.every(a => typeof a.name === 'string'), 'Invalid artifact listing');
    requireThat(!data.artifacts.some(a => a.name === name), 'SHA artifact already exists; integrate a new main commit');
    seen += data.artifacts.length;
    if (seen === expected) return;
    requireThat(data.artifacts.length === 100 && seen < expected, 'Incomplete artifact listing');
  }
}

async function manifest(env) {
  const { sha, runId } = publicationContext(env);
  requireThat(Boolean(env.CANDIDATE_DIR), 'Missing candidate directory');
  const files = [];
  async function walk(relative) {
    const entries = await readdir(join(env.CANDIDATE_DIR, relative), { withFileTypes: true });
    entries.sort((a, b) => a.name < b.name ? -1 : a.name > b.name ? 1 : 0);
    for (const entry of entries) {
      const path = `${relative}/${entry.name}`;
      if (entry.isDirectory()) await walk(path);
      else {
        requireThat(entry.isFile(), 'Candidate contains a symlink or unsupported file');
        const bytes = await readFile(join(env.CANDIDATE_DIR, path));
        files.push({ path, sha256: createHash('sha256').update(bytes).digest('hex') });
      }
    }
  }
  for (const component of ['backend', 'frontend']) {
    const count = files.length;
    try { await walk(component); } catch (error) {
      if (error.code !== 'ENOENT') throw error;
    }
    requireThat(files.length > count, 'Candidate must contain nonempty backend and frontend directories');
  }
  // Exclusive create: a second invocation cannot rewrite an existing manifest.
  await writeFile(join(env.CANDIDATE_DIR, 'manifest.json'), `${JSON.stringify({ sha, runId, files }, null, 2)}\n`, { flag: 'wx' });
}

export function verifyMetadata(env, artifact) {
  const { sha, runId, name } = publicationContext(env);
  requireThat(positiveId.test(env.ARTIFACT_ID ?? '') && checksum.test(env.ARTIFACT_DIGEST ?? ''), 'Missing or invalid upload identity outputs');
  requireThat(String(artifact.id) === env.ARTIFACT_ID && artifact.name === name && artifact.expired === false, 'Artifact identity mismatch');
  requireThat(String(artifact.workflow_run?.id) === runId && artifact.workflow_run?.head_sha === sha && artifact.workflow_run?.head_branch === 'main', 'Artifact origin mismatch');
  const digest = `sha256:${env.ARTIFACT_DIGEST}`;
  requireThat(artifact.digest === digest, 'Artifact digest missing or mismatched');
  const created = Date.parse(artifact.created_at);
  const expires = Date.parse(artifact.expires_at);
  requireThat(Number.isFinite(created) && Number.isFinite(expires) && expires > created && expires - created <= 15 * 86400000, 'Invalid artifact creation/expiry or retention exceeds 15 days');
  return { sha, runId, artifactId: env.ARTIFACT_ID, name,
    createdAt: artifact.created_at, expiresAt: artifact.expires_at, digest };
}

export async function run(command, env = process.env, request = apiReader(env)) {
  if (command === 'branch' || command === 'title') {
    const event = JSON.parse(await readFile(env.GITHUB_EVENT_PATH, 'utf8'));
    const value = command === 'branch' ? event.pull_request?.head?.ref : event.pull_request?.title;
    // JS $ also matches before a final newline; reject line breaks explicitly.
    const pattern = command === 'branch' ? branchPattern : titlePattern;
    requireThat(typeof value === 'string' && !/[\r\n]/.test(value) && pattern.test(value), command === 'branch' ? 'Invalid PR branch' : 'Invalid PR title');
    return command === 'branch' ? 'Branch valid' : 'PR title valid';
  }
  if (command === 'block-deployment') throw new Error('Deployment blocked: hosting has not been selected; no build, candidate or deployment is permitted for tags');
  if (command === 'guard') {
    await guardDuplicate(env, request);
    return 'Candidate publication permitted';
  }
  if (command === 'manifest') {
    await manifest(env);
    return 'Manifest created';
  }
  if (command === 'metadata') {
    publicationContext(env);
    requireThat(positiveId.test(env.ARTIFACT_ID ?? ''), 'Missing or invalid upload identity outputs');
    const result = verifyMetadata(env, await request(`${repositoryPath(env)}/${env.ARTIFACT_ID}`));
    requireThat(Boolean(env.GITHUB_STEP_SUMMARY), 'Missing summary destination');
    await appendFile(env.GITHUB_STEP_SUMMARY, `## Verified candidate\n\n\`\`\`json\n${JSON.stringify(result, null, 2)}\n\`\`\`\n`);
    return 'Artifact metadata verified';
  }
  if (command === 'help') return 'Usage: node .github/scripts/ci.mjs <branch|title|guard|manifest|metadata|block-deployment|help>';
  throw new Error('Unknown command; use help');
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try { console.log(await run(process.argv[2])); }
  catch (error) { console.error(`ERROR: ${error.message}`); process.exitCode = 1; }
}
