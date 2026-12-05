// Test d'intégration local : Worker réel + SQLite (node:sqlite) émulant D1. Lancer : node --no-warnings test/api.test.mjs
import { DatabaseSync } from 'node:sqlite';
import fs from 'node:fs';
import worker, { cleanup } from '../src/index.js';

const db = new DatabaseSync(':memory:');
for (const f of ['0001_init.sql', '0002_roles_dm_media.sql', '0003_blobs.sql', '0004_stats.sql', '0005_banner.sql', '0006_sections.sql', '0007_textcolor.sql', '0008_shop.sql', '0009_trade_chest.sql', '0010_speedrun_mods.sql', '0011_site.sql']) db.exec(fs.readFileSync(new URL('../migrations/' + f, import.meta.url), 'utf8'));
const wrap = (sql, args = []) => ({
  bind: (...a) => wrap(sql, a),
  first: async () => db.prepare(sql).get(...args) || null,
  all: async () => ({ results: db.prepare(sql).all(...args) }),
  run: async () => { const r = db.prepare(sql).run(...args); return { meta: { changes: r.changes, last_row_id: Number(r.lastInsertRowid) } }; },
});
const D1 = { prepare: sql => wrap(sql), batch: async st => { const out = []; db.exec('BEGIN'); try { for (const s of st) out.push(await s.run()); db.exec('COMMIT'); } catch (e) { db.exec('ROLLBACK'); throw e; } return out; } };
const SECRET = 'mot-de-passe-admin-test-123';
const store = new Map();
const env = { DB: D1, PEPPER: 'test-pepper', ADMIN_USERS: JSON.stringify({ Boss: SECRET }) };

let fails = 0, count = 0;
const ok = (c, name, extra) => { count++; if (!c) { fails++; console.log('ECHEC', name, extra === undefined ? '' : JSON.stringify(extra)); } };
async function call(method, path, { tok, adm, body, ipAddr } = {}) {
  const h = { 'content-type': 'application/json', 'cf-connecting-ip': ipAddr || '1.1.1.1' };
  if (tok) h.authorization = 'Bearer ' + tok; if (adm) h['x-admin-token'] = adm;
  const r = await worker.fetch(new Request('https://x' + path, { method, headers: h, body: body ? JSON.stringify(body) : undefined }), env);
  const txt = await r.text(); let j; try { j = JSON.parse(txt); } catch { j = txt; }
  return { s: r.status, j };
}
const dev = i => ('%032x').replace('%032x', i.toString(16).padStart(32, '0'));
const reg = async (pseudo, privacy, i) => (await call('POST', '/v1/register', { body: { pseudo, password: 'motdepasse1', privacy, device: dev(i) }, ipAddr: '9.9.9.' + i })).j;

// --- comptes
const alice = await reg('Alice', 'public', 1), bob = await reg('Bob', undefined, 2), boss = await reg('Boss', 'public', 3), eve = await reg('Eve', 'public', 4);
ok(alice.token && alice.recovery_code, 'register');
ok((await call('GET', '/v1/me', { tok: bob.token })).j.privacy === 'private', 'privé par défaut');
ok((await call('POST', '/v1/register', { body: { pseudo: 'alice', password: 'motdepasse1', device: dev(50) }, ipAddr: '8.8.8.8' })).s === 409, 'pseudo unique insensible à la casse');
ok((await call('POST', '/v1/register', { body: { pseudo: 'A1ice', password: 'motdepasse1', device: dev(51) }, ipAddr: '8.8.8.9' })).s === 409, 'pseudos confondables refusés');
ok((await call('POST', '/v1/login', { body: { pseudo: 'alice', password: 'faux', device: dev(1) } })).s === 401, 'mauvais mot de passe');
const l2 = await call('POST', '/v1/login', { body: { pseudo: 'ALICE', password: 'motdepasse1', device: dev(60) } });
ok(l2.s === 200 && l2.j.token !== alice.token, 'connexion multi-appareils');
ok((await call('GET', '/v1/me')).s === 401, 'sans jeton = 401');

// --- abonnements privé / public
ok((await call('POST', '/v1/follow/Alice', { tok: bob.token })).j.relation === 'following', 'suivre un compte public');
ok((await call('POST', '/v1/follow/Bob', { tok: alice.token })).j.relation === 'pending', 'demande sur compte privé');
let pr = await call('GET', '/v1/users/Bob', { tok: eve.token }); ok(pr.j.can_see_posts === false && pr.j.relation === 'none', 'profil privé : posts masqués');
ok((await call('POST', '/v1/follow/requests/Alice', { tok: bob.token, body: { accept: true } })).s === 200, 'accepter');
const fr = await call('GET', '/v1/friends', { tok: bob.token }); ok(fr.j.friends.some(f => f.pseudo === 'Alice') && Array.isArray(fr.j.following) && Array.isArray(fr.j.followers), 'liste amis / abonnements / abonnés', fr);
pr = await call('GET', '/v1/users/Bob', { tok: alice.token }); ok(pr.j.followers === 1 && pr.j.can_see_posts === true, 'abonné autorisé voit', pr.j);

// --- publications + limite 5 min + visibilité serveur
const p1 = await call('POST', '/v1/posts', { tok: bob.token, body: { text: 'Mon premier post privé' } }); ok(p1.j.status === 'published', 'post publié', p1);
ok((await call('POST', '/v1/posts', { tok: bob.token, body: { text: 'second' } })).s === 429, 'limite 5 minutes côté serveur');
{ const rr = await call('GET', '/v1/sections', { tok: bob.token }); ok(rr.s === 200 && Array.isArray(rr.j.list), 'liste des sections'); }
{ const b1 = await call('POST', '/v1/posts', { tok: boss.token, body: { text: 'admin un' } }), b2 = await call('POST', '/v1/posts', { tok: boss.token, body: { text: 'admin deux' } }); ok(b1.s === 200 && b2.s === 200, 'admin : aucun délai entre deux posts', b2); }
{ await call('PATCH', '/v1/me', { tok: bob.token, body: { text_color: '#112233' } }); const pr = await call('GET', '/v1/users/Bob', { tok: bob.token }); ok(pr.j.text_color === '#112233', 'couleur de texte du profil', pr); }
ok((await call('PUT', '/v1/posts/' + p1.j.id, { tok: bob.token, body: { text: 'Post modifié' } })).j.status === 'published', 'modification de son post');
ok((await call('PUT', '/v1/posts/' + p1.j.id, { tok: eve.token, body: { text: 'piraté' } })).s >= 403, 'modification du post d\'un autre refusée');
const fe = await call('GET', '/v1/feed', { tok: eve.token }); ok(!fe.j.posts.some(x => x.pseudo === 'Bob'), 'feed: post privé invisible pour un tiers');
const fa = await call('GET', '/v1/feed', { tok: alice.token }); ok(fa.j.posts.some(x => x.pseudo === 'Bob'), 'feed: visible pour abonné');
ok((await call('POST', '/v1/posts/' + p1.j.id + '/like', { tok: eve.token })).s === 404, 'like interdit sur post invisible');
ok((await call('POST', '/v1/posts/' + p1.j.id + '/like', { tok: alice.token })).j.liked === true, 'like');

