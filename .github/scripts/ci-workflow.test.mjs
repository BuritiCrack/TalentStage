import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

test('validation gates build while deployment remains a separate fail-closed stage', async () => {
  const workflow = await readFile('.github/workflows/ci-cd.yml', 'utf8');
  const validation = workflow.split('  validate:')[1]?.split('  build:')[0];
  assert.ok(validation, 'a dedicated validation job must precede build');
  const build = workflow.split('  build:')[1].split('  deployment-blocked:')[0];
  const deploy = workflow.split('  deployment-blocked:')[1];
  assert.match(validation, /name: 1\. Validation/);
  assert.match(validation, /github\.event_name == 'pull_request' \|\| \(github\.event_name == 'push' && github\.ref == 'refs\/heads\/main' && !github\.event\.deleted\)/);
  for (const command of ['branch', 'title']) {
    const step = validation.split('      - name:').find(block => block.includes(`ci.mjs ${command}`));
    assert.ok(step);
    assert.match(step, /if: github.event_name == 'pull_request'/);
  }
  assert.match(validation, /node --test \.github\/scripts\/ci.test.mjs \.github\/scripts\/ci-workflow.test.mjs/);
  assert.match(validation, /ci.mjs guard/);
  assert.doesNotMatch(validation, /dotnet|upload-artifact/);
  assert.match(build, /name: 2\. Build, test and package/);
  assert.match(build, /needs: validate/);
  assert.doesNotMatch(build, /ci.mjs (branch|title)|node --test/);
  assert.match(deploy, /name: 3\. Deploy \(blocked until hosting is selected\)/);
  assert.match(deploy, /github\.ref, 'refs\/tags\/'/);
  assert.doesNotMatch(deploy, /needs:|dotnet|upload-artifact|download-artifact/);
});

test('candidate paths use runner context only in step environments', async () => {
  const workflow = await readFile('.github/workflows/ci-cd.yml', 'utf8');
  const build = workflow.split('  build:')[1].split('  deployment-blocked:')[0];
  // GitHub rejects runner context in jobs.<job>.env before any job executes.
  assert.doesNotMatch(build.split('    steps:')[0], /\$\{\{\s*runner\./);
  const steps = build.split('      - name:').slice(1);
  const consumers = steps.filter(step => /dotnet publish|ci\.mjs manifest/.test(step));
  assert.equal(consumers.length, 3);
  for (const step of consumers) {
    assert.match(step, /\n        env:\r?\n          CANDIDATE_DIR: \$\{\{ runner\.temp \}\}\/candidate\r?\n/);
  }
  const upload = steps.find(step => /uses: actions\/upload-artifact@/.test(step));
  assert.match(upload, /path: \$\{\{ runner\.temp \}\}\/candidate/);
});

test('workflow wiring keeps candidates main-only and tags blocked without rebuilding', async () => {
  const workflow = await readFile('.github/workflows/ci-cd.yml', 'utf8');
  assert.match(workflow, /types: \[opened, synchronize, reopened, edited, ready_for_review\]/);
  assert.match(workflow, /tags: \['v\*'\]/);
  const gate = workflow.split('  deployment-blocked:')[1];
  assert.match(gate, /github\.ref, 'refs\/tags\/'/);
  assert.match(gate, /node \.github\/scripts\/ci.mjs block-deployment/);
  assert.doesNotMatch(gate, /dotnet|upload-artifact/);
  const build = workflow.split('  build:')[1].split('  deployment-blocked:')[0];
  assert.match(build, /github\.event_name == 'pull_request' \|\| \(github\.event_name == 'push' && github\.ref == 'refs\/heads\/main' && !github\.event\.deleted\)/);
  assert.equal((build.match(/dotnet build /g) || []).length, 1);
  assert.equal((build.match(/dotnet publish /g) || []).length, 2);
  for (const line of build.split('\n').filter(line => /dotnet (test|publish)/.test(line))) {
    assert.match(line, /--no-build --no-restore -c Release/);
  }
  for (const block of build.split('      - name:').slice(1).filter(block => /ci.mjs (guard|manifest|metadata)|dotnet publish|upload-artifact@/.test(block))) {
    assert.match(block, /if: github.event_name == 'push' && github.ref == 'refs\/heads\/main'/);
  }
  assert.match(build, /retention-days: 15/);
  assert.match(build, /overwrite: false/);
  assert.match(build, /if-no-files-found: error/);
  assert.match(build, /EnableNETAnalyzers=true/);
  assert.match(build, /RunAnalyzersDuringBuild=true/);
  assert.match(build, /CodeAnalysisTreatWarningsAsErrors=true/);
  assert.doesNotMatch(workflow, /secrets\.|id-token|concurrency:|environment:/);
  for (const use of workflow.matchAll(/uses: (actions\/[^@]+)@([^\s]+)/g)) assert.match(use[2], /^[a-f0-9]{40}$/);
  for (const path of ['.github/workflows/deploy.yml', 'Logistico_WebAPI/.github/workflows/deploy.yml']) {
    await assert.rejects(readFile(path), { code: 'ENOENT' });
  }
});
