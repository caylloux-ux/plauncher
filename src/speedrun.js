// Speedrun : records personnels lus sur l'API publique de speedrun.com (lecture seule, sans clé).
// Les données viennent du serveur (jamais du client) ; un compte n'apparaît au classement qu'après validation par l'admin.
import { json, err } from './util.js';

const API = 'https://www.speedrun.com/api/v1';
const UA = { 'user-agent': 'PLauncher/0.3 (+https://github.com/caylloux-ux/plauncher)', accept: 'application/json' };
export const srNameOk = s => /^[A-Za-z0-9_.\-]{2,30}$/.test(String(s || ''));
const clean = (s, n) => String(s || '').replace(/[\u0000-\u001f<>]/g, ' ').trim().slice(0, n);
export const placeScore = p => p === 1 ? 100 : p === 2 ? 80 : p === 3 ? 65 : p <= 5 ? 50 : p <= 10 ? 40 : p <= 25 ? 25 : p <= 50 ? 15 : p <= 100 ? 8 : 2;

async function get(url, f) {
  const ac = new AbortController(), to = setTimeout(() => ac.abort(), 8000);
  try { const r = await f(url, { headers: UA, signal: ac.signal }); if (!r.ok) return null; return await r.json(); } catch { return null; } finally { clearTimeout(to); }
}

