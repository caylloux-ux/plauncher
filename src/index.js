// PLauncher Online - API Cloudflare Worker + D1.
// Toute autorisation (compte, privé/public, admin, ban) est décidée ICI, jamais par le client.
import { json, err, token, sha256hex, hashPassword, setIter, safeEq, pseudoOk, pseudoKey, totpCheck } from './util.js';
import { assess } from './plume.js';
import { shop, award, parseCosm } from './shop.js';
import { trade, tradeState } from './trade.js';
import { speedrun, fetchSr, saveSr, srOf, srNameOk, srPick } from './speedrun.js';

const PROTO = 2, MIN_PROTO = 1;
const DAY = 86400000, USER_TTL = 30 * DAY, ADMIN_TTL = 8 * 3600000;
const POST_GAP = 5 * 60000, MAX_TEXT = 2000, MAX_IMG = 400 * 1024, MAX_IMG_DAY = 3, IMG_GAP = 3600000;

const now = () => Date.now();
const ip = req => req.headers.get('cf-connecting-ip') || 'x';

async function rate(env, key, limit, windowMs) {
  const t = now();
  const r = await env.DB.prepare('SELECT n, win_start FROM rate WHERE k=?').bind(key).first();
  if (!r || t - r.win_start > windowMs) { await env.DB.prepare('INSERT OR REPLACE INTO rate(k,n,win_start) VALUES(?,?,?)').bind(key, 1, t).run(); return true; }
  if (r.n >= limit) return false;
  await env.DB.prepare('UPDATE rate SET n=n+1 WHERE k=?').bind(key).run();
  return true;
}
async function rateLeft(env, key, limit, windowMs) {         // lecture seule : ne consomme rien
  const r = await env.DB.prepare('SELECT n, win_start FROM rate WHERE k=?').bind(key).first();
  return !r || now() - r.win_start > windowMs || r.n < limit;
}
async function body(req) { try { return await req.json(); } catch { return {}; } }
const adminMap = env => { try { const o = JSON.parse(env.ADMIN_USERS || '{}'); const m = {}; for (const k in o) m[pseudoKey(k)] = o[k]; return m; } catch { return {}; } };

