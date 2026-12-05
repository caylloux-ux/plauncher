// Applique les migrations manquantes sur la base D1 (une seule fois chacune) et les note dans la table schema_log.
// Premier lancement : la base existe deja ; on repere ce qui est deja applique en regardant sa structure.
import { execSync } from 'node:child_process';
import fs from 'node:fs';

const W = 'npx --yes wrangler@3 d1 execute plauncher --remote --yes ';
const run = a => execSync(W + a, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
const rows = sql => { const o = JSON.parse(run('--json --command "' + sql + '"')); return (o[0] && o[0].results) || []; };
const files = fs.readdirSync('migrations').filter(f => /^\d+_.*\.sql$/.test(f)).sort();

run('--command "CREATE TABLE IF NOT EXISTS schema_log (name TEXT PRIMARY KEY, at INTEGER NOT NULL)"');
const done = new Set(rows('SELECT name FROM schema_log').map(r => r.name));
const mark = f => { run('--command "INSERT OR IGNORE INTO schema_log(name,at) VALUES(\'' + f + '\',' + Date.now() + ')"'); done.add(f); };

if (done.size === 0) {
  // base deja en service : 0001 a 0009 sont appliquees ; 0010 et 0011 se reconnaissent a leur effet
  const hasTags = rows('PRAGMA table_info(users)').some(c => c.name === 'tags');
  const hasSite = rows("SELECT name FROM sqlite_master WHERE type='table' AND name='site'").length > 0;
  for (const f of files) {
    const n = parseInt(f, 10);
    if (n <= 9 || (n === 10 && hasTags) || (n === 11 && hasSite)) mark(f);
  }
}
for (const f of files) {
  if (done.has(f)) continue;
  console.log('Migration : ' + f);
  run('--file=migrations/' + f);
  mark(f);
}
console.log('Base a jour.');
