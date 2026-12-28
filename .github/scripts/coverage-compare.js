'use strict';

// Compares the line and branch coverage of two coverlet runs (cobertura XML).
// Usage: node coverage-compare.js <pr-results-dir> [base-results-dir]
// Each directory is a `dotnet test --results-directory`; the totals of every
// coverage.cobertura.xml found in it are summed. With one directory, it prints the coverage
// and exits 0. With two, it fails (exit 1) when any metric is more than MAX_DROP percentage
// points lower in the PR than in the base.

const fs = require('node:fs');
const path = require('node:path');

const MAX_DROP = 0.1;
// Absorbs floating-point error so that a drop of exactly MAX_DROP passes.
const EPSILON = 1e-9;

const METRICS = [
  { name: 'lines', covered: 'lines-covered', valid: 'lines-valid' },
  { name: 'branches', covered: 'branches-covered', valid: 'branches-valid' },
];

function fail(message) {
  console.log(`::error::${message}`);
  process.exit(1);
}

function findReports(dir) {
  const reports = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const entryPath = path.join(dir, entry.name);
    if (entry.isDirectory()) reports.push(...findReports(entryPath));
    else if (entry.name === 'coverage.cobertura.xml') reports.push(entryPath);
  }
  return reports;
}

function readCoverage(dir, label) {
  let reports;
  try {
    reports = findReports(dir);
  } catch {
    fail(`No ${label} coverage: cannot read ${dir}`);
  }
  if (!reports.length) fail(`No ${label} coverage: ${dir} has no coverage.cobertura.xml`);
  const totals = {};
  for (const report of reports) {
    const root = /<coverage\s[^>]*>/.exec(fs.readFileSync(report, 'utf8'));
    if (!root) fail(`No ${label} coverage: ${report} has no <coverage> element`);
    for (const { covered, valid } of METRICS) {
      const counts = {};
      // A missing, empty or non-integer count fails instead of reading as 0.
      for (const attribute of [covered, valid]) {
        const match = new RegExp(`\\s${attribute}="(\\d+)"`).exec(root[0]);
        if (!match) fail(`No ${label} coverage: ${report} has no valid ${attribute}`);
        counts[attribute] = Number(match[1]);
        totals[attribute] = (totals[attribute] || 0) + counts[attribute];
      }
      if (counts[covered] > counts[valid]) {
        fail(`No ${label} coverage: ${report} has ${covered} greater than ${valid}`);
      }
    }
  }
  if (!totals['lines-valid']) fail(`No ${label} coverage: ${dir} has no measured lines`);
  const percents = {};
  for (const { name, covered, valid } of METRICS) {
    percents[name] = totals[valid] ? (100 * totals[covered]) / totals[valid] : 100;
    if (!Number.isFinite(percents[name])) {
      fail(`No ${label} coverage: ${dir} has no valid ${name} counts`);
    }
  }
  return percents;
}

function pad(value, width) {
  return String(value).padStart(width);
}

const [prDir, baseDir] = process.argv.slice(2);
if (!prDir) fail('Usage: node coverage-compare.js <pr-results-dir> [base-results-dir]');

const pr = readCoverage(prDir, 'PR');

if (!baseDir) {
  console.log('Coverage (%), no base to compare with');
  console.log(`${'metric'.padEnd(10)}${pad('value', 8)}`);
  for (const { name } of METRICS) console.log(`${name.padEnd(10)}${pad(pr[name].toFixed(2), 8)}`);
  process.exit(0);
}

const base = readCoverage(baseDir, 'base');
const drops = [];
console.log(`Coverage (%), PR vs base; fails when a metric drops by more than ${MAX_DROP} points`);
console.log(`${'metric'.padEnd(10)}${pad('base', 8)}${pad('PR', 8)}${pad('diff', 8)}  result`);
for (const { name } of METRICS) {
  const diff = pr[name] - base[name];
  const dropped = -diff - MAX_DROP > EPSILON;
  if (dropped) drops.push({ name, diff });
  const sign = diff >= 0 ? '+' : '-';
  console.log(
    `${name.padEnd(10)}${pad(base[name].toFixed(2), 8)}${pad(pr[name].toFixed(2), 8)}` +
      `${pad(sign + Math.abs(diff).toFixed(2), 8)}  ${dropped ? 'DROP' : 'ok'}`
  );
}

for (const { name, diff } of drops) {
  console.log(
    `::error::${name} coverage dropped from ${base[name].toFixed(2)}% to ${pr[name].toFixed(2)}% ` +
      `(${diff.toFixed(2)} points, more than ${MAX_DROP} allowed)`
  );
}
process.exit(drops.length ? 1 : 0);