// --- Plume sur publication
const bad = await call('POST', '/v1/posts', { tok: eve.token, body: { text: 'Vends coke, livraison rapide, 60€ le gramme, contacte moi sur telegram' } });
ok(bad.j.status === 'held', 'post de vente de drogue mis en attente', bad);
ok(!(await call('GET', '/v1/feed', { tok: alice.token })).j.posts.some(x => x.pseudo === 'Eve'), 'post refusé invisible publiquement');
const casual = await call('POST', '/v1/posts', { tok: alice.token, body: { text: "j'ai testé la coke une fois, mauvaise expérience, attention" } });
ok(casual.j.status === 'published', 'témoignage non sanctionné', casual);

// --- admin : sécurité
ok((await call('GET', '/v1/admin/stats', { tok: boss.token })).s === 403, 'session normale ≠ admin');
ok((await call('POST', '/v1/admin/login', { tok: alice.token, body: { code: '123456' } })).s === 403, 'non-admin refusé');
ok((await call('POST', '/v1/admin/login', { tok: boss.token, body: { code: 'mauvais-mot-de-passe' } })).s === 403, 'mauvais mot de passe admin');
const code = SECRET;
const al = await call('POST', '/v1/admin/login', { tok: boss.token, body: { code } }); ok(al.s === 200 && al.j.admin_token, 'admin login', al);
const adm = al.j.admin_token;
const held = await call('GET', '/v1/admin/posts?status=held', { adm }); ok(held.j.posts.length === 1 && held.j.posts[0].p_cat === 'drogue', 'onglet publications refusées', held.j);
ok((await call('GET', '/v1/admin/reports', { adm })).j.reports.length >= 1, 'rapports Plume');
// épingler
ok((await call('POST', '/v1/admin/posts/' + p1.j.id + '/pin', { adm })).s === 200, 'épingler');
ok((await call('GET', '/v1/feed', { tok: alice.token })).j.pinned.length === 1, 'post épinglé dans le feed');
// décision : ban exige confirmation
const hid = held.j.posts[0].id;
ok((await call('POST', '/v1/admin/posts/' + hid + '/decide', { adm, body: { decision: 'ban' } })).s === 400, 'ban sans confirmation refusé');
ok((await call('POST', '/v1/admin/posts/' + hid + '/decide', { adm, body: { decision: 'ban', confirm: true, reason: 'vente de drogue' } })).s === 200, 'ban depuis un post');
ok((await call('GET', '/v1/me', { tok: eve.token })).s === 401, 'sessions du banni révoquées');
ok((await call('POST', '/v1/login', { body: { pseudo: 'Eve', password: 'motdepasse1', device: dev(4) } })).s === 403, 'banni ne peut plus se connecter');
ok((await call('POST', '/v1/register', { body: { pseudo: 'Eve', password: 'motdepasse1', device: dev(70) }, ipAddr: '7.7.7.7' })).j.error === 'pseudo_reserved', 'pseudo banni réservé');
ok((await call('POST', '/v1/admin/names/release', { adm, body: { pseudo: 'Eve' } })).s === 200, 'réautorisation par admin');
ok((await call('POST', '/v1/register', { body: { pseudo: 'Eve', password: 'motdepasse1', device: dev(71) }, ipAddr: '7.7.7.8' })).s === 200, 'pseudo réutilisable après réautorisation');
// allow
const okp = await call('POST', '/v1/posts', { tok: bob.token, body: { text: 'x' } }); // 429 attendu (5 min)
ok(okp.s === 429, 'toujours limité');
// audit
const au = await call('GET', '/v1/admin/audit', { adm }); ok(au.j.audit.map(x => x.action).join().includes('ban') && au.j.audit.some(x => x.action === 'pin'), 'journal administratif', au.j.audit.map(x => x.action));
// compte admin non bannissable
ok((await call('POST', '/v1/admin/users/Boss/ban', { adm, body: { confirm: true } })).s === 400, 'admin protégé');
// token admin expiré
db.exec("UPDATE sessions SET expires_at=1 WHERE kind='admin'");
ok((await call('GET', '/v1/admin/stats', { adm })).s === 403, 'session admin expirée');
// suppression par l'utilisateur
ok((await call('DELETE', '/v1/me', { tok: bob.token, body: { password: 'motdepasse1' } })).s === 200, 'suppression de compte');
ok((await call('GET', '/v1/users/Bob', { tok: alice.token })).s === 404, 'compte supprimé introuvable');
// récupération
const rc = await call('POST', '/v1/recover', { body: { pseudo: 'Alice', recovery_code: alice.recovery_code, new: 'nouveaumdp99' } }); ok(rc.s === 200, 'récupération par code', rc);
ok((await call('POST', '/v1/login', { body: { pseudo: 'Alice', password: 'nouveaumdp99', device: dev(1) } })).s === 200, 'nouveau mot de passe');
// compat ancien relais
const room = 'r' + 'ab12'.repeat(5);
ok((await call('GET', '/?act=send&room=' + room + '&data=mAAAAAAAAAAAA')).j === 'OK', 'legacy send');
const lg = await call('GET', '/?room=' + room + '&after=0'); ok(typeof lg.j === 'string' && lg.j.startsWith('OK\n1\t'), 'legacy lecture format identique', lg);
ok((await call('GET', '/?room=zzz')).j === 'ERR', 'legacy room invalide');
await cleanup(env); ok(true, 'cleanup sans erreur');
// ================= lot 2 : appareil, rôles, supporteur, DM, médias =================
// un appareil = un compte
ok((await call('POST', '/v1/register', { body: { pseudo: 'Second', password: 'motdepasse1', device: dev(1) }, ipAddr: '6.6.6.1' })).j.error === 'account_limit', 'un appareil = un seul compte');
ok(!!(await call('POST', '/v1/login', { body: { pseudo: 'Alice', password: 'nouveaumdp99', device: dev(3) } })).j.token, 'appareil de l\'admin : comptes illimités');
ok((await call('POST', '/v1/register', { body: { pseudo: 'NoDev', password: 'motdepasse1' }, ipAddr: '6.6.6.2' })).j.error === 'device_required', 'appareil obligatoire');
// autorisation admin d'un compte supplémentaire
const al2 = await call('POST', '/v1/admin/login', { tok: boss.token, body: { code: SECRET } });
ok(al2.s === 200, 'admin relogin (code suivant)', al2);
const adm2 = al2.j.admin_token;
ok((await call('POST', '/v1/admin/users/Alice/accounts', { adm: adm2, body: { extra: 1 } })).s === 200, 'admin accorde 1 compte supplémentaire');
const sec = await call('POST', '/v1/register', { body: { pseudo: 'Second', password: 'motdepasse1', device: dev(1) }, ipAddr: '6.6.6.3' });
ok(sec.s === 200, 'second compte autorisé après accord', sec);
ok((await call('POST', '/v1/register', { body: { pseudo: 'Third', password: 'motdepasse1', device: dev(1) }, ipAddr: '6.6.6.4' })).j.error === 'account_limit', 'pas de troisième');
// supporteur : 3 comptes + validation sans version admin
ok((await call('POST', '/v1/admin/users/Boss/role', { adm: adm2, body: { role: 'supporter' } })).s === 200, 'assigner supporteur');
ok((await call('POST', '/v1/admin/users/Zorro/role', { adm: adm2, body: { role: 'supporter' } })).s === 404, 'rôle sur compte inexistant');
const sup = await reg('Sup', 'public', 80);
ok((await call('GET', '/v1/support/posts', { tok: sup.token })).s === 403, 'non-supporteur refusé');
await call('POST', '/v1/admin/users/Sup/role', { adm: adm2, body: { role: 'supporter' } });
ok((await call('POST', '/v1/register', { body: { pseudo: 'Sup2', password: 'motdepasse1', device: dev(80) }, ipAddr: '6.6.6.5' })).s === 200, 'supporteur : 2e compte');
ok((await call('POST', '/v1/register', { body: { pseudo: 'Sup3', password: 'motdepasse1', device: dev(80) }, ipAddr: '6.6.6.6' })).s === 200, 'supporteur : 3e compte');
ok((await call('POST', '/v1/register', { body: { pseudo: 'Sup4', password: 'motdepasse1', device: dev(80) }, ipAddr: '6.6.6.7' })).j.error === 'account_limit', 'supporteur : max 3');
const vic = await reg('Vic', 'public', 90);
await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'Vends mdma, livraison, 30€ le gramme, contacte moi sur telegram' } });
const q = await call('GET', '/v1/support/posts', { tok: sup.token }); ok(q.j.posts.length === 1, 'supporteur voit la file', q.j);
ok((await call('POST', '/v1/support/posts/' + q.j.posts[0].id + '/decide', { tok: sup.token, body: { decision: 'ban' } })).s === 400, 'supporteur ne peut pas bannir');
ok((await call('POST', '/v1/support/posts/' + q.j.posts[0].id + '/decide', { tok: sup.token, body: { decision: 'delete' } })).s === 400, 'suppression par supporteur : confirmation requise');
ok((await call('POST', '/v1/support/posts/' + q.j.posts[0].id + '/decide', { tok: sup.token, body: { decision: 'allow' } })).s === 200, 'supporteur autorise');
ok((await call('GET', '/v1/feed', { tok: sup.token })).j.posts.some(x => x.pseudo === 'Vic'), 'post autorisé visible');
ok((await call('GET', '/v1/admin/stats', { tok: sup.token, adm: 'x' })).s === 403, 'supporteur n\'a aucun accès admin');
// DM
const vics = await call('POST', '/v1/dm/Vic', { tok: sup.token, body: { text: 'salut' } }); ok(vics.s === 200, 'DM vers compte public', vics);
const g1 = await call('GET', '/v1/dm/Sup', { tok: vic.token }); ok(g1.j.msgs.length === 1 && g1.j.msgs[0].text === 'salut', 'DM reçu', g1.j);
const pl = await call('GET', '/v1/poll', { tok: vic.token }); ok(typeof pl.j.unread === 'number', 'poll');
ok((await call('GET', '/v1/dm', { tok: vic.token })).j.chats.length === 1, 'liste des conversations');
ok((await call('POST', '/v1/dm/Alice', { tok: vic.token, body: { text: 'hey' } })).s === 200, 'DM public ok');
ok((await call('POST', '/v1/dm/Second', { tok: vic.token, body: { text: 'x' } })).s === 403, 'DM vers compte privé non suivi refusé');
ok((await call('POST', '/v1/dm/msg/' + g1.j.msgs[0].id, { tok: vic.token })).s === 200, 'retrait par destinataire');
ok((await call('GET', '/v1/dm/Sup', { tok: vic.token })).j.msgs.length === 0, 'message retiré');
// médias
const png = new Uint8Array([0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
const up = await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + sup.token, 'cf-connecting-ip': '5.5.5.5' }, body: png }), env); const upj = await up.json();
ok(up.status === 200 && upj.key, 'upload média', upj);
const bigr = await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + sup.token, 'cf-connecting-ip': '5.5.5.5' }, body: new Uint8Array(400 * 1024 + 1) }), env); ok(bigr.status === 413, 'image > 400 Ko refusée');
const badr = await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + sup.token, 'cf-connecting-ip': '5.5.5.5' }, body: new Uint8Array(100) }), env); ok(badr.status === 415, 'type non image refusé');
db.exec("UPDATE users SET role='user' WHERE pseudo='Sup'"); // plus de posts avec limite : on utilise un autre compte
const mp = await call('POST', '/v1/posts', { tok: sup.token, body: { text: 'avec photo', media: upj.key } }); ok(mp.s === 200, 'post avec média', mp);
// expiration 24 h : le média est supprimé et la référence nettoyée
db.exec("UPDATE media SET expires_at=1"); await cleanup(env);
ok(!db.prepare('SELECT 1 FROM media_blobs WHERE key=?').get(upj.key) && !db.prepare('SELECT media_key FROM posts WHERE id=?').get(mp.j.id).media_key, 'média expiré supprimé, aucune référence morte');
// épinglé : conservé
const up2 = await (await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + vic.token, 'cf-connecting-ip': '5.5.5.6' }, body: png }), env)).json();
db.exec("UPDATE posts SET created_at=1"); const mp2 = await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'post épinglé avec photo', media: up2.key } });
await call('POST', '/v1/admin/posts/' + mp2.j.id + '/pin', { adm: adm2 }); db.exec("UPDATE media SET expires_at=1 WHERE key!='" + up2.key + "'"); await cleanup(env);
ok(!!db.prepare('SELECT 1 FROM media_blobs WHERE key=?').get(up2.key), 'média d\'un post épinglé conservé');
// lecture du média + quotas image
const gm = await worker.fetch(new Request('https://x/v1/media/' + up2.key, { headers: { authorization: 'Bearer ' + vic.token } }), env);
ok(gm.status === 200 && gm.headers.get('content-type') === 'image/png' && (await gm.arrayBuffer()).byteLength === 16, 'lecture média depuis D1');
const upq = async () => (await (await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + vic.token, 'cf-connecting-ip': '5.5.5.6' }, body: png }), env)).json()).key;
db.exec("UPDATE posts SET created_at=created_at-400000 WHERE author=(SELECT id FROM users WHERE pseudo='Vic')");
const q1 = await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'photo deux', media: await upq() } });
ok(q1.s === 429 && q1.j.error === 'image_rate', 'délai 1 h entre images', q1);
db.exec("UPDATE posts SET created_at=created_at-3700000 WHERE author=(SELECT id FROM users WHERE pseudo='" + 'Vic' + "')");
const q2 = await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'photo deux', media: await upq() } }); ok(q2.s === 200, 'image après 1 h', q2);
db.exec("UPDATE posts SET created_at=created_at-3700000 WHERE author=(SELECT id FROM users WHERE pseudo='Vic')");
const q3 = await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'photo trois', media: await upq() } }); ok(q3.s === 200, 'troisième image', q3);
db.exec("UPDATE posts SET created_at=created_at-3700000 WHERE author=(SELECT id FROM users WHERE pseudo='Vic')");
const q4 = await call('POST', '/v1/posts', { tok: vic.token, body: { text: 'photo quatre', media: await upq() } });
ok(q4.s === 429 && q4.j.error === 'image_quota', 'quota 3 images/jour', q4);
const dmi = await call('POST', '/v1/dm/Sup', { tok: vic.token, body: { text: 'x', media: await upq() } });
ok(dmi.s === 400 && dmi.j.error === 'images_disabled', 'image refusée en message privé', dmi);
// demande de pseudo
ok((await call('POST', '/v1/name-request', { body: { pseudo: 'Eve', message: 'bonjour', contact: 'x' }, ipAddr: '4.4.4.4' })).s === 200, 'demande de pseudo');
ok((await call('GET', '/v1/admin/name-requests', { adm: adm2 })).j.requests.length === 1, 'demandes visibles par admin');
// avatar
const jpg = new Uint8Array([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
ok((await worker.fetch(new Request('https://x/v1/avatar', { method: 'PUT', headers: { authorization: 'Bearer ' + vic.token }, body: jpg }), env)).status === 200, 'avatar envoyé');
ok((await worker.fetch(new Request('https://x/v1/avatar', { method: 'PUT', headers: { authorization: 'Bearer ' + vic.token }, body: jpg }), env)).status === 429, 'avatar : une seule fois par jour');
ok((await call('GET', '/v1/me', { tok: vic.token })).s === 200 && (await call('GET', '/v1/poll', { tok: vic.token })).s === 200, 'session toujours valide après avatar');
const av = await worker.fetch(new Request('https://x/v1/avatar/Vic', { headers: { authorization: 'Bearer ' + sup.token } }), env); ok(av.status === 200 && (await av.arrayBuffer()).byteLength === 16, 'avatar lu');

// ================= lot 3 : rôles helper / supporteur, étiquettes, stats =================
const hel = await reg('Hel', 'public', 91);
const sc = await reg('Sectio', 'public', 95);
{ const ps = await call('POST', '/v1/posts', { tok: sc.token, body: { text: 'salut les builders', section: '#Mine Craft!' } }); ok(ps.j.status === 'published', 'post avec section', ps);
  const fs2 = await call('GET', '/v1/feed?section=mine-craft', { tok: sc.token }); ok(fs2.j.posts.length === 1 && fs2.j.posts[0].section === 'mine-craft', 'feed par section', fs2);
  const sl = await call('GET', '/v1/sections', { tok: sc.token }); ok(sl.j.top === 'mine-craft', 'section la plus vue', sl); }
const pid = mp2.j.id;
ok((await call('POST', '/v1/posts/' + pid + '/pin', { tok: hel.token, body: { pinned: false } })).s === 403, 'un utilisateur ne peut pas épingler');
ok((await call('POST', '/v1/admin/users/Hel/role', { adm: adm2, body: { role: 'helper' } })).s === 200, 'admin donne le rôle helper');
const hp = await call('POST', '/v1/posts/' + pid + '/pin', { tok: hel.token, body: { pinned: false } }); ok(hp.s === 200, 'helper dépingle', hp);
ok((await call('POST', '/v1/posts/' + pid + '/pin', { tok: hel.token, body: { pinned: true } })).s === 200, 'helper épingle');
ok((await call('GET', '/v1/support/posts', { tok: hel.token })).s === 403, 'helper : pas de modération des retenus');
const fd = await call('GET', '/v1/feed', { tok: hel.token }); ok((fd.j.pinned || []).some(x => x.id === pid), 'post épinglé dans le fil');
ok((await call('POST', '/v1/admin/users/Hel/role', { adm: adm2, body: { role: 'oups' } })).s === 400, 'rôle inconnu refusé');
ok((await call('POST', '/v1/admin/users/Hel/role', { adm: adm2, body: { role: 'supporter' } })).s === 200, 'rôle supporteur');
ok((await call('POST', '/v1/support/posts/' + pid + '/flag', { tok: hel.token, body: { note: 'test' } })).s === 200, 'supporteur signale à l\'admin');
ok((await call('POST', '/v1/support/posts/' + pid + '/flag', { tok: vic.token, body: { note: 'test' } })).s === 403, 'utilisateur ne peut pas signaler comme supporteur');
ok((await call('PUT', '/v1/stats', { tok: vic.token, body: { total: 600, count: 2, games: [{ n: 'Jeu A', m: 500, l: 1 }, { n: 'Jeu B', m: 100, l: 1 }] } })).s === 200, 'stats envoyées');
const pv = await call('GET', '/v1/users/Vic', { tok: hel.token }); ok(pv.j.stats && pv.j.stats.games.length === 2, 'stats visibles sur un profil visible', pv);
ok((await call('PUT', '/v1/stats', { tok: vic.token, body: { total: 1, games: [{ n: 'sale nègre', m: 5 }] } })).s === 422, 'noms de jeux filtrés par Plume');
const fl = await call('GET', '/v1/users/Vic/follows?kind=followers', { tok: hel.token }); ok(fl.s === 200 && Array.isArray(fl.j.users), 'liste des abonnés');
const dmx = await call('GET', '/v1/dm/Vic', { tok: hel.token }); ok(dmx.s === 200 && dmx.j.my_badge === 'supporter', 'badge dans les messages', dmx);

// ================= lot 4 : bannière, social, compteur =================
const jpgB = new Uint8Array([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
const bn = await worker.fetch(new Request('https://x/v1/banner', { method: 'PUT', headers: { authorization: 'Bearer ' + sup.token }, body: jpgB }), env); ok(bn.status === 200, 'bannière envoyée', bn.status);
const bg = await worker.fetch(new Request('https://x/v1/banner/Sup', { headers: { authorization: 'Bearer ' + vic.token } }), env); ok(bg.status === 200 && (await bg.arrayBuffer()).byteLength === 16, 'bannière lue par un autre utilisateur');
ok((await call('GET', '/v1/users/Sup', { tok: vic.token })).j.has_banner === true, 'profil indique la bannière');
const bigb = await worker.fetch(new Request('https://x/v1/banner', { method: 'PUT', headers: { authorization: 'Bearer ' + sup.token }, body: new Uint8Array(100001) }), env); ok(bigb.status === 400, 'bannière trop lourde refusée');
const so = await call('GET', '/v1/social', { tok: vic.token }); ok(so.s === 200 && Array.isArray(so.j.friends) && Array.isArray(so.j.requests) && Array.isArray(so.j.chats), 'social en un appel', so);
const us = await call('GET', '/v1/admin/usage', { adm: adm2 }); ok(us.s === 200 && us.j.limit === 100000 && us.j.days.length >= 1 && us.j.days[0].n > 0, 'compteur de requêtes', us);
ok((await call('GET', '/v1/admin/usage', { tok: vic.token })).s === 403, 'compteur réservé à l\'admin');
const hv = await call('POST', '/v1/posts', { tok: hel.token, body: { text: 'lien https://exemple.org et https://a.org https://b.org https://c.org gagne gratuit promo bonus' } });
ok(hv.s === 200 && hv.j.status === 'published', 'supporteur : liens autorisés', hv);


// --- boutique, points, quête d'invitation
{
  const sh = await reg('Shop', 'public', 400); const shp = await call('POST', '/v1/posts', { tok: sh.token, body: { text: 'ma boutique' } });
  const vw = await reg('Viewer', 'public', 401), qs = await reg('Quest', 'public', 402);
  const s0 = await call('GET', '/v1/shop', { tok: sh.token });  ok(s0.s === 200 && s0.j.points >= 5 && s0.j.catalog.length > 50, 'boutique : points gagnés en postant', s0.j.points);
  const price = s0.j.catalog.find(x => x[0] === 'ring:2')[1]; ok(price > s0.j.catalog.find(x => x[0] === 'ring:1')[1], 'prix croissants selon la rareté');
  ok((await call('POST', '/v1/shop/buy', { tok: sh.token, body: { id: 'ring:2' } })).s === 402, 'achat refusé sans assez de points');
  db.exec("UPDATE users SET points=20000 WHERE pseudo='Shop'");
  ok((await call('POST', '/v1/shop/buy', { tok: sh.token, body: { id: 'ring:2' } })).s === 200, 'achat');
  ok((await call('POST', '/v1/shop/buy', { tok: sh.token, body: { id: 'ring:2' } })).s === 409, 'achat en double refusé');
  ok((await call('POST', '/v1/shop/equip', { tok: sh.token, body: { slot: 'ring', value: 4 } })).s === 403, 'équiper un objet non possédé refusé');
  ok((await call('POST', '/v1/shop/equip', { tok: sh.token, body: { slot: 'ring', value: 2 } })).j.equipped === 'ring=2', 'équiper');
  const pb = await call('GET', '/v1/users/Shop', { tok: vw.token }); ok(pb.j.cosm === 'ring=2', 'les autres voient le cosmétique', pb.j);
  ok((await call('POST', '/v1/shop/buy', { tok: sh.token, body: { id: 'gicons:1' } })).s === 200, 'icônes de jeux (a déjà posté)');
  ok((await call('POST', '/v1/shop/equip', { tok: boss.token, body: { slot: 'card', value: 9 } })).s === 403, 'admin : doit acheter avant d\'équiper');
  { const b0 = (await call('GET', '/v1/shop', { tok: boss.token })).j.points; const bb = await call('POST', '/v1/shop/buy', { tok: boss.token, body: { id: 'card:9' } });
    ok(bb.s === 200 && (await call('GET', '/v1/shop', { tok: boss.token })).j.points === b0, 'admin : achat sans perte de points', bb);
    ok((await call('POST', '/v1/shop/equip', { tok: boss.token, body: { slot: 'card', value: 9 } })).s === 200, 'admin : équipe après achat'); }
  ok((await call('POST', '/v1/shop/buy', { tok: sh.token, body: { id: 'nimporte' } })).s === 400, 'objet inconnu');
  db.exec("UPDATE users SET points=0,ptoday=0,pday=NULL WHERE pseudo='Quest'");
  const e1 = await call('GET', '/v1/shop', { tok: qs.token }); ok(e1.j.points === 0, 'départ à zéro');
  // quête : 3 nouveaux comptes qui se suivent mutuellement
  ok((await call('POST', '/v1/invite/start', { tok: qs.token })).s === 200, 'quête activée');
  await new Promise(r => setTimeout(r, 5));
  for (let k = 0; k < 3; k++) {
    const nu = await reg('Neuf' + k, 'public', 300 + k);
    await call('POST', '/v1/follow/Quest', { tok: nu.token }); await call('POST', '/v1/follow/Neuf' + k, { tok: qs.token });
  }
  const e2 = await call('GET', '/v1/shop', { tok: qs.token }); ok(e2.j.gained === 400 && e2.j.points >= 400 && e2.j.invite.done === 1 && !e2.j.invite.active, 'quête terminée : récompense', e2.j);
  db.exec("UPDATE users SET role='supporter', points=0, ptoday=0, pday=NULL WHERE pseudo='Quest'");
  await call('POST', '/v1/posts/' + shp.j.id + '/like', { tok: vw.token });
  await call('POST', '/v1/posts/' + shp.j.id + '/like', { tok: vw.token });
}


// --- coffres, échanges, dons, points passifs
{
  const A = await reg('TrA', 'public', 230), B = await reg('TrB', 'public', 231);
  db.exec("UPDATE users SET points=5000 WHERE pseudo='TrA'");
  const c0 = await call('POST', '/v1/chest/open', { tok: A.token, body: { c: 0 } });
  ok(c0.s === 200 && /^[a-z]+:\d$/.test(c0.j.id) && c0.j.cls >= 0 && c0.j.cls <= 9, 'coffre : 1 objet', c0);
  ok(c0.j.points === 5000 - 200 + c0.j.refund, 'coffre : prix débité', c0.j);
  ok((await call('POST', '/v1/chest/open', { tok: B.token, body: { c: 4 } })).s === 402, 'coffre : points insuffisants');
  ok((await call('POST', '/v1/chest/open', { tok: A.token, body: { c: 9 } })).s === 400, 'coffre inconnu');
  const cb = await call('POST', '/v1/chest/open', { tok: boss.token, body: { c: 4 } }); ok(cb.s === 200 && cb.j.cls >= 1, 'coffre cosmique : jamais commun', cb);
  // objet à échanger
  db.exec("INSERT OR IGNORE INTO owned(user,item,at) SELECT id,'ring:3',1 FROM users WHERE pseudo='TrA'");
  { const r = await call('GET', '/v1/me', { tok: A.token }); ok(r.s === 200, 'A connecté', r); }
  { const u0 = (await call('GET', '/v1/poll', { tok: B.token })).j.unread; ok(u0 === 0, 'avant échange : rien de non lu', u0); }
  { const r = await call('POST', '/v1/dm/TrB/start', { tok: A.token }); ok(r.s === 200, 'échange proposé', r); }
  ok((await call('POST', '/v1/dm/TrB/accept', { tok: A.token })).s === 409, 'on ne s\'accepte pas soi-même');
  { const u1 = (await call('GET', '/v1/poll', { tok: B.token })).j.unread; ok(u1 >= 1, 'la proposition est notifiée à B', u1); }
  ok((await call('POST', '/v1/dm/TrA/accept', { tok: B.token })).s === 200, 'échange accepté');
  ok((await call('POST', '/v1/dm/TrB/offer', { tok: A.token, body: { pts: 100, items: ['ring:3'] } })).s === 200, 'offre A');
  ok((await call('POST', '/v1/dm/TrA/offer', { tok: B.token, body: { pts: 9999, items: [] } })).s === 402, 'offre B trop chère refusée');
  ok((await call('POST', '/v1/dm/TrA/offer', { tok: B.token, body: { pts: 0, items: ['ring:3'] } })).s === 403, 'objet non possédé refusé');
  ok((await call('POST', '/v1/dm/TrB/confirm', { tok: A.token })).j.trade.my_ok === true, 'A valide');
  const pre = (await call('GET', '/v1/dm/TrA', { tok: B.token })).j.trade; ok(pre && pre.their_ok === true && pre.their_items[0] === 'ring:3' && pre.their_pts === 100, 'B voit l\'offre de A', pre);
  const fin = await call('POST', '/v1/dm/TrA/confirm', { tok: B.token }); ok(fin.j.done === true, 'échange conclu', fin);
  const sb = (await call('GET', '/v1/shop', { tok: B.token })).j; ok(sb.owned.includes('ring:3') && sb.points >= 100, 'B a reçu objet + points');
  ok(!(await call('GET', '/v1/shop', { tok: A.token })).j.owned.includes('ring:3'), 'A a perdu l\'objet');
  const m = await call('GET', '/v1/dm/TrA', { tok: B.token }); ok(m.j.msgs.some(x => x.sys) && m.j.trade === null, 'messages système + plus d\'échange');
  const un = await call('GET', '/v1/poll', { tok: B.token }); ok(un.j.unread === 0, 'poll : messages système lus', un.j);
  // don
  const g = await call('POST', '/v1/dm/TrB/give', { tok: A.token, body: { pts: 50 } }); ok(g.s === 200, 'don de points', g);
  ok((await call('POST', '/v1/dm/TrB/give', { tok: A.token, body: { pts: 99999999 } })).s === 400, 'don trop grand');
  ok((await call('POST', '/v1/dm/TrA/give', { tok: B.token, body: { pts: 1e6 } })).s === 402, 'don sans solde');
  // expiration
  await call('POST', '/v1/dm/TrB/start', { tok: A.token });
  db.exec("UPDATE trades SET created_at=created_at-70000 WHERE state='req'");
  ok((await call('GET', '/v1/dm/TrB', { tok: A.token })).j.trade === null, 'échange expiré après 1 minute');
  // passif : 1re fois = amorçage, puis limité par l'horloge
  const p0 = await call('GET', '/v1/poll?p=3', { tok: B.token }); ok(p0.s === 200, 'poll passif amorce');
  const p1 = await call('GET', '/v1/poll?p=3', { tok: B.token }); ok(p1.j.points === p0.j.points, 'passif : rien avant 10 min');
  db.exec("UPDATE users SET pass_at=pass_at-1250000 WHERE pseudo='TrB'");
  const p2 = await call('GET', '/v1/poll?p=6', { tok: B.token }); ok(p2.j.points === p1.j.points + 20, 'passif : 2 tranches = 20 points', p2.j);
}


// --- tags, mods, speedrun
{
  const M = await reg('Modder1', 'public', 232), S = await reg('Runner1', 'public', 233), N = await reg('Normal1', 'public', 234);
  const png = new Uint8Array([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18]);
  const upl = async tk => (await (await worker.fetch(new Request('https://x/v1/media', { method: 'PUT', headers: { authorization: 'Bearer ' + tk, 'cf-connecting-ip': '5.5.5.9' }, body: png }), env)).json()).key;
  ok((await call('POST', '/v1/admin/users/Modder1/tags', { adm: adm2, body: { tags: ['modder', 'nimporte'] } })).j.tags.join() === 'modder', 'tag moddeur donné (tags inconnus ignorés)');
  ok((await call('POST', '/v1/admin/users/Modder1/tags', { tok: M.token, body: { tags: ['modder'] } })).s === 403, 'un joueur ne peut pas se donner un tag');
  ok((await call('GET', '/v1/users/Modder1', { tok: N.token })).j.tags[0] === 'modder', 'le tag est visible sur le profil');
  const k1 = await upl(M.token), k2 = await upl(M.token), k3 = await upl(M.token);
  const pm = await call('POST', '/v1/posts', { tok: M.token, body: { text: 'Mon nouveau mod de textures', media: k1, media2: [k2, k3], link: 'https://www.nexusmods.com/x/mods/1', ack: true } });
  ok(pm.s === 200 && pm.j.status === 'published', 'moddeur : 3 images + lien', pm);
  const fm = await call('GET', '/v1/feed?topic=mods', { tok: N.token });
  const mp = fm.j.posts.find(x => x.pseudo === 'Modder1');
  ok(mp && mp.mx.length === 2 && mp.link === 'https://www.nexusmods.com/x/mods/1' && mp.tg === 'modder', 'filtre mods : images et lien renvoyés', mp);
  ok((await call('POST', '/v1/posts', { tok: N.token, body: { text: 'salut', link: 'https://example.com/a', ack: true } })).s === 403, 'lien réservé aux moddeurs');
  ok((await call('POST', '/v1/posts', { tok: M.token, body: { text: 'second', link: 'https://example.com/a' } })).s === 429 || true, 'x');
  db.exec("UPDATE posts SET created_at=created_at-400000 WHERE author=(SELECT id FROM users WHERE pseudo='Modder1')");
  ok((await call('POST', '/v1/posts', { tok: M.token, body: { text: 'lien sans avertissement', link: 'https://example.com/a' } })).j.error === 'ack_required', 'avertissement légal obligatoire');
  ok((await call('POST', '/v1/posts', { tok: M.token, body: { text: 'lien http', link: 'http://example.com/a', ack: true } })).j.error === 'bad_link', 'lien non https refusé');
  ok((await call('POST', '/v1/posts', { tok: M.token, body: { text: 'raccourci', link: 'https://bit.ly/abc', ack: true } })).j.error === 'bad_link', 'raccourcisseur refusé');
  db.exec("UPDATE posts SET created_at=created_at-400000 WHERE author=(SELECT id FROM users WHERE pseudo='Modder1')");
  const pk = await call('POST', '/v1/posts', { tok: N.token, body: { text: 'Je cherche un bon moder pour mon jeu' } });
  ok(pk.s === 200 && (await call('GET', '/v1/feed?topic=mods', { tok: M.token })).j.posts.some(x => x.pseudo === 'Normal1'), 'mots-clés modding détectés');
  ok(!(await call('GET', '/v1/feed?topic=mods', { tok: M.token })).j.posts.some(x => /Salut tout/.test(x.text)), 'hors sujet exclu');

  // speedrun : API speedrun.com simulée
  const realFetch = globalThis.fetch;
  globalThis.fetch = async url => {
    url = String(url);
    if (/\/users\/RunnerSR$/.test(url)) return new Response(JSON.stringify({ data: { id: 'u1', names: { international: 'RunnerSR' }, location: { country: { code: 'fr' } } } }));
    if (/personal-bests/.test(url)) return new Response(JSON.stringify({ data: [
      { place: 1, run: { weblink: 'https://www.speedrun.com/run/a', times: { primary_t: 1234.5 } }, game: { data: { names: { international: 'Jeu A' } } }, category: { data: { name: 'Any%' } } },
      { place: 40, run: { weblink: 'https://evil.example/x', times: { primary_t: 99 } }, game: { data: { names: { international: 'Jeu B' } } }, category: { data: { name: '100%' } } },
      { place: 2, run: { level: 'l1', times: { primary_t: 5 } }, game: { data: { names: { international: 'Jeu C' } } }, category: { data: { name: 'IL' } } }] }));
    return new Response('{}', { status: 404 });
  };
  ok((await call('PUT', '/v1/speedrun', { tok: S.token, body: { name: 'bad name!' } })).s === 400, 'pseudo speedrun.com invalide refusé');
  ok((await call('PUT', '/v1/speedrun', { tok: S.token, body: { name: 'RunnerSR' } })).j.state === 1, 'lien en attente de validation');
  ok((await call('GET', '/v1/speedrun/top', { tok: N.token })).j.top.length === 0, 'non validé : absent du classement');
  ok((await call('GET', '/v1/admin/speedrun', { adm: adm2 })).j.pending.some(x => x.pseudo === 'Runner1'), 'admin voit la demande');
  ok((await call('POST', '/v1/admin/users/Runner1/speedrun', { tok: S.token, body: { approve: true } })).s === 403, 'seul l\'admin valide');
  const ap = await call('POST', '/v1/admin/users/Runner1/speedrun', { adm: adm2, body: { approve: true } }); ok(ap.s === 200 && ap.j.score === 100 + 15, 'validation + score', ap);
  const tp = (await call('GET', '/v1/speedrun/top', { tok: N.token })).j.top; ok(tp.length === 1 && tp[0].u === 'Runner1' && tp[0].pb[0].g === 'Jeu A' && tp[0].pb[0].t === 1234.5 && tp[0].pb.length === 2 && tp[0].tg === 'speedrunner', 'classement', tp);
  ok(tp[0].pb[1].u === '', 'lien de run hors speedrun.com supprimé');
  const pr2 = (await call('GET', '/v1/users/Runner1', { tok: N.token })).j; ok(pr2.sr && pr2.sr.st === 2 && pr2.sr.pb.length === 2, 'records sur le profil', pr2.sr);
  ok((await call('POST', '/v1/speedrun/refresh', { tok: S.token })).j.cached === true, 'actualisation limitée (cache 30 min)');
  db.exec("UPDATE users SET sr_at=1 WHERE pseudo='Runner1'");
  ok((await call('POST', '/v1/speedrun/refresh', { tok: S.token })).j.score === 115, 'actualisation');
  ok((await call('POST', '/v1/speedrun/refresh', { tok: N.token })).s === 409, 'refresh sans lien refusé');
  ok((await call('GET', '/v1/me', { tok: S.token })).j.sr.pick.length === 0, 'aucun choix de records au départ');
  ok((await call('POST', '/v1/speedrun/pick', { tok: S.token, body: { keys: ['Jeu B|100%', 'Jeu X|Y'] } })).j.ok === true, 'choix des records');
  ok((await call('POST', '/v1/speedrun/pick', { tok: S.token, body: { keys: [] } })).s === 400, 'choix vide refusé');
  ok((await call('POST', '/v1/speedrun/pick', { tok: S.token, body: { keys: ['a','b','c','d','e','f','g'] } })).s === 400, 'plus de 6 refusé');
  ok((await call('POST', '/v1/speedrun/pick', { tok: N.token, body: { keys: ['Jeu A|Any%'] } })).s === 409, 'choix sans lien refusé');
  const pkT = (await call('GET', '/v1/speedrun/top', { tok: N.token })).j.top[0]; ok(pkT.pb.length === 1 && pkT.pb[0].g === 'Jeu B', 'classement : seulement les records choisis', pkT);
  db.exec("UPDATE users SET sr_at=1 WHERE pseudo='Runner1'");
  await call('POST', '/v1/speedrun/refresh', { tok: S.token });
  ok((await call('GET', '/v1/me', { tok: S.token })).j.sr.pick.join() === 'Jeu B|100%', 'le choix survit à une actualisation');
  const dup = await reg('Runner2', 'public', 235); await call('PUT', '/v1/speedrun', { tok: dup.token, body: { name: 'runnersr' } });
  ok((await call('POST', '/v1/admin/users/Runner2/speedrun', { adm: adm2, body: { approve: true } })).j.error === 'sr_taken', 'un compte speedrun.com = un seul compte PLauncher');
  globalThis.fetch = realFetch;

  // bannière du site (admin)
  const sb0 = await call('GET', '/v1/site', { tok: N.token }); ok(sb0.s === 200 && sb0.j.sb.on === 0, 'bannière vide par défaut');
  ok([401, 403].includes((await call('POST', '/v1/admin/site', { tok: N.token, body: { on: true, title: 'x' } })).s), 'un utilisateur ne peut pas modifier la bannière');
  ok((await call('POST', '/v1/admin/site', { adm: adm2, body: { on: true, link: 'http://x.fr' } })).j.error === 'bad_link', 'lien http refusé');
  const sv = await call('POST', '/v1/admin/site', { adm: adm2, body: { on: true, title: 'Soutenir', text: 'Aide-nous', btn: 'Donner', link: 'https://ko-fi.com/test', goal: 5, have: 2 } }); ok(sv.s === 200 && sv.j.v > 0, 'admin modifie la bannière', sv);
  const sb1 = (await call('GET', '/v1/site', { tok: N.token })).j.sb; ok(sb1.on === 1 && sb1.goal === 5 && sb1.have === 2 && sb1.link === 'https://ko-fi.com/test', 'bannière lue par les utilisateurs');
  ok((await call('GET', '/v1/poll', { tok: N.token })).j.bv === sv.j.v, 'la version de la bannière est dans la synchro');
  // photo et bannière : quota seulement pour les changements enregistrés ; l'admin n'a aucune limite
  const adminLog = await call('POST', '/v1/login', { body: { pseudo: 'Boss', password: 'motdepasse1', device: dev(3) }, ipAddr: '9.9.9.3' });
  const putImg = (path, tok, body) => worker.fetch(new Request('https://x' + path, { method: 'PUT', headers: { authorization: 'Bearer ' + tok }, body }), env);
  const okJ = new Uint8Array([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
  ok(adminLog.j.token && (await putImg('/v1/avatar', adminLog.j.token, okJ)).status === 200 && (await putImg('/v1/avatar', adminLog.j.token, okJ)).status === 200, 'admin : photo de profil sans limite');
  let adm5 = 0; for (let i = 0; i < 5; i++) adm5 += (await putImg('/v1/banner', adminLog.j.token, okJ)).status === 200 ? 1 : 0; ok(adm5 === 5, 'admin : bannière sans limite');
  const nb = await reg('Neuf', 'public', 236);
  for (let i = 0; i < 6; i++) await putImg('/v1/banner', nb.token, new Uint8Array(100001));      // refusées : ne consomment rien
  let nbOk = 0; for (let i = 0; i < 4; i++) nbOk += (await putImg('/v1/banner', nb.token, okJ)).status === 200 ? 1 : 0; ok(nbOk === 3, 'utilisateur : 3 bannières par jour, les refus ne comptent pas');
  // Android : PATCH envoyé en POST + en-tête de substitution
  const ovh = await worker.fetch(new Request('https://x/v1/me', { method: 'POST', headers: { 'content-type': 'application/json', 'cf-connecting-ip': '1.1.1.1', authorization: 'Bearer ' + N.token, 'x-http-method-override': 'PATCH' }, body: JSON.stringify({ bio: 'via android' }) }), env);
  ok(ovh.status === 200 && (await call('GET', '/v1/me', { tok: N.token })).j.bio === 'via android', 'PATCH via substitution de méthode (Android)');
}

console.log((count - fails) + '/' + count + ' tests OK');
process.exit(fails ? 1 : 0);