// renvoie { name, country, pb:[{g,c,t,p,u}], score } ou null si introuvable
export async function fetchSr(name, f) {
  f = f || fetch;
  if (!srNameOk(name)) return null;
  const u = await get(API + '/users/' + encodeURIComponent(name), f);
  const d = u && u.data; if (!d || !d.id) return null;
  const pbs = await get(API + '/users/' + encodeURIComponent(d.id) + '/personal-bests?embed=game,category', f);
  if (!pbs || !Array.isArray(pbs.data)) return null;
  const rows = [];
  for (const e of pbs.data) {
    const run = e && e.run; if (!run || run.level || !run.times || !(run.times.primary_t > 0)) continue;
    const p = Number(e.place) | 0; if (p < 1) continue;
    const g = e.game && e.game.data && e.game.data.names ? e.game.data.names.international : '', c = e.category && e.category.data ? e.category.data.name : '';
    rows.push({ g: clean(g, 60), c: clean(c, 40), t: Math.round(run.times.primary_t * 1000) / 1000, p, u: /^https:\/\/www\.speedrun\.com\//.test(run.weblink || '') ? String(run.weblink).slice(0, 200) : '', s: placeScore(p) });
  }
  rows.sort((a, b) => b.s - a.s || a.t - b.t);
  const keep = rows.slice(0, 60);
  const score = keep.reduce((n, r) => n + r.s, 0);
  return { name: clean(d.names && d.names.international || name, 30), country: clean(d.location && d.location.country && d.location.country.code, 8), pb: keep.map(({ g, c, t, p, u }) => ({ g, c, t, p, u })), score };
}

const DAYMS = 86400000;
export const prKey = r => String(r.g || '') + '|' + String(r.c || '');
// records choisis par l'utilisateur (max 6), dans l'ordre choisi ; vide = pas encore choisi
export const srPick = d => {
  const have = new Map((d.pb || []).map(r => [prKey(r), r]));
  return (Array.isArray(d.pick) ? d.pick : []).filter(k => have.has(k)).slice(0, 6);
};
export const srShown = d => { const k = srPick(d); return k.length ? k.map(x => (d.pb || []).find(r => prKey(r) === x)) : (d.pb || []).slice(0, 6); };
export async function saveSr(env, userId, data) {
  const cur = await env.DB.prepare('SELECT sr_data FROM users WHERE id=?').bind(userId).first();
  let old = {}; try { old = JSON.parse(cur && cur.sr_data || 'null') || {}; } catch { old = {}; }
  const nd = { c: data.country, pb: data.pb, pick: [] };
  nd.pick = srPick({ pb: data.pb, pick: old.pick });       // les choix restent valables après une mise à jour
  await env.DB.prepare('UPDATE users SET sr_data=?, sr_score=?, sr_at=?, sr_name=? WHERE id=?').bind(JSON.stringify(nd), data.score, Date.now(), data.name, userId).run();
}
export const srOf = u => { try { return JSON.parse(u.sr_data || 'null') || { pb: [] }; } catch { return { pb: [] }; } };

export async function speedrun(req, env, me, m, b, rate, isAdmin) {
  if (b === 'top' && m === 'GET') {                                       // classement : lecture D1 uniquement (aucun appel externe)
    const rs = await env.DB.prepare("SELECT pseudo, cosm, tags, role, sr_name, sr_score, sr_at, sr_data FROM users WHERE sr_state=2 AND status='active' AND privacy='public' ORDER BY sr_score DESC, id LIMIT 50").all();
    const top = rs.results.map(r => { const d = srOf(r); return { u: r.pseudo, cs: r.cosm || null, tg: r.tags || '', n: r.sr_name, s: r.sr_score, at: r.sr_at, c: d.c || '', pb: srShown(d) }; });
    return json({ top, at: Date.now() });
  }
  if (!b && m === 'PUT') {                                                // lier / délier son compte speedrun.com
    if (!(await rate(env, 'srlink:' + me.id, 5, 86400000))) return err(429, 'rate');
    let d = {}; try { d = await req.json(); } catch { /* vide */ }
    const name = String(d.name || '').trim();
    if (!name) { await env.DB.prepare("UPDATE users SET sr_name=NULL, sr_state=0, sr_data=NULL, sr_score=0, sr_at=0 WHERE id=?").bind(me.id).run(); return json({ ok: true, state: 0 }); }
    if (!srNameOk(name)) return err(400, 'bad_sr_name');
    if (isAdmin(me.pseudo)) {                                             // l'admin est validé d'office
      const data = await fetchSr(name);
      if (!data) return err(404, 'sr_not_found');
      await env.DB.prepare('UPDATE users SET sr_state=2 WHERE id=?').bind(me.id).run(); await saveSr(env, me.id, data);
      return json({ ok: true, state: 2 });
    }
    await env.DB.prepare('UPDATE users SET sr_name=?, sr_state=1, sr_data=NULL, sr_score=0, sr_at=0 WHERE id=?').bind(name, me.id).run();
    return json({ ok: true, state: 1 });
  }
  if (b === 'pick' && m === 'POST') {                                     // choisir les (au plus 6) records affichés
    const u = await env.DB.prepare('SELECT sr_state, sr_data FROM users WHERE id=?').bind(me.id).first();
    if (!u || u.sr_state !== 2) return err(409, 'not_linked');
    let d = {}; try { d = await req.json(); } catch { /* vide */ }
    const keys = Array.isArray(d.keys) ? d.keys.map(String) : [];
    const cur = srOf(u), have = new Set((cur.pb || []).map(prKey));
    const out = []; for (const k of keys) if (have.has(k) && !out.includes(k)) out.push(k);
    if (!out.length || keys.length > 6) return err(400, 'bad_pick');
    cur.pick = out;
    await env.DB.prepare('UPDATE users SET sr_data=? WHERE id=?').bind(JSON.stringify(cur), me.id).run();
    return json({ ok: true });
  }
  if (b === 'refresh' && m === 'POST') {                                  // met à jour ses propres temps (au plus une fois toutes les 30 min)
    const u = await env.DB.prepare('SELECT sr_name, sr_state, sr_at FROM users WHERE id=?').bind(me.id).first();
    if (!u || u.sr_state !== 2 || !u.sr_name) return err(409, 'not_linked');
    if (Date.now() - u.sr_at < 1800000) return json({ ok: true, at: u.sr_at, cached: true });
    if (!(await rate(env, 'srref:' + me.id, 4, 3600000))) return err(429, 'rate');
    const data = await fetchSr(u.sr_name);
    if (!data) return err(502, 'sr_unreachable');
    await saveSr(env, me.id, data);
    return json({ ok: true, at: Date.now(), score: data.score });
  }
  return null;
}