const isAdminName = (env, pseudo) => pseudoKey(pseudo || '') in adminMap(env);
const TAGS = ['modder', 'speedrunner'];
const tagsOf = u => String((u && u.tags) || '').split(',').filter(x => TAGS.includes(x));
const MOD_RE = /(^|[^a-z0-9])(mods?|modd?(?:er|eur)s?|modding|moding|modded|modpacks?|romhacks?|rom hacks?|texture packs?|retextures?|reshade|shader packs?|total conversion|nexus ?mods?|workshop)([^a-z0-9]|$)/i;
const SHORT = new Set(['bit.ly', 'tinyurl.com', 't.co', 'goo.gl', 'is.gd', 'cutt.ly', 'rb.gy', 'adf.ly', 'ow.ly', 'shorturl.at', 'tiny.cc']);
function cleanLink(x) {
  x = String(x || '').trim(); if (!x) return '';
  if (x.length > 300 || !/^https:\/\/[^\s<>"]+$/i.test(x)) return null;
  let u; try { u = new URL(x); } catch { return null; }
  const h = u.hostname.toLowerCase();
  if (!h.includes('.') || /^[\d.]+$/.test(h) || SHORT.has(h) || u.username || u.password) return null;
  return u.href;
}
const badgeOf = (env, u) => (u && isAdminName(env, u.pseudo)) ? 'admin' : (u && (u.role === 'supporter' || u.role === 'helper') ? u.role : null);
async function auth(req, env, kind = 'user') {
  const h = req.headers.get(kind === 'admin' ? 'x-admin-token' : 'authorization') || '';
  const tk = kind === 'admin' ? h : h.replace(/^Bearer /i, '');
  if (!tk) return null;
  const row = await env.DB.prepare('SELECT s.user_id, s.expires_at, u.id, u.pseudo, u.pseudo_key, u.privacy, u.bio, u.show_online, u.status, u.created_at, u.last_seen, u.role, u.extra_accounts, u.cosm, u.tags, u.sr_name, u.sr_state, u.pass_hash, u.pass_salt, substr(u.avatar,1,1) AS avatar, substr(u.banner,1,1) AS banner FROM sessions s JOIN users u ON u.id=s.user_id WHERE s.token_hash=? AND s.kind=?').bind(await sha256hex(tk), kind).first();
  if (!row || row.expires_at < now() || row.status !== 'active') return null;
  if (kind === 'admin' && !(pseudoKey(row.pseudo) in adminMap(env))) return null;   // liste serveur revérifiée à chaque appel
  return row;
}
async function newSession(env, userId, kind, ttl, device) {
  const tk = token(), t = now();
  await env.DB.prepare('INSERT INTO sessions(token_hash,user_id,kind,device,created_at,expires_at) VALUES(?,?,?,?,?,?)').bind(await sha256hex(tk), userId, kind, (device || '').slice(0, 60), t, t + ttl).run();
  return tk;
}
async function audit(env, admin, action, target, detail) {
  await env.DB.prepare('INSERT INTO audit(admin,action,target,detail,at) VALUES(?,?,?,?,?)').bind(admin.pseudo, action, target || null, detail ? String(detail).slice(0, 500) : null, now()).run();
}
// Un appareil = un compte. Limite = max sur les comptes liés (supporter 3, sinon 1) + extra_accounts accordés par l'admin.
const accLimit = u => (u.role === 'supporter' ? 3 : 1) + (u.extra_accounts || 0);
const devOk = d => typeof d === 'string' && /^[0-9a-f]{32,64}$/.test(d);
async function deviceAllowed(env, device, user) {
  if (user && isAdminName(env, user.pseudo)) return true;                 // l'administrateur n'a pas de limite de comptes
  const rows = (await env.DB.prepare("SELECT u.id,u.pseudo,u.role,u.extra_accounts FROM device_accounts d JOIN users u ON u.id=d.user_id WHERE d.device=? AND u.status='active'").bind(device).all()).results;
  if (user && rows.some(r => r.id === user.id)) return true;
  if (rows.some(r => isAdminName(env, r.pseudo))) return true;
  let lim = user ? accLimit(user) : 1;
  for (const r of rows) lim = Math.max(lim, accLimit(r));
  return rows.length < lim;
}
async function linkDevice(env, device, userId) { await env.DB.prepare('INSERT OR IGNORE INTO device_accounts(device,user_id,first_at) VALUES(?,?,?)').bind(device, userId, now()).run(); }
async function userByPseudo(env, p) { return env.DB.prepare('SELECT * FROM users WHERE pseudo_key=?').bind(pseudoKey(p || '')).first(); }
async function blocked(env, a, b) { return !!(await env.DB.prepare('SELECT 1 x FROM blocks WHERE (blocker=? AND blocked=?) OR (blocker=? AND blocked=?)').bind(a, b, b, a).first()); }
async function relation(env, me, other) {
  if (me === other) return 'self';
  const f = await env.DB.prepare('SELECT status FROM follows WHERE follower=? AND followee=?').bind(me, other).first();
  return f ? (f.status === 'accepted' ? 'following' : 'pending') : 'none';
}
async function canSeePosts(env, me, author) {
  if (me && me.id === author.id) return true;
  if (author.privacy === 'public') return !(me && await blocked(env, me.id, author.id));
  return !!me && !(await blocked(env, me.id, author.id)) && (await relation(env, me.id, author.id)) === 'following';
}

// bannissement : compte vidé, sessions révoquées, pseudo réservé, trace minimale conservée
async function banUser(env, admin, u, reason, hidePosts) {
  const t = now();
  await env.DB.batch([
    env.DB.prepare("UPDATE users SET status='banned', pass_hash=NULL, pass_salt=NULL, recovery_hash=NULL, bio='', avatar=NULL WHERE id=?").bind(u.id),
    env.DB.prepare('DELETE FROM sessions WHERE user_id=?').bind(u.id),
    env.DB.prepare('INSERT OR REPLACE INTO reserved_names(pseudo_key,reason,since,released_at) VALUES(?,?,?,NULL)').bind(u.pseudo_key, 'ban', t),
    env.DB.prepare('INSERT INTO sanctions(pseudo_key,kind,reason,by_admin,at) VALUES(?,?,?,?,?)').bind(u.pseudo_key, 'ban', String(reason || '').slice(0, 300), admin.pseudo, t),
    env.DB.prepare('DELETE FROM follows WHERE follower=? OR followee=?').bind(u.id, u.id),
    ...(hidePosts ? [env.DB.prepare("UPDATE posts SET status='deleted' WHERE author=?").bind(u.id)] : []),
  ]);
  // TODO étape WebSocket : fermer les connexions du Durable Object pour cet utilisateur.
}

// compteur approximatif de requêtes du jour (écrit en base seulement toutes les 25 requêtes : économise les écritures)
let reqPend = 0, reqFlushAt = 0;
async function countReq(env) {
  reqPend++;
  const t = Date.now();
  if (reqPend < 25 && t - reqFlushAt < 120000) return;
  const n = reqPend; reqPend = 0; reqFlushAt = t;
  try { await env.DB.prepare('INSERT INTO rate(k,n,win_start) VALUES(?,?,?) ON CONFLICT(k) DO UPDATE SET n=n+excluded.n').bind('req:' + new Date(t).toISOString().slice(0, 10), n, t).run(); } catch { /* sans gravité */ }
}

const hits = new Map();
function memRate(key, max, win) {
  const t = Date.now(); let h = hits.get(key);
  if (!h || t - h.s > win) { if (hits.size > 5000) hits.clear(); h = { s: t, n: 0 }; hits.set(key, h); }
  return ++h.n <= max;
}

export default {
  async fetch(req, env, ctx) {
    setIter(env.PBKDF2_ITER);
    if (ctx && ctx.waitUntil) ctx.waitUntil(countReq(env)); else await countReq(env);
    const ov = String(req.headers.get('x-http-method-override') || '').toUpperCase();
    if (req.method === 'POST' && ov === 'PATCH') req = new Request(req, { method: 'PATCH' });          // Android ne sait pas envoyer PATCH directement
    const url = new URL(req.url), p = url.pathname, m = req.method;
    if (Number(req.headers.get('content-length') || 0) > 1500000) return err(413, 'too_large');
    if (!memRate((req.headers.get('authorization') || ip(req)).slice(-24), 90, 10000)) return err(429, 'slow_down');   // frein anti-rafale, en mémoire (aucune écriture en base)
    try {
      if (p === '/' || p === '/legacy') return legacy(req, env, url);
      if (!p.startsWith('/v1/')) return err(404, 'not_found');
      const proto = Number(req.headers.get('x-pl-proto') || 0);
      if (proto && proto < MIN_PROTO) return err(426, 'client_too_old');
      const seg = p.slice(4).split('/').filter(Boolean);
      const r = await route(req, env, url, m, seg);
      return r || err(404, 'not_found');
    } catch (e) {
      return err(500, 'server_error');
    }
  },
  async scheduled(_e, env) { await cleanup(env); },
};

// ---------------------------------------------------------------------------------
async function route(req, env, url, m, seg) {
  const [a, b, c] = seg;
  if (a === 'info' && m === 'GET') return json({ proto: PROTO, min_proto: MIN_PROTO, features: ['accounts', 'posts', 'follows', 'moderation'], limits: { post_gap_s: POST_GAP / 1000, text: MAX_TEXT, media_kb: 400, img_per_day: 3, img_gap_min: 60, media_ttl_h: 24 } });

  if (a === 'register' && m === 'POST') return register(req, env);
  if (a === 'login' && m === 'POST') return login(req, env);
  if (a === 'recover' && m === 'POST') return recover(req, env);
  if (a === 'name-request' && m === 'POST') {
    if (!(await rate(env, 'nr:' + ip(req), 3, 86400000))) return err(429, 'rate');
    const d = await body(req); if (!pseudoOk(d.pseudo)) return err(400, 'bad_pseudo');
    await env.DB.prepare('INSERT INTO name_requests(pseudo_key,pseudo,message,contact,created_at) VALUES(?,?,?,?,?)').bind(pseudoKey(d.pseudo), d.pseudo, String(d.message || '').slice(0, 500), String(d.contact || '').slice(0, 100), now()).run();
    return json({ ok: true });
  }
  if (a === 'admin') return admin(req, env, url, m, b, c, seg[3]);

  const me = await auth(req, env);
  if (!me) return err(401, 'unauthorized');
  await touch(env, me);

  if (a === 'logout' && m === 'POST') { await env.DB.prepare('DELETE FROM sessions WHERE token_hash=?').bind(await sha256hex((req.headers.get('authorization') || '').replace(/^Bearer /i, ''))).run(); return json({ ok: true }); }
  if (a === 'me') {
    if (m === 'GET') return json(await profile(env, me, me));
    if (m === 'PATCH') {
      const d = await body(req), sets = [], vals = [];
      if (d.privacy === 'private' || d.privacy === 'public') { sets.push('privacy=?'); vals.push(d.privacy); }
      if (typeof d.bio === 'string') { sets.push('bio=?'); vals.push(d.bio.slice(0, 200)); }
      if (d.text_color === '' || (typeof d.text_color === 'string' && /^#[0-9a-fA-F]{6}$/.test(d.text_color))) { sets.push('text_color=?'); vals.push(d.text_color || null); }
      if (typeof d.show_online === 'boolean') { sets.push('show_online=?'); vals.push(d.show_online ? 1 : 0); }
      if (typeof d.avatar === 'string' && d.avatar.length <= 200) { sets.push('avatar=?'); vals.push(d.avatar); }
      if (sets.length) await env.DB.prepare('UPDATE users SET ' + sets.join(',') + ' WHERE id=?').bind(...vals, me.id).run();
      if (d.privacy === 'public') await env.DB.prepare("UPDATE follows SET status='accepted' WHERE followee=? AND status='pending'").bind(me.id).run();
      return json({ ok: true });
    }
    if (m === 'DELETE') {    // suppression de son propre compte (mot de passe requis)
      const d = await body(req); const h = await hashPassword(String(d.password || ''), me.pass_salt, env.PEPPER);
      if (!me.pass_hash || !safeEq(h.hash, me.pass_hash)) return err(403, 'bad_password');
      await env.DB.batch([
        env.DB.prepare("UPDATE users SET status='deleted', pass_hash=NULL, pass_salt=NULL, recovery_hash=NULL, bio='', avatar=NULL, pseudo=?, pseudo_key=? WHERE id=?").bind('deleted', 'deleted#' + me.id, me.id),
        env.DB.prepare('DELETE FROM sessions WHERE user_id=?').bind(me.id),
        env.DB.prepare('DELETE FROM follows WHERE follower=? OR followee=?').bind(me.id, me.id),
        env.DB.prepare("UPDATE posts SET status='deleted' WHERE author=?").bind(me.id),
      ]);
      return json({ ok: true });
    }
  }
  if (a === 'password' && m === 'POST') {
    const d = await body(req); const h = await hashPassword(String(d.old || ''), me.pass_salt, env.PEPPER);
    if (!safeEq(h.hash, me.pass_hash)) return err(403, 'bad_password');
    if (String(d.new || '').length < 8) return err(400, 'weak_password');
    const n = await hashPassword(String(d.new), null, env.PEPPER);
    await env.DB.batch([env.DB.prepare('UPDATE users SET pass_hash=?, pass_salt=? WHERE id=?').bind(n.hash, n.salt, me.id), env.DB.prepare('DELETE FROM sessions WHERE user_id=? AND kind=?').bind(me.id, 'user')]);
    return json({ token: await newSession(env, me.id, 'user', USER_TTL) });
  }
  if (a === 'users' && b && !c && m === 'GET') {
    const u = await userByPseudo(env, decodeURIComponent(b));
    if (!u || u.status !== 'active' || await blocked(env, me.id, u.id)) return err(404, 'not_found');
    return json(await profile(env, me, u));
  }
  if (a === 'search' && m === 'GET') {
    const q = (url.searchParams.get('q') || '').slice(0, 20); if (q.length < 2) return json({ users: [] });
    const rs = await env.DB.prepare("SELECT pseudo, privacy FROM users WHERE status='active' AND pseudo_key LIKE ? LIMIT 20").bind(pseudoKey(q).replace(/[%_]/g, '') + '%').all();
    return json({ users: rs.results });
  }
  if (a === 'follow') return follow(env, me, m, b, c, req);
  if (a === 'friends' && m === 'GET') return json(await friendsData(env, me));
  if (a === 'social' && m === 'GET') {                              // amis + demandes + conversations en un seul appel
    const [fd, rq, dmr] = await Promise.all([friendsData(env, me), follow(env, me, 'GET', 'requests', undefined, req), dm(req, env, url, me, 'GET', undefined, undefined)]);
    return json(Object.assign({}, fd, { requests: (await rq.json()).requests, chats: (await dmr.json()).chats }));
  }
  if (a === 'block' && b) {
    const u = await userByPseudo(env, decodeURIComponent(b)); if (!u || u.id === me.id) return err(404, 'not_found');
    if (m === 'POST') await env.DB.batch([env.DB.prepare('INSERT OR IGNORE INTO blocks VALUES(?,?)').bind(me.id, u.id), env.DB.prepare('DELETE FROM follows WHERE (follower=? AND followee=?) OR (follower=? AND followee=?)').bind(me.id, u.id, u.id, me.id)]);
    else if (m === 'DELETE') await env.DB.prepare('DELETE FROM blocks WHERE blocker=? AND blocked=?').bind(me.id, u.id).run();
    return json({ ok: true });
  }
  if (a === 'dm') return dm(req, env, url, me, m, b, c);
  if (a === 'poll' && m === 'GET') return poll(env, me, url);
  if (a === 'media') return media(req, env, me, m, b);
  if (a === 'avatar') return avatar(req, env, me, m, b);
  if (a === 'stats' && m === 'PUT') return putStats(req, env, me);
  if (a === 'site' && m === 'GET') return siteGet(env, b);
  if (a === 'banner') return banner(req, env, me, m, b);
  if (a === 'shop') return shop(req, env, me, m, b, c, isAdminName(env, me.pseudo));
  if (a === 'speedrun') return speedrun(req, env, me, m, b, rate, p => isAdminName(env, p));
  if (a === 'chest' && b === 'open' && m === 'POST') return shop(req, env, me, m, 'chest', c, isAdminName(env, me.pseudo));
  if (a === 'invite' && b === 'start' && m === 'POST') return shop(req, env, me, m, 'invite', c, isAdminName(env, me.pseudo));
  if (a === 'users' && b && c === 'follows' && m === 'GET') {
    const u = await userByPseudo(env, decodeURIComponent(b));
    if (!u || u.status !== 'active' || !(await canSeePosts(env, me, u))) return err(404, 'not_found');
    const kind = url.searchParams.get('kind') === 'following' ? 'following' : 'followers';
    const q = kind === 'following' ? "SELECT x.pseudo FROM follows f JOIN users x ON x.id=f.followee WHERE f.follower=? AND f.status='accepted' AND x.status='active' LIMIT 100" : "SELECT x.pseudo FROM follows f JOIN users x ON x.id=f.follower WHERE f.followee=? AND f.status='accepted' AND x.status='active' LIMIT 100";
    return json({ users: (await env.DB.prepare(q).bind(u.id).all()).results.map(x => x.pseudo) });
  }
  if (a === 'support') return support(req, env, me, m, b, c, seg[3]);
  if (a === 'posts') return posts(req, env, url, me, m, b, c);
  if (a === 'feed' && m === 'GET') return feed(env, url, me);
  if (a === 'sections' && m === 'GET') {
    const day = new Date().toISOString().slice(0, 10);
    const list = (await env.DB.prepare("SELECT section name, COUNT(*) n FROM posts WHERE section IS NOT NULL AND status='published' AND created_at>? GROUP BY section ORDER BY n DESC LIMIT 300").bind(now() - 60 * DAY).all()).results;
    const top = await env.DB.prepare('SELECT section name FROM section_views WHERE day=? ORDER BY n DESC LIMIT 1').bind(day).first();
    return json({ list, top: top ? top.name : (list[0] ? list[0].name : null) });
  }
  if (a === 'report' && m === 'POST') return clientReport(req, env, me);
  return null;
}

async function touch(env, me) {
  const t = now(); if (!me.last_seen || t - me.last_seen > 60000) await env.DB.prepare('UPDATE users SET last_seen=? WHERE id=?').bind(t, me.id).run();
}

async function friendsData(env, me) {
  const mk = x => ({ pseudo: x.pseudo, online: !!x.show_online && x.last_seen > now() - 120000 });
  const [mine, theirs] = (await Promise.all([
    env.DB.prepare("SELECT u.pseudo,u.show_online,u.last_seen,u.id FROM follows f JOIN users u ON u.id=f.followee WHERE f.follower=? AND f.status='accepted' AND u.status='active'").bind(me.id).all(),
    env.DB.prepare("SELECT u.pseudo,u.show_online,u.last_seen,u.id FROM follows f JOIN users u ON u.id=f.follower WHERE f.followee=? AND f.status='accepted' AND u.status='active'").bind(me.id).all(),
  ])).map(r => r.results);
  const ids = new Set(theirs.map(x => x.id)), mids = new Set(mine.map(x => x.id));
  return { friends: mine.filter(x => ids.has(x.id)).map(mk), following: mine.filter(x => !ids.has(x.id)).map(mk), followers: theirs.filter(x => !mids.has(x.id)).map(mk) };
}
async function profile(env, me, u) {
  const rel = await relation(env, me.id, u.id);
  const [fr, fg, pc] = await Promise.all([
    env.DB.prepare("SELECT COUNT(*) n FROM follows WHERE followee=? AND status='accepted'").bind(u.id).first(),
    env.DB.prepare("SELECT COUNT(*) n FROM follows WHERE follower=? AND status='accepted'").bind(u.id).first(),
    env.DB.prepare("SELECT COUNT(*) n FROM posts WHERE author=? AND status='published'").bind(u.id).first(),
  ]);
  const seeP = await canSeePosts(env, me, u);
  let stats = null; if (seeP && u.stats) { try { stats = JSON.parse(u.stats); } catch { stats = null; } }
  let sr = null;
  if (u.sr_state > 0) {
    const r = await env.DB.prepare('SELECT sr_name,sr_state,sr_data,sr_score,sr_at FROM users WHERE id=?').bind(u.id).first();
    if (r && (r.sr_state === 2 ? seeP : u.id === me.id)) { const d = srOf(r); sr = { n: r.sr_name, st: r.sr_state, s: r.sr_score, at: r.sr_at, c: d.c || '', pb: d.pb || [], pick: srPick(d) }; }
  }
  return { tags: tagsOf(u), sr, badge: badgeOf(env, u), stats, pseudo: u.pseudo, has_avatar: !!u.avatar, has_banner: !!u.banner, cosm: u.cosm || null, text_color: u.text_color || null, role: u.role, admin: u.id === me.id && (pseudoKey(u.pseudo) in adminMap(env)), bio: u.bio, privacy: u.privacy, followers: fr.n, following: fg.n, posts: pc.n, relation: rel,
    online: !!u.show_online && u.last_seen > now() - 120000, can_see_posts: seeP, can_message: u.privacy === 'public' || rel === 'following' || rel === 'self' };
}

async function register(req, env) {
  const d = await body(req);
  if (!(await rate(env, 'reg:' + ip(req), 5, 3600000))) return err(429, 'rate');
  if (!pseudoOk(d.pseudo)) return err(400, 'bad_pseudo');
  if (typeof d.password !== 'string' || d.password.length < 8 || d.password.length > 200) return err(400, 'weak_password');
  if (!devOk(d.device)) return err(400, 'device_required');
  if (!(await deviceAllowed(env, d.device, null))) return err(403, 'account_limit');
  const key = pseudoKey(d.pseudo);
  if (await env.DB.prepare('SELECT 1 x FROM reserved_names WHERE pseudo_key=? AND released_at IS NULL').bind(key).first()) return err(409, 'pseudo_reserved');
  if (await env.DB.prepare('SELECT 1 x FROM users WHERE pseudo_key=?').bind(key).first()) return err(409, 'pseudo_taken');
  const h = await hashPassword(d.password, null, env.PEPPER);
  const rc = token().slice(0, 20), rh = await hashPassword(rc, null, env.PEPPER);
  const privacy = d.privacy === 'public' ? 'public' : 'private';       // privé par défaut
  const r = await env.DB.prepare('INSERT INTO users(pseudo,pseudo_key,pass_hash,pass_salt,recovery_hash,privacy,created_at,last_seen) VALUES(?,?,?,?,?,?,?,?)').bind(d.pseudo, key, h.hash, h.salt, rh.hash + '.' + rh.salt, privacy, now(), now()).run();
  const id = r.meta.last_row_id;
  await linkDevice(env, d.device, id);
  return json({ token: await newSession(env, id, 'user', USER_TTL, d.device), recovery_code: rc, privacy });
}

async function login(req, env) {
  const d = await body(req); const key = pseudoKey(d.pseudo || '');
  if (!(await rate(env, 'login:' + key + ':' + ip(req), 10, 600000))) return err(429, 'rate');
  const u = await env.DB.prepare('SELECT * FROM users WHERE pseudo_key=?').bind(key).first();
  if (!u) { await hashPassword('x', null, env.PEPPER); return err(401, 'bad_credentials'); }   // temps constant
  if (u.status === 'banned') return err(403, 'banned');
  if (u.status !== 'active' || !u.pass_hash) return err(401, 'bad_credentials');
  const h = await hashPassword(String(d.password || ''), u.pass_salt, env.PEPPER);
  if (!safeEq(h.hash, u.pass_hash)) return err(401, 'bad_credentials');
  if (!devOk(d.device)) return err(400, 'device_required');
  if (!(await deviceAllowed(env, d.device, u))) return err(403, 'account_limit');
  await linkDevice(env, d.device, u.id);
  return json({ token: await newSession(env, u.id, 'user', USER_TTL, d.device), pseudo: u.pseudo, privacy: u.privacy, role: u.role });
}

async function recover(req, env) {
  const d = await body(req); const key = pseudoKey(d.pseudo || '');
  if (!(await rate(env, 'rec:' + key + ':' + ip(req), 5, 3600000))) return err(429, 'rate');
  const u = await env.DB.prepare('SELECT * FROM users WHERE pseudo_key=?').bind(key).first();
  if (!u || u.status !== 'active' || !u.recovery_hash || String(d.new || '').length < 8) return err(401, 'bad_credentials');
  const [rh, rs] = u.recovery_hash.split('.');
  const h = await hashPassword(String(d.recovery_code || ''), rs, env.PEPPER);
  if (!safeEq(h.hash, rh)) return err(401, 'bad_credentials');
  const n = await hashPassword(String(d.new), null, env.PEPPER), nrc = token().slice(0, 20), nrh = await hashPassword(nrc, null, env.PEPPER);
  await env.DB.batch([env.DB.prepare('UPDATE users SET pass_hash=?,pass_salt=?,recovery_hash=? WHERE id=?').bind(n.hash, n.salt, nrh.hash + '.' + nrh.salt, u.id), env.DB.prepare('DELETE FROM sessions WHERE user_id=?').bind(u.id)]);
  return json({ token: await newSession(env, u.id, 'user', USER_TTL), recovery_code: nrc });
}

async function follow(env, me, m, b, c, req) {
  if (b === 'requests') {
    if (m === 'GET') {
      const rs = await env.DB.prepare("SELECT u.pseudo,f.at FROM follows f JOIN users u ON u.id=f.follower WHERE f.followee=? AND f.status='pending' AND u.status='active' ORDER BY f.at DESC LIMIT 100").bind(me.id).all();
      return json({ requests: rs.results });
    }
    if (m === 'POST' && c) {
      const u = await userByPseudo(env, decodeURIComponent(c)); if (!u) return err(404, 'not_found');
      const d = await body(req);
      if (d.accept) await env.DB.prepare("UPDATE follows SET status='accepted' WHERE follower=? AND followee=? AND status='pending'").bind(u.id, me.id).run();
      else await env.DB.prepare("DELETE FROM follows WHERE follower=? AND followee=? AND status='pending'").bind(u.id, me.id).run();
      return json({ ok: true });
    }
    return null;
  }
  const u = await userByPseudo(env, decodeURIComponent(b || ''));
  if (!u || u.status !== 'active' || u.id === me.id || await blocked(env, me.id, u.id)) return err(404, 'not_found');
  if (m === 'POST') {
    if (!(await rate(env, 'follow:' + me.id, 60, 3600000))) return err(429, 'rate');
    const st = u.privacy === 'public' ? 'accepted' : 'pending';
    await env.DB.prepare('INSERT OR IGNORE INTO follows(follower,followee,status,at) VALUES(?,?,?,?)').bind(me.id, u.id, st, now()).run();
    return json({ relation: await relation(env, me.id, u.id) });
  }
  if (m === 'DELETE') { await env.DB.prepare('DELETE FROM follows WHERE follower=? AND followee=?').bind(me.id, u.id).run(); return json({ relation: 'none' }); }
  return null;
}

// ---------------- publications ----------------
const EDIT_WINDOW = 3 * 3600 * 1000;
function normSection(s) {
  s = String(s || '').trim().replace(/^#+/, '').toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^a-z0-9_-]+/g, '-').replace(/^-+|-+$/g, '');
  return s.slice(0, 24);
}
async function posts(req, env, url, me, m, b, c) {
  if (!b && m === 'POST') {
    const d = await body(req), text = String(d.text || '').trim();
    if (!text || text.length > MAX_TEXT) return err(400, 'bad_text');
    // limite de 5 minutes appliquée côté serveur (les publications en attente comptent aussi)
    const last = await env.DB.prepare("SELECT created_at FROM posts WHERE author=? AND status!='deleted' ORDER BY created_at DESC LIMIT 1").bind(me.id).first();
    const isAdm = badgeOf(env, me) === 'admin';            // l'admin n'a aucune limite de délai ni de quota
    const isMod = tagsOf(me).includes('modder'), canMod = isMod || isAdm;     // moddeurs : 3 images + 1 lien par publication
    const link = cleanLink(d.link);
    if (link === null) return err(400, 'bad_link');
    if (link && !canMod) return err(403, 'modder_only');
    if (link && d.ack !== true) return err(400, 'ack_required');                // le client demande de confirmer l'avertissement légal
    if (link && assess(link, { ctx: 'post' }).risk >= 2) return err(422, 'bad_link');
    const extraKeys = [];
    if (Array.isArray(d.media2) && d.media2.length) {
      if (!canMod) return err(403, 'modder_only');
      if (!d.media) return err(400, 'bad_media');
      for (const k of d.media2.slice(0, 2)) {
        const er = await env.DB.prepare('SELECT key FROM media WHERE key=? AND owner=? AND used=0').bind(String(k), me.id).first();
        if (!er || extraKeys.includes(er.key) || er.key === String(d.media)) return err(400, 'bad_media');
        extraKeys.push(er.key);
      }
    }
    if (!isAdm && last && now() - last.created_at < POST_GAP) return err(429, 'post_rate', { retry_after: Math.ceil((POST_GAP - (now() - last.created_at)) / 1000) });
    let v = assess(text, { ctx: 'post' });
    if (badgeOf(env, me) && (badgeOf(env, me) === 'admin' || me.role === 'supporter') && v.category === 'spam') v = { category: 'aucune', risk: 0, confidence: 0, explanation: 'liens autorisés (supporteur/admin)', action: 'allow' };   // liens autorisés pour supporteur et admin
    const status = v.risk >= 2 ? 'held' : 'published';
    let sec = null;
    if (d.section) {
      sec = normSection(d.section);
      if (sec.length < 2) return err(400, 'bad_section');
      if (assess(sec.replace(/[-_]/g, ' '), { ctx: 'post' }).risk >= 2) return err(422, 'bad_section');
    }
    let mk = null;
    if (d.media) {
      const imgs = (await env.DB.prepare('SELECT created_at FROM posts WHERE author=? AND created_at>? AND (media_key IS NOT NULL OR media_expires_at IS NOT NULL OR p_expl LIKE ?) AND status!=? ORDER BY created_at DESC').bind(me.id, now() - DAY, '%[img]%', 'deleted').all()).results;
      if (!isAdm && imgs.length >= (isMod ? 6 : MAX_IMG_DAY)) return err(429, 'image_quota');
      if (!isAdm && !isMod && imgs.length && now() - imgs[0].created_at < IMG_GAP) return err(429, 'image_rate', { retry_after: Math.ceil((IMG_GAP - (now() - imgs[0].created_at)) / 1000) });
      const mr = await env.DB.prepare('SELECT * FROM media WHERE key=? AND owner=? AND used=0').bind(String(d.media), me.id).first();
      if (!mr) return err(400, 'bad_media');
      mk = mr.key; await env.DB.prepare('UPDATE media SET used=1 WHERE key=?').bind(mk).run();
      for (const k of extraKeys) await env.DB.prepare('UPDATE media SET used=1 WHERE key=?').bind(k).run();
    }
    const r = await env.DB.prepare('INSERT INTO posts(author,text,media_key,media_expires_at,created_at,status,p_cat,p_risk,p_conf,p_expl,section) VALUES(?,?,?,?,?,?,?,?,?,?,?)').bind(me.id, text, mk, mk ? now() + DAY : null, now(), status, v.category, v.risk, v.confidence, v.explanation + (mk ? ' [img]' : ''), sec).run();
    {
      const topic = (MOD_RE.test(text) || sec === 'mods' || sec === 'mod' || (canMod && (link || extraKeys.length))) ? 'mods' : null;
      if (topic || link || extraKeys.length) await env.DB.prepare('UPDATE posts SET topic=?, link=?, media_extra=? WHERE id=?').bind(topic, link || null, extraKeys.length ? JSON.stringify(extraKeys) : null, r.meta.last_row_id).run();
      if (isMod && mk) {                                                         // images de moddeurs : conservées 7 jours (au lieu de 24 h)
        const exp = now() + 7 * DAY, all = [mk].concat(extraKeys);
        await env.DB.prepare('UPDATE posts SET media_expires_at=? WHERE id=?').bind(exp, r.meta.last_row_id).run();
        for (const k of all) await env.DB.prepare('UPDATE media SET expires_at=? WHERE key=?').bind(exp, k).run();
      }
    }
    if (v.risk >= 2) await env.DB.prepare('INSERT INTO reports(source,reporter,subject_pseudo,category,risk,conf,expl,excerpt,created_at) VALUES(?,?,?,?,?,?,?,?,?)').bind('post:' + r.meta.last_row_id, null, me.pseudo, v.category, v.risk, v.confidence, v.explanation, text.slice(0, 500), now()).run();
    if (status === 'published') {
      await award(env, me.id, 5);
      if (sec) {
        await env.DB.prepare('INSERT OR IGNORE INTO sections(name,owner,created_at) VALUES(?,?,?)').bind(sec, me.id, now()).run();
        const so = await env.DB.prepare('SELECT owner FROM sections WHERE name=?').bind(sec).first();
        if (so && so.owner && so.owner !== me.id) await award(env, so.owner, 2);          // quelqu'un utilise ta section
      }
    }
    return json({ id: r.meta.last_row_id, status });          // le motif exact n'est pas révélé à l'auteur
  }
  const id = Number(b); if (!id) return null;
  const post = await env.DB.prepare('SELECT p.*, u.pseudo, u.privacy, u.status ustatus FROM posts p JOIN users u ON u.id=p.author WHERE p.id=?').bind(id).first();
  if (!post || post.status !== 'published' || post.ustatus !== 'active') return err(404, 'not_found');
  if (!(await canSeePosts(env, me, { id: post.author, privacy: post.privacy }))) return err(404, 'not_found');
  if (c === 'pin' && m === 'POST') {                                // helper et supporter seulement ; l'admin passe par sa session admin
    if (me.role !== 'helper' && me.role !== 'supporter') return err(403, 'forbidden');
    const d = await body(req), pin = d.pinned === false ? 0 : 1;
    await env.DB.prepare("UPDATE posts SET pinned=?, media_expires_at=CASE WHEN ?=1 THEN NULL ELSE ? END WHERE id=? AND status='published'").bind(pin, pin, now() + DAY, id).run();
    await env.DB.prepare('UPDATE media SET expires_at=CASE WHEN ?=1 THEN NULL ELSE ? END WHERE key=(SELECT media_key FROM posts WHERE id=?)').bind(pin, now() + DAY, id).run();
    await env.DB.prepare('INSERT INTO audit(admin,action,target,detail,at) VALUES(?,?,?,?,?)').bind(me.pseudo, pin ? 'pin' : 'unpin', post.pseudo + '#' + id, 'rôle ' + me.role, now()).run();
    return json({ ok: true });
  }
  if (c === 'like' && m === 'POST') {
    const had = await env.DB.prepare('SELECT 1 x FROM likes WHERE post=? AND user=?').bind(id, me.id).first();
    if (had) await env.DB.prepare('DELETE FROM likes WHERE post=? AND user=?').bind(id, me.id).run(); else { await env.DB.prepare('INSERT INTO likes VALUES(?,?)').bind(id, me.id).run(); if (post.author !== me.id) await award(env, post.author, 1); }
    return json({ liked: !had });
  }
  if (c === 'comments') {
    if (m === 'GET') { const rs = await env.DB.prepare("SELECT c.id,c.text,c.created_at,u.pseudo,u.role FROM comments c JOIN users u ON u.id=c.author WHERE c.post=? AND u.status='active' ORDER BY c.id LIMIT 100").bind(id).all(); return json({ comments: rs.results.map(x => ({ id: x.id, text: x.text, created_at: x.created_at, pseudo: x.pseudo, badge: badgeOf(env, x) })) }); }
    if (m === 'POST') {
      if (!(await rate(env, 'cmt:' + me.id, 10, 60000))) return err(429, 'rate');
      const text = String((await body(req)).text || '').trim().slice(0, 500); if (!text) return err(400, 'bad_text');
      const v = assess(text);
      if (v.risk >= 2) { await env.DB.prepare('INSERT INTO reports(source,subject_pseudo,category,risk,conf,expl,excerpt,created_at) VALUES(?,?,?,?,?,?,?,?)').bind('comment', me.pseudo, v.category, v.risk, v.confidence, v.explanation, text, now()).run(); return err(422, 'refused'); }
      await env.DB.prepare('INSERT INTO comments(post,author,text,created_at) VALUES(?,?,?,?)').bind(id, me.id, text, now()).run();
      if (post.author !== me.id) await award(env, post.author, 2);
      return json({ ok: true });
    }
  }
  if (!c && m === 'PUT') {                                           // modifier son propre post, dans les 3 h suivant la publication
    if (post.author !== me.id) return err(403, 'forbidden');
    if (now() - post.created_at > EDIT_WINDOW) return err(403, 'edit_expired');
    const text = String((await body(req)).text || '').trim();
    if (!text || text.length > MAX_TEXT) return err(400, 'bad_text');
    let v = assess(text, { ctx: 'post' });
    if ((badgeOf(env, me) === 'admin' || me.role === 'supporter') && v.category === 'spam') v = { category: 'aucune', risk: 0, confidence: 0, explanation: 'liens autorisés (supporteur/admin)', action: 'allow' };
    const status = v.risk >= 2 ? 'held' : 'published';
    await env.DB.prepare('UPDATE posts SET text=?, status=?, p_cat=?, p_risk=?, p_conf=?, p_expl=?, topic=? WHERE id=?').bind(text, status, v.category, v.risk, v.confidence, v.explanation + (post.media_key ? ' [img]' : '') + ' [modifié]', (MOD_RE.test(text) || post.link || post.media_extra) ? 'mods' : null, id).run();
    if (v.risk >= 2) await env.DB.prepare('INSERT INTO reports(source,reporter,subject_pseudo,category,risk,conf,expl,excerpt,created_at) VALUES(?,?,?,?,?,?,?,?,?)').bind('post:' + id, null, me.pseudo, v.category, v.risk, v.confidence, v.explanation, text.slice(0, 500), now()).run();
    return json({ ok: true, status });
  }
  if (!c && m === 'DELETE') {
    if (post.author !== me.id) return err(403, 'forbidden');
    await env.DB.prepare("UPDATE posts SET status='deleted' WHERE id=?").bind(id).run(); return json({ ok: true });
  }
  return null;
}

async function feed(env, url, me) {
  const before = Number(url.searchParams.get('before') || 0), lim = Math.min(Number(url.searchParams.get('limit') || 20), 40);
  // visibilité vérifiée en SQL : public, soi-même, ou abonné accepté ; blocages exclus dans les deux sens
  const vis = `p.status='published' AND u.status='active'
    AND (u.privacy='public' OR p.author=?1 OR EXISTS(SELECT 1 FROM follows f WHERE f.follower=?1 AND f.followee=p.author AND f.status='accepted'))
    AND NOT EXISTS(SELECT 1 FROM blocks b WHERE (b.blocker=?1 AND b.blocked=p.author) OR (b.blocker=p.author AND b.blocked=?1))`;
  const sel = `SELECT p.id,p.text,p.created_at,p.pinned,p.media_key,p.media_extra,p.link,p.section,u.pseudo,u.role,u.cosm cs,u.tags tg,
    (SELECT COUNT(*) FROM likes l WHERE l.post=p.id) likes,(SELECT COUNT(*) FROM comments c WHERE c.post=p.id) comments,
    EXISTS(SELECT 1 FROM likes l WHERE l.post=p.id AND l.user=?1) liked FROM posts p JOIN users u ON u.id=p.author WHERE `;
  const out = {};
  const sec = normSection(url.searchParams.get('section') || ''), topic = url.searchParams.get('topic') === 'mods';
  const fx = r => { const o = Object.assign({}, r, { badge: badgeOf(env, r) }); delete o.role; try { o.mx = r.media_extra ? JSON.parse(r.media_extra) : []; } catch { o.mx = []; } delete o.media_extra; return o; };
  if (!before && !sec && !topic) out.pinned = (await env.DB.prepare(sel + vis + ' AND p.pinned=1 ORDER BY p.created_at DESC LIMIT 20').bind(me.id).all()).results;
  if (url.searchParams.get('only') === 'pinned') { out.posts = []; out.next = null; out.pinned = (out.pinned || []).map(fx); return json(out); }
  if (topic) out.posts = (await env.DB.prepare(sel + vis + " AND p.topic='mods' AND (?2=0 OR p.id<?2) ORDER BY p.id DESC LIMIT ?3").bind(me.id, before, lim).all()).results;
  else if (sec) {
    out.posts = (await env.DB.prepare(sel + vis + ' AND p.section=?4 AND (?2=0 OR p.id<?2) ORDER BY p.id DESC LIMIT ?3').bind(me.id, before, lim, sec).all()).results;
    if (!before) await env.DB.prepare('INSERT INTO section_views(day,section,n) VALUES(?,?,1) ON CONFLICT(day,section) DO UPDATE SET n=n+1').bind(new Date().toISOString().slice(0, 10), sec).run();
  } else out.posts = (await env.DB.prepare(sel + vis + ' AND p.pinned=0 AND (?2=0 OR p.id<?2) ORDER BY p.id DESC LIMIT ?3').bind(me.id, before, lim).all()).results;
  out.next = out.posts.length === lim ? out.posts[out.posts.length - 1].id : null;
  if (out.pinned) out.pinned = out.pinned.map(fx);
  out.posts = out.posts.map(fx);
  return json(out);
}

// Signalement envoyé par le client (analyse locale d'un message privé) : le serveur NE FAIT PAS confiance
// à la note du client, il ré-analyse l'extrait fourni. Le client n'envoie que ce que l'utilisateur a accepté.
async function clientReport(req, env, me) {
  if (!(await rate(env, 'rep:' + me.id, 20, DAY))) return err(429, 'rate');
  const d = await body(req), ex = String(d.excerpt || '').slice(0, 500), v = assess(ex);
  await env.DB.prepare('INSERT INTO reports(source,reporter,subject_pseudo,category,risk,conf,expl,excerpt,created_at) VALUES(?,?,?,?,?,?,?,?,?)')
    .bind('client:' + (d.kind === 'auto' ? 'auto' : 'user'), me.id, String(d.subject || '').slice(0, 20), v.category, v.risk, v.confidence, v.explanation + (d.client_expl ? ' | client: ' + String(d.client_expl).slice(0, 120) : ''), ex, now()).run();
  return json({ ok: true });
}

// ---------------- administration ----------------
async function admin(req, env, url, m, b, c, d3) {
  if (b === 'login' && m === 'POST') {
    const me = await auth(req, env); if (!me) return err(401, 'unauthorized');
    const secret = adminMap(env)[pseudoKey(me.pseudo)];
    if (!secret) return err(403, 'forbidden');                        // même réponse qu'un mauvais code : pas d'indice
    if (!(await rate(env, 'adm:' + me.id, 5, 600000))) return err(429, 'rate');
    const d = await body(req), pw = String(d.code || '');
    if (String(secret).length < 12 || !safeEq(pw, String(secret))) return err(403, 'forbidden');   // mot de passe admin (12 caractères minimum)
    await audit(env, me, 'admin_login', null, ip(req));
    return json({ admin_token: await newSession(env, me.id, 'admin', ADMIN_TTL), expires_in: ADMIN_TTL / 1000 });
  }
  const ad = await auth(req, env, 'admin');
  if (!ad) return err(403, 'forbidden');                              // 403 identique pour tout refus
  const q = url.searchParams;

  if (b === 'posts' && !c && m === 'GET') {
    const st = q.get('status') === 'held' ? 'held' : 'published', before = Number(q.get('before') || 0);
    const rs = await env.DB.prepare('SELECT p.id,p.text,p.created_at,p.pinned,p.status,p.p_cat,p.p_risk,p.p_conf,p.p_expl,u.pseudo FROM posts p JOIN users u ON u.id=p.author WHERE p.status=?1 AND (?2=0 OR p.id<?2) ORDER BY p.id DESC LIMIT 50').bind(st, before).all();
    return json({ posts: rs.results });
  }
  if (b === 'usage' && m === 'GET') {
    const rs = await env.DB.prepare("SELECT k,n FROM rate WHERE k LIKE 'req:%' ORDER BY k DESC LIMIT 14").all();
    const today = new Date().toISOString().slice(0, 10);
    const days = rs.results.map(r => ({ day: r.k.slice(4), n: r.n + (r.k.slice(4) === today ? reqPend : 0) }));
    return json({ limit: 100000, days, note: 'approximatif ; remise à zéro à 00:00 UTC' });
  }
  if (b === 'posts' && c && d3 === 'decide' && m === 'POST') {            // /admin/posts/:id/decide
    const d = await body(req), id = Number(c);
    const post = await env.DB.prepare('SELECT p.*, u.pseudo FROM posts p JOIN users u ON u.id=p.author WHERE p.id=?').bind(id).first();
    if (!post) return err(404, 'not_found');
    if ((d.decision === 'delete' || d.decision === 'ban') && d.confirm !== true) return err(400, 'confirm_required');
    if (d.decision === 'allow') {
      await env.DB.prepare("UPDATE posts SET status='published', decided_by=?, decided_at=? WHERE id=?").bind(ad.pseudo, now(), id).run();
      await audit(env, ad, 'post_allow', post.pseudo + '#' + id, null);
    } else if (d.decision === 'delete') {
      await env.DB.prepare("UPDATE posts SET status='deleted', decided_by=?, decided_at=? WHERE id=?").bind(ad.pseudo, now(), id).run();
      await audit(env, ad, 'post_delete', post.pseudo + '#' + id, null);
    } else if (d.decision === 'ban') {
      const u = await env.DB.prepare('SELECT * FROM users WHERE id=?').bind(post.author).first();
      await env.DB.prepare("UPDATE posts SET status='deleted', decided_by=?, decided_at=? WHERE id=?").bind(ad.pseudo, now(), id).run();
      await banUser(env, ad, u, d.reason || 'post #' + id, true);
      await audit(env, ad, 'ban', u.pseudo, d.reason || 'post #' + id);
    } else return err(400, 'bad_decision');
    await env.DB.prepare('UPDATE reports SET handled_at=?, handled_by=? WHERE source=? AND handled_at IS NULL').bind(now(), ad.pseudo, 'post:' + id).run();
    return json({ ok: true });
  }
  if (b === 'posts' && c && d3 === 'pin' && m === 'POST') {
    const d = await body(req), id = Number(c), pin = d.pinned === false ? 0 : 1;
    await env.DB.prepare("UPDATE posts SET pinned=?, media_expires_at=CASE WHEN ?=1 THEN NULL ELSE ? END WHERE id=? AND status='published'").bind(pin, pin, now() + DAY, id).run();
    await env.DB.prepare('UPDATE media SET expires_at=CASE WHEN ?=1 THEN NULL ELSE ? END WHERE key=(SELECT media_key FROM posts WHERE id=?)').bind(pin, now() + DAY, id).run();
    await audit(env, ad, pin ? 'pin' : 'unpin', '#' + id, null); return json({ ok: true });
  }
  if (b === 'users' && !c && m === 'GET') {
    const k = pseudoKey(q.get('q') || '').replace(/[%_]/g, '');
    const rs = await env.DB.prepare("SELECT pseudo,status,privacy,role,tags,sr_name,sr_state,extra_accounts,created_at,last_seen FROM users WHERE pseudo_key LIKE ? ORDER BY id DESC LIMIT 50").bind(k + '%').all();
    return json({ users: rs.results });
  }
  if (b === 'users' && c && d3 === 'ban' && m === 'POST') {
    const d = await body(req); if (d.confirm !== true) return err(400, 'confirm_required');
    const u = await userByPseudo(env, decodeURIComponent(c)); if (!u || u.status === 'banned') return err(404, 'not_found');
    if (pseudoKey(u.pseudo) in adminMap(env)) return err(400, 'cannot_ban_admin');
    await banUser(env, ad, u, d.reason, d.hide_posts !== false); await audit(env, ad, 'ban', u.pseudo, d.reason); return json({ ok: true });
  }
  if (b === 'users' && c && d3 === 'delete' && m === 'POST') {          // suppression ≠ bannissement
    const d = await body(req); if (d.confirm !== true) return err(400, 'confirm_required');
    const u = await userByPseudo(env, decodeURIComponent(c)); if (!u) return err(404, 'not_found');
    if (pseudoKey(u.pseudo) in adminMap(env)) return err(400, 'cannot_delete_admin');
    await env.DB.batch([
      env.DB.prepare("UPDATE users SET status='deleted', pass_hash=NULL, pass_salt=NULL, recovery_hash=NULL, bio='', avatar=NULL WHERE id=?").bind(u.id),
      env.DB.prepare('DELETE FROM sessions WHERE user_id=?').bind(u.id), env.DB.prepare('DELETE FROM follows WHERE follower=? OR followee=?').bind(u.id, u.id),
      env.DB.prepare("UPDATE posts SET status='deleted' WHERE author=?").bind(u.id),
      env.DB.prepare('INSERT INTO sanctions(pseudo_key,kind,reason,by_admin,at) VALUES(?,?,?,?,?)').bind(u.pseudo_key, 'delete', String(d.reason || '').slice(0, 300), ad.pseudo, now()),
    ]);
    await audit(env, ad, 'user_delete', u.pseudo, d.reason); return json({ ok: true });
  }
  if (b === 'users' && c && d3 === 'role' && m === 'POST') {
    const d = await body(req); if (!['user', 'helper', 'supporter'].includes(d.role)) return err(400, 'bad_role');
    const u = await userByPseudo(env, decodeURIComponent(c)); if (!u || u.status !== 'active') return err(404, 'not_found');
    await env.DB.prepare('UPDATE users SET role=? WHERE id=?').bind(d.role, u.id).run();
    await audit(env, ad, 'role', u.pseudo, d.role); return json({ ok: true });
  }
  if (b === 'users' && c && d3 === 'tags' && m === 'POST') {            // donner / retirer les tags moddeur, speedrunner
    const d = await body(req), tg = (Array.isArray(d.tags) ? d.tags : []).filter(x => TAGS.includes(x));
    const u = await userByPseudo(env, decodeURIComponent(c)); if (!u || u.status !== 'active') return err(404, 'not_found');
    await env.DB.prepare('UPDATE users SET tags=? WHERE id=?').bind([...new Set(tg)].join(',') || null, u.id).run();
    await audit(env, ad, 'tags', u.pseudo, tg.join(',')); return json({ ok: true, tags: tg });
  }
  if (b === 'site') return siteSet(env, ad, req, c, m);
  if (b === 'speedrun' && !c && m === 'GET') {                          // liens speedrun.com en attente de validation
    const rs = await env.DB.prepare('SELECT pseudo, sr_name FROM users WHERE sr_state=1 AND status=? ORDER BY id DESC LIMIT 50').bind('active').all();
    return json({ pending: rs.results });
  }
  if (b === 'users' && c && d3 === 'speedrun' && m === 'POST') {        // valider (récupère les temps) ou refuser le lien
    const d = await body(req), u = await userByPseudo(env, decodeURIComponent(c)); if (!u || u.status !== 'active') return err(404, 'not_found');
    if (d.approve === false) { await env.DB.prepare('UPDATE users SET sr_name=NULL, sr_state=0, sr_data=NULL, sr_score=0, sr_at=0 WHERE id=?').bind(u.id).run(); await audit(env, ad, 'sr_reject', u.pseudo, u.sr_name); return json({ ok: true }); }
    if (!u.sr_name || !srNameOk(u.sr_name)) return err(409, 'not_linked');
    if (await env.DB.prepare('SELECT 1 x FROM users WHERE sr_state=2 AND lower(sr_name)=lower(?) AND id!=?').bind(u.sr_name, u.id).first()) return err(409, 'sr_taken');
    const data = await fetchSr(u.sr_name); if (!data) return err(502, 'sr_unreachable');
    const tg = new Set(tagsOf(u)); tg.add('speedrunner');
    await env.DB.prepare('UPDATE users SET sr_state=2, tags=? WHERE id=?').bind([...tg].join(','), u.id).run();
    await saveSr(env, u.id, data); await audit(env, ad, 'sr_approve', u.pseudo, u.sr_name);
    return json({ ok: true, score: data.score });
  }
  if (b === 'users' && c && d3 === 'accounts' && m === 'POST') {       // autoriser des comptes supplémentaires sur un appareil
    const d = await body(req), n = Math.max(0, Math.min(5, Number(d.extra) | 0));
    const u = await userByPseudo(env, decodeURIComponent(c)); if (!u || u.status !== 'active') return err(404, 'not_found');
    await env.DB.prepare('UPDATE users SET extra_accounts=? WHERE id=?').bind(n, u.id).run();
    await audit(env, ad, 'extra_accounts', u.pseudo, String(n)); return json({ ok: true });
  }
  if (b === 'name-requests' && !c && m === 'GET') { const rs = await env.DB.prepare('SELECT * FROM name_requests WHERE handled_at IS NULL ORDER BY id DESC LIMIT 100').all(); return json({ requests: rs.results }); }
  if (b === 'name-requests' && c && d3 === 'handle' && m === 'POST') {
    await env.DB.prepare('UPDATE name_requests SET handled_at=?, handled_by=? WHERE id=?').bind(now(), ad.pseudo, Number(c)).run();
    await audit(env, ad, 'name_request', '#' + c, null); return json({ ok: true });
  }
  if (b === 'bans' && m === 'GET') {
    const rs = await env.DB.prepare('SELECT s.pseudo_key,s.kind,s.reason,s.by_admin,s.at,s.revoked_at,r.released_at FROM sanctions s LEFT JOIN reserved_names r ON r.pseudo_key=s.pseudo_key ORDER BY s.id DESC LIMIT 100').all();
    return json({ sanctions: rs.results });
  }
  if (b === 'names' && m === 'GET') { const rs = await env.DB.prepare('SELECT * FROM reserved_names ORDER BY since DESC LIMIT 200').all(); return json({ names: rs.results }); }
  if (b === 'names' && c === 'block' && m === 'POST') {
    const d = await body(req); if (!pseudoOk(d.pseudo)) return err(400, 'bad_pseudo');
    await env.DB.prepare('INSERT OR REPLACE INTO reserved_names(pseudo_key,reason,since,released_at) VALUES(?,?,?,NULL)').bind(pseudoKey(d.pseudo), String(d.reason || 'blocked').slice(0, 100), now()).run();
    await audit(env, ad, 'name_block', d.pseudo, d.reason); return json({ ok: true });
  }
  if (b === 'names' && c === 'release' && m === 'POST') {     // réattribution : jamais automatique
    const d = await body(req), k = pseudoKey(d.pseudo || '');
    await env.DB.batch([env.DB.prepare('UPDATE reserved_names SET released_at=? WHERE pseudo_key=?').bind(now(), k), env.DB.prepare('UPDATE sanctions SET revoked_at=? WHERE pseudo_key=? AND revoked_at IS NULL').bind(now(), k),
      env.DB.prepare("DELETE FROM users WHERE pseudo_key=? AND status IN ('banned','deleted')").bind(k)]);
    await audit(env, ad, 'name_release', d.pseudo, d.reason); return json({ ok: true });
  }
  if (b === 'reports' && !c && m === 'GET') {
    const rs = await env.DB.prepare('SELECT * FROM reports WHERE (?1=1 OR handled_at IS NULL) ORDER BY risk DESC, id DESC LIMIT 100').bind(q.get('all') === '1' ? 1 : 0).all();
    return json({ reports: rs.results });
  }
  if (b === 'reports' && c && d3 === 'handle' && m === 'POST') {
    await env.DB.prepare('UPDATE reports SET handled_at=?, handled_by=?, excerpt=NULL WHERE id=?').bind(now(), ad.pseudo, Number(c)).run();
    await audit(env, ad, 'report_handle', '#' + c, null); return json({ ok: true });
  }
  if (b === 'audit' && m === 'GET') { const rs = await env.DB.prepare('SELECT * FROM audit ORDER BY id DESC LIMIT 200').all(); return json({ audit: rs.results }); }
  if (b === 'stats' && m === 'GET') {
    const g = async s => (await env.DB.prepare(s).first()).n;
    return json({ users: await g("SELECT COUNT(*) n FROM users WHERE status='active'"), banned: await g("SELECT COUNT(*) n FROM users WHERE status='banned'"), posts: await g("SELECT COUNT(*) n FROM posts WHERE status='published'"),
      held: await g("SELECT COUNT(*) n FROM posts WHERE status='held'"), open_reports: await g('SELECT COUNT(*) n FROM reports WHERE handled_at IS NULL'), online: await g("SELECT COUNT(*) n FROM users WHERE last_seen>" + (now() - 120000)) });
  }
  return null;
}

// ---------------- compatibilité anciens launchers (même contrat que Code.gs) ----------------
async function legacy(req, env, url) {
  const t = s => new Response(s, { headers: { 'content-type': 'text/plain; charset=utf-8' } });
  const room = url.searchParams.get('room') || '';
  if (!/^r[0-9a-f]{20}$/.test(room)) return t('ERR');
  if (!(await rate(env, 'leg:' + ip(req), 240, 60000))) return t('ERR');
  if (url.searchParams.get('act') === 'send') {
    const data = url.searchParams.get('data') || '';
    if (data.charAt(0) !== 'm' || data.length > 2000) return t('ERR');
    await env.DB.prepare('INSERT INTO legacy_msgs(ts,room,data) VALUES(?,?,?)').bind(now(), room, data).run();
    return t('OK');
  }
  const after = Number(url.searchParams.get('after') || 0);
  const rs = await env.DB.prepare('SELECT seq,ts,data FROM legacy_msgs WHERE room=? AND seq>? ORDER BY seq LIMIT 200').bind(room, after).all();
  return t(['OK'].concat(rs.results.map(r => r.seq + '\t' + r.ts + '\t' + r.data)).join('\n'));
}

// ---------------- rôle supporteur : valider / refuser les publications en attente (sans version admin) ----------------
async function support(req, env, me, m, b, c, d3) {
  if (me.role !== 'supporter') return err(403, 'forbidden');
  if (b === 'posts' && !c && m === 'GET') {
    const rs = await env.DB.prepare("SELECT p.id,p.text,p.media_key,p.created_at,p.p_cat,p.p_risk,p.p_conf,p.p_expl,u.pseudo FROM posts p JOIN users u ON u.id=p.author WHERE p.status='held' ORDER BY p.id DESC LIMIT 50").all();
    return json({ posts: rs.results });
  }
  if (b === 'posts' && c && d3 === 'flag' && m === 'POST') {          // signaler le compte à l'administrateur
    if (!(await rate(env, 'flag:' + me.id, 20, 3600000))) return err(429, 'rate');
    const d = await body(req), id = Number(c);
    const post = await env.DB.prepare("SELECT p.id,p.text,u.pseudo FROM posts p JOIN users u ON u.id=p.author WHERE p.id=?").bind(id).first();
    if (!post) return err(404, 'not_found');
    await env.DB.prepare('INSERT INTO reports(source,reporter,subject_pseudo,category,risk,conf,expl,excerpt,created_at) VALUES(?,?,?,?,?,?,?,?,?)').bind('flag:' + id, me.id, post.pseudo, 'supporteur', 2, 0.9, ('Signalé par ' + me.pseudo + ' : ' + String(d.note || '').slice(0, 200)), String(post.text).slice(0, 500), now()).run();
    return json({ ok: true });
  }
  if (b === 'posts' && c && d3 === 'decide' && m === 'POST') {
    const d = await body(req), id = Number(c);
    const post = await env.DB.prepare("SELECT p.*, u.pseudo FROM posts p JOIN users u ON u.id=p.author WHERE p.id=? AND p.status='held'").bind(id).first();
    if (!post) return err(404, 'not_found');
    if (post.author === me.id) return err(403, 'own_post');
    if (d.decision === 'allow') await env.DB.prepare("UPDATE posts SET status='published', decided_by=?, decided_at=? WHERE id=?").bind('support:' + me.pseudo, now(), id).run();
    else if (d.decision === 'delete') { if (d.confirm !== true) return err(400, 'confirm_required'); await env.DB.prepare("UPDATE posts SET status='deleted', decided_by=?, decided_at=? WHERE id=?").bind('support:' + me.pseudo, now(), id).run(); }
    else return err(400, 'bad_decision');       // le supporteur ne peut ni bannir ni supprimer de compte
    await env.DB.prepare('UPDATE reports SET handled_at=?, handled_by=? WHERE source=? AND handled_at IS NULL').bind(now(), 'support:' + me.pseudo, 'post:' + id).run();
    await env.DB.prepare('INSERT INTO audit(admin,action,target,detail,at) VALUES(?,?,?,?,?)').bind(me.pseudo, 'support_' + d.decision, post.pseudo + '#' + id, 'rôle supporteur', now()).run();
    return json({ ok: true });
  }
  return null;
}

// ---------------- messages privés ----------------
async function canMessage(env, me, u) {
  if (!u || u.status !== 'active' || u.id === me.id || await blocked(env, me.id, u.id)) return false;
  if (u.privacy === 'public') return true;
  return (await relation(env, me.id, u.id)) === 'following' || (await relation(env, u.id, me.id)) === 'following';
}
async function dm(req, env, url, me, m, b, c) {
  if (!b && m === 'GET') {                                         // liste des conversations
    const rs = await env.DB.prepare(`SELECT x.partner, u.pseudo, u.show_online, u.last_seen, d.id, d.body, d.media_key, d.sender, d.created_at,
        (SELECT COUNT(*) FROM dm_msgs q WHERE q.removed=0 AND (q.sender=x.partner OR q.sender=0) AND ((q.a=?1 AND q.b=x.partner) OR (q.b=?1 AND q.a=x.partner)) AND q.id>COALESCE((SELECT last_id FROM dm_read r WHERE r.user=?1 AND r.other=x.partner),0)) unread
      FROM (SELECT CASE WHEN a=?1 THEN b ELSE a END partner, MAX(id) mid FROM dm_msgs WHERE (a=?1 OR b=?1) AND removed=0 GROUP BY 1 ORDER BY mid DESC LIMIT 40) x
      JOIN dm_msgs d ON d.id=x.mid JOIN users u ON u.id=x.partner WHERE u.status='active'`).bind(me.id).all();
    return json({ chats: rs.results.map(r => ({ pseudo: r.pseudo, last: r.media_key ? '[image]' : r.body.slice(0, 60), mine: r.sender === me.id, at: r.created_at, unread: r.unread, online: !!r.show_online && r.last_seen > now() - 120000 })) });
  }
  if (b === 'msg' && c && m === 'POST') {                          // retrait d'un message reçu (modération locale du destinataire)
    const id = Number(c);
    const r = await env.DB.prepare('SELECT * FROM dm_msgs WHERE id=?').bind(id).first();
    if (!r || (r.a !== me.id && r.b !== me.id) || r.sender === me.id) return err(404, 'not_found');
    await env.DB.prepare("UPDATE dm_msgs SET removed=1, body='', media_key=NULL WHERE id=?").bind(id).run();
    return json({ ok: true });
  }
  const u = await userByPseudo(env, decodeURIComponent(b || ''));
  if (!u || u.status !== 'active' || u.id === me.id) return err(404, 'not_found');
  const a = Math.min(me.id, u.id), bb = Math.max(me.id, u.id);
  if (m === 'GET') {
    const after = Number(url.searchParams.get('after') || 0);
    const rs = await env.DB.prepare('SELECT id,sender,body,media_key,created_at FROM dm_msgs WHERE a=? AND b=? AND removed=0 AND id>? ORDER BY id LIMIT 100').bind(a, bb, after).all();
    const last = rs.results.length ? rs.results[rs.results.length - 1].id : 0;
    if (last) await env.DB.prepare('INSERT OR REPLACE INTO dm_read(user,other,last_id) VALUES(?,?,?)').bind(me.id, u.id, last).run();
    return json({ msgs: rs.results.map(r => ({ id: r.id, mine: r.sender === me.id, text: r.body, media: r.media_key, at: r.created_at, sys: r.sender === 0 })), trade: await tradeState(env, me, u), can_send: await canMessage(env, me, u), peer_badge: badgeOf(env, u), my_badge: badgeOf(env, me), peer_cosm: u.cosm || null, my_cosm: me.cosm || null });
  }
  if (m === 'POST' && c) return trade(req, env, me, u, c, p => isAdminName(env, p), canMessage, rate);
  if (m === 'POST') {
    if (!(await canMessage(env, me, u))) return err(403, 'cannot_message');
    if (!(await rate(env, 'dm:' + me.id, 40, 60000))) return err(429, 'rate');
    const d = await body(req), text = String(d.text || '').slice(0, 1000); let mk = null;
    if (d.media) return err(400, 'images_disabled');
    if (!text && !mk) return err(400, 'empty');
    const r = await env.DB.prepare('INSERT INTO dm_msgs(a,b,sender,body,media_key,created_at) VALUES(?,?,?,?,?,?)').bind(a, bb, me.id, text, mk, now()).run();
    return json({ id: r.meta.last_row_id });
  }
  return null;
}
// bannière du site : configuration (texte, lien, objectif de dons) et image, modifiables par l'admin uniquement
async function siteGet(env, what) {
  if (what === 'img') {
    const r = await env.DB.prepare("SELECT v FROM site WHERE k='sbimg'").first();
    if (!r) return err(404, 'not_found');
    return new Response(fromB64(r.v), { headers: { 'content-type': 'image/jpeg', 'cache-control': 'private, max-age=86400' } });
  }
  const r = await env.DB.prepare("SELECT v FROM site WHERE k='sb'").first();
  let cfg = { on: 0, v: 0 }; try { if (r) cfg = JSON.parse(r.v); } catch { }
  return json({ sb: cfg });
}
async function siteSet(env, ad, req, c, m) {
  if (c === 'img') {
    if (m === 'DELETE') { await env.DB.batch([env.DB.prepare("DELETE FROM site WHERE k='sbimg'")]); }
    else if (m === 'PUT') {
      const buf = await req.arrayBuffer();
      if (buf.byteLength < 16 || buf.byteLength > 100000 || sniff(buf) !== 'image/jpeg') return err(400, 'bad_banner');
      await env.DB.prepare("INSERT INTO site(k,v) VALUES('sbimg',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v").bind(toB64(buf)).run();
    } else return err(405, 'bad_method');
    const cur = await env.DB.prepare("SELECT v FROM site WHERE k='sb'").first(); let cfg = {}; try { if (cur) cfg = JSON.parse(cur.v); } catch { }
    cfg.img = m === 'PUT' ? 1 : 0; cfg.v = now();
    await env.DB.batch([env.DB.prepare("INSERT INTO site(k,v) VALUES('sb',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v").bind(JSON.stringify(cfg)), env.DB.prepare("INSERT INTO site(k,v) VALUES('sbv',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v").bind(String(cfg.v))]);
    await audit(env, ad, 'site_img', null, m); return json({ ok: true, v: cfg.v });
  }
  if (m !== 'POST') return err(405, 'bad_method');
  const d = await body(req), link = cleanLink(d.link);
  if (link === null) return err(400, 'bad_link');
  const cur = await env.DB.prepare("SELECT v FROM site WHERE k='sb'").first(); let old = {}; try { if (cur) old = JSON.parse(cur.v); } catch { }
  const n = x => Math.max(0, Math.min(1000000, Number(x) | 0));
  const cfg = { on: d.on ? 1 : 0, title: String(d.title || '').slice(0, 60), text: String(d.text || '').slice(0, 300), btn: String(d.btn || '').slice(0, 24), link, goal: n(d.goal), have: n(d.have), side: d.side === 'bottom' ? 'bottom' : 'right', img: old.img ? 1 : 0, v: now() };
  await env.DB.batch([env.DB.prepare("INSERT INTO site(k,v) VALUES('sb',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v").bind(JSON.stringify(cfg)), env.DB.prepare("INSERT INTO site(k,v) VALUES('sbv',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v").bind(String(cfg.v))]);
  await audit(env, ad, 'site', null, cfg.on ? 'affichée' : 'masquée'); return json({ ok: true, v: cfg.v });
}
async function poll(env, me, url) {          // un seul appel léger pour les pastilles (messages non lus, demandes)
  const un = await env.DB.prepare(`SELECT COUNT(*) n FROM dm_msgs q WHERE q.removed=0 AND q.sender!=?1 AND (q.a=?1 OR q.b=?1) AND q.id>COALESCE((SELECT last_id FROM dm_read r WHERE r.user=?1 AND r.other=(CASE WHEN q.a=?1 THEN q.b ELSE q.a END)),0)`).bind(me.id).first();
  const rq = await env.DB.prepare("SELECT COUNT(*) n FROM follows WHERE followee=? AND status='pending'").bind(me.id).first();
  // points passifs : 10 par tranche de 10 minutes réellement écoulée (le client déclare p tranches ; le serveur limite avec l'horloge)
  const p = Math.max(0, Math.min(6, Number(url.searchParams.get('p')) | 0));
  let pts = null;
  if (p > 0) {
    const t = now(), r = await env.DB.prepare('SELECT pass_at, points, role FROM users WHERE id=?').bind(me.id).first();
    if (r) {
      let ok = r.pass_at > 0 ? Math.min(p, Math.floor((t - r.pass_at) / 600000)) : 0;
      const next = r.pass_at <= 0 || t - r.pass_at > 3600000 ? t : r.pass_at + ok * 600000;
      if (ok > 0 || next !== r.pass_at) {
        const gain = Math.round(ok * 10 * (r.role === 'supporter' ? 2 : r.role === 'helper' ? 1.5 : 1));
        await env.DB.prepare('UPDATE users SET points=points+?1, pass_at=?2 WHERE id=?3').bind(gain, next, me.id).run();
        pts = r.points + gain;
      } else pts = r.points;
    }
  }
  const sv = await env.DB.prepare("SELECT v FROM site WHERE k='sbv'").first();
  return json({ unread: un.n, requests: rq.n, role: me.role, points: pts, bv: sv ? Number(sv.v) : 0 });
}

// ---------------- médias (R2) et avatars ----------------
function sniff(b) {
  const u = new Uint8Array(b.slice(0, 12)); const h = i => u[i];
  if (h(0) === 0xFF && h(1) === 0xD8 && h(2) === 0xFF) return 'image/jpeg';
  if (h(0) === 0x89 && h(1) === 0x50 && h(2) === 0x4E && h(3) === 0x47) return 'image/png';
  if (h(0) === 0x47 && h(1) === 0x49 && h(2) === 0x46 && h(3) === 0x38) return 'image/gif';
  if (h(0) === 0x52 && h(1) === 0x49 && h(8) === 0x57 && h(9) === 0x45) return 'image/webp';
  return null;
}
function toB64(buf) { const u = new Uint8Array(buf); let r = ''; for (let i = 0; i < u.length; i += 8192) r += String.fromCharCode.apply(null, u.subarray(i, i + 8192)); return btoa(r); }
function fromB64(t) { const r = atob(t), u = new Uint8Array(r.length); for (let i = 0; i < r.length; i++) u[i] = r.charCodeAt(i); return u; }
async function media(req, env, me, m, b) {
  if (m === 'PUT' && !b) {
    if (!(await rate(env, 'media:' + me.id, 20, 3600000))) return err(429, 'rate');
    const buf = await req.arrayBuffer();
    if (buf.byteLength < 16 || buf.byteLength > MAX_IMG) return err(413, 'too_big');
    const mime = sniff(buf); if (!mime || !['image/jpeg', 'image/png', 'image/webp'].includes(mime)) return err(415, 'bad_type');
    const key = 'm' + token().replace(/[^A-Za-z0-9]/g, '').slice(0, 30);
    await env.DB.prepare('INSERT INTO media_blobs(key,data) VALUES(?,?)').bind(key, toB64(buf)).run();
    await env.DB.prepare('INSERT INTO media(key,owner,mime,size,created_at,expires_at) VALUES(?,?,?,?,?,?)').bind(key, me.id, mime, buf.byteLength, now(), now() + DAY).run();
    return json({ key, expires_in: DAY / 1000 });
  }
  if (m === 'GET' && b && /^m[A-Za-z0-9]{10,40}$/.test(b)) {
    const row = await env.DB.prepare('SELECT m.mime,b.data FROM media m JOIN media_blobs b ON b.key=m.key WHERE m.key=?').bind(b).first(); if (!row) return err(404, 'not_found');
    return new Response(fromB64(row.data), { headers: { 'content-type': row.mime, 'cache-control': 'private, max-age=3600' } });
  }
  return null;
}
// jeux et temps de jeu affichés sur le profil : valeurs déclarées par le launcher, bornées et filtrées par Plume
async function putStats(req, env, me) {
  if (!(await rate(env, 'stats:' + me.id, 6, 600000))) return err(429, 'rate');
  const d = await body(req);
  const games = (Array.isArray(d.games) ? d.games : []).slice(0, 30).map(g => ({ n: String((g && g.n) || '').replace(/[\r\n]/g, ' ').slice(0, 40), m: Math.max(0, Math.min(1000000, Number(g && g.m) | 0)), l: Math.max(0, Math.min(now(), Number(g && g.l) || 0)), ic: (g && typeof g.ic === 'string' && /^iVBORw0KGgo[A-Za-z0-9+/=]{20,6000}$/.test(g.ic)) ? g.ic : undefined })).filter(g => g.n);
  const icOk = parseCosm(me.cosm).gicons === 1;                          // icônes de jeux : seulement si le cosmétique est équipé
  games.forEach((g, i) => { if (!icOk || i >= 3) delete g.ic; });
  if (assess(games.map(g => g.n).join(' . '), { ctx: 'post' }).risk >= 2) return err(422, 'refused');
  const out = { total: Math.max(0, Math.min(10000000, Number(d.total) | 0)), count: Math.max(0, Math.min(100000, Number(d.count) | 0)), games, at: now() };
  await env.DB.prepare('UPDATE users SET stats=? WHERE id=?').bind(JSON.stringify(out), me.id).run();
  return json({ ok: true });
}
async function banner(req, env, me, m, b) {
  if (m === 'PUT' && !b) {
    const buf = await req.arrayBuffer();
    if (buf.byteLength < 16 || buf.byteLength > 100000 || sniff(buf) !== 'image/jpeg') return err(400, 'bad_banner');
    const free = isAdminName(env, me.pseudo);                  // l'admin n'a aucune limite
    if (!free && !(await rateLeft(env, 'banner:' + me.id, 3, DAY))) return err(429, 'banner_daily');
    await env.DB.prepare('UPDATE users SET banner=? WHERE id=?').bind(toB64(buf), me.id).run();
    if (!free) await rate(env, 'banner:' + me.id, 3, DAY);     // le quota ne compte que les changements réellement enregistrés
    return json({ ok: true });
  }
  if (m === 'GET' && b) {
    const u = await userByPseudo(env, decodeURIComponent(b));
    if (!u || u.status !== 'active' || !u.banner || await blocked(env, me.id, u.id)) return err(404, 'not_found');
    return new Response(fromB64(u.banner), { headers: { 'content-type': 'image/jpeg', 'cache-control': 'private, max-age=600' } });
  }
  return null;
}
async function avatar(req, env, me, m, b) {
  if (m === 'PUT' && !b) {
    const buf = await req.arrayBuffer();
    if (buf.byteLength < 16 || buf.byteLength > 40000 || sniff(buf) !== 'image/jpeg') return err(400, 'bad_avatar');
    const free = isAdminName(env, me.pseudo);                  // l'admin n'a aucune limite
    if (!free && !(await rateLeft(env, 'avatar:' + me.id, 1, DAY))) return err(429, 'avatar_daily');   // une photo de profil par jour
    let s = ''; const u = new Uint8Array(buf); for (let i = 0; i < u.length; i++) s += String.fromCharCode(u[i]);
    await env.DB.prepare('UPDATE users SET avatar=? WHERE id=?').bind(btoa(s), me.id).run();
    if (!free) await rate(env, 'avatar:' + me.id, 1, DAY);
    return json({ ok: true });
  }
  if (m === 'GET' && b) {
    const u = await userByPseudo(env, decodeURIComponent(b));
    if (!u || u.status !== 'active' || !u.avatar || await blocked(env, me.id, u.id)) return err(404, 'not_found');
    const bin = atob(u.avatar), a = new Uint8Array(bin.length); for (let i = 0; i < bin.length; i++) a[i] = bin.charCodeAt(i);
    return new Response(a, { headers: { 'content-type': 'image/jpeg', 'cache-control': 'private, max-age=600' } });
  }
  return null;
}

// ---------------- nettoyage planifié ----------------
export async function cleanup(env) {
  const t = now();
  await env.DB.batch([
    env.DB.prepare('DELETE FROM sessions WHERE expires_at<?').bind(t),
    env.DB.prepare("DELETE FROM rate WHERE win_start<? AND k NOT LIKE 'totp:%' AND k NOT LIKE 'req:%'").bind(t - DAY),
    env.DB.prepare("DELETE FROM rate WHERE k LIKE 'req:%' AND win_start<?").bind(t - 20 * DAY),
    env.DB.prepare('DELETE FROM legacy_msgs WHERE ts<?').bind(t - 7 * DAY),
    env.DB.prepare('UPDATE reports SET excerpt=NULL WHERE created_at<? AND excerpt IS NOT NULL').bind(t - 30 * DAY),    // pas de conservation indéfinie des contenus analysés
    env.DB.prepare("DELETE FROM posts WHERE status='deleted' AND created_at<?").bind(t - 30 * DAY),
  ]);
  await env.DB.prepare('DELETE FROM dm_msgs WHERE created_at<?').bind(t - 60 * DAY).run();
  await env.DB.prepare('DELETE FROM name_requests WHERE handled_at IS NOT NULL AND handled_at<?').bind(t - 90 * DAY).run();
  // médias expirés (24 h) sauf épinglés ; si R2 échoue, la ligne reste et sera retentée à la prochaine exécution (aucune référence morte)
  const rs = await env.DB.prepare('SELECT key FROM media WHERE expires_at IS NOT NULL AND expires_at<? LIMIT 100').bind(t).all();
  for (const p of rs.results) {
    try {
      await env.DB.batch([
        env.DB.prepare('DELETE FROM media_blobs WHERE key=?').bind(p.key),
        env.DB.prepare('UPDATE posts SET media_key=NULL, media_expires_at=NULL WHERE media_key=?').bind(p.key),
        env.DB.prepare('UPDATE dm_msgs SET media_key=NULL WHERE media_key=?').bind(p.key),
        env.DB.prepare('DELETE FROM media WHERE key=?').bind(p.key),
      ]);
    } catch { /* retenté */ }
  }
}
