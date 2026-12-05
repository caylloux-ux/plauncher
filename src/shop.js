// Boutique de cosmétiques + points. Tout est décidé ici (prix, possession, plafonds) : le client ne fait qu'afficher.
import { json, err } from './util.js';

export const TIERS = ['Bronze', 'Argent', 'Platine', 'Jade', 'Or', 'Galactique', 'Galactique Red', 'Galactique White', 'Starlight', 'Starlight Galactic'];
const BASE = [50, 120, 250, 450, 800, 1400, 2200, 2800, 4200, 7000];          // prix croissants = rareté croissante
const KINDS = { text: 0.6, ring: 1.0, card: 1.3, bubble: 1.1, iconf: 1.0 };      // couleur de texte, anneau de photo, cadre de profil, bulles, contour d'icône
export const TITLES = [['Curieux', 100], ['Joueur', 150], ['Explorateur', 250], ['Collectionneur', 400], ['Stratège', 600], ['Noctambule', 800], ['Légende', 1500], ['Maître des sections', 2000]];
const GICONS = 12000;                                                           // icônes de jeux sur le profil : le plus cher
export const PRICES = {};
for (const k in KINDS) BASE.forEach((b, i) => { PRICES[k + ':' + i] = Math.round(b * KINDS[k] / 10) * 10; });
TITLES.forEach((t, i) => { PRICES['title:' + i] = t[1]; });
PRICES['gicons:1'] = GICONS;
export const SLOTS = { text: 9, ring: 9, card: 9, bubble: 9, iconf: 9, title: TITLES.length - 1, gicons: 1 };
// coffres : 5 coffres, 5 classes de rareté (chaque classe = 2 niveaux de couleur). Pourcentages par coffre, somme = 100.
export const CHESTS = [                                                      // pourcentages par niveau de rareté de la boutique (Bronze ... Starlight Galactic), somme = 100
  { name: 'Coffre en bois', price: 200, w: [50, 30, 13, 5, 1.6, 0.3, 0.1, 0, 0, 0] },
  { name: 'Coffre de fer', price: 400, w: [28, 30, 22, 12, 6, 1.5, 0.4, 0.1, 0, 0] },
  { name: 'Coffre doré', price: 800, w: [10, 18, 24, 22, 14, 8, 3, 0.8, 0.2, 0] },
  { name: 'Coffre de cristal', price: 1500, w: [3, 6, 12, 18, 24, 20, 10, 5, 1.5, 0.5] },
  { name: 'Coffre cosmique', price: 2500, w: [0, 1, 3, 6, 12, 20, 25, 18, 10, 5] }];
export const CATALOG = Object.keys(PRICES).map(id => [id, PRICES[id]]);

export const parseCosm = s => { const o = {}; String(s || '').split(';').forEach(p => { const [k, v] = p.split('='); if (k in SLOTS && /^\d+$/.test(v || '') && Number(v) <= SLOTS[k]) o[k] = Number(v); }); return o; };
const dumpCosm = o => Object.keys(o).map(k => k + '=' + o[k]).join(';');
const MULT = "(CASE role WHEN 'supporter' THEN 2.0 WHEN 'helper' THEN 1.5 ELSE 1.0 END)";
export const multOf = role => role === 'supporter' ? 2 : role === 'helper' ? 1.5 : 1;
const today = () => new Date().toISOString().slice(0, 10);

// points gagnés (x2 supporter, x1.5 helper), plafonnés par jour pour éviter la triche ; une seule écriture SQL
export async function award(env, userId, base, capBase = 200) {
  if (!userId || !(base > 0)) return;
  const cur = '(CASE WHEN pday=?1 THEN ptoday ELSE 0 END)';
  const gain = `MIN(CAST(?2*${MULT} AS INTEGER), MAX(0, CAST(${capBase}*${MULT} AS INTEGER) - ${cur}))`;
  try { await env.DB.prepare(`UPDATE users SET points=points+${gain}, ptoday=${cur}+${gain}, pday=?1 WHERE id=?3 AND status='active'`).bind(today(), base, userId).run(); } catch { /* les points ne doivent jamais bloquer une action */ }
}

const hasPost = async (env, id) => !!(await env.DB.prepare("SELECT 1 x FROM posts WHERE author=? AND status='published' LIMIT 1").bind(id).first());
const INVITE_NEED = 3, INVITE_REWARD = 400, INVITE_MAX = 3;

async function inviteCount(env, me, start) {
  const r = await env.DB.prepare(`SELECT COUNT(*) n FROM follows f1 JOIN follows f2 ON f2.follower=f1.followee AND f2.followee=f1.follower AND f2.status='accepted'
    JOIN users u ON u.id=f1.followee WHERE f1.follower=?1 AND f1.status='accepted' AND u.status='active' AND u.created_at>?2
    AND NOT EXISTS (SELECT 1 FROM device_accounts d1 JOIN device_accounts d2 ON d1.device=d2.device WHERE d1.user_id=?1 AND d2.user_id=u.id)`).bind(me.id, start).first();
  return r ? r.n : 0;
}

export async function shop(req, env, me, m, b, c, isAdmin) {
  const body = async () => { try { return await req.json(); } catch { return {}; } };
  if (b === 'buy' || b === 'equip' || b === 'invite' || b === 'chest') {
    if (m !== 'POST') return null;
  }
  const row = await env.DB.prepare('SELECT points,cosm,invite_start,invite_done,role FROM users WHERE id=?').bind(me.id).first();
  if (!row) return err(404, 'not_found');
  if (!b && m === 'GET') {
    let { points, invite_start: istart, invite_done: idone } = row, count = 0, gained = 0;
    if (istart > 0) {
      count = await inviteCount(env, me, istart);
      if (count >= INVITE_NEED) {                                           // quête terminée : récompense versée une seule fois
        gained = Math.round(INVITE_REWARD * multOf(row.role));
        const r = await env.DB.prepare('UPDATE users SET points=points+?1, invite_start=0, invite_done=invite_done+1 WHERE id=?2 AND invite_start=?3').bind(gained, me.id, istart).run();
        if (r.meta && r.meta.changes === 0) gained = 0; else { points += gained; idone += 1; istart = 0; }
      }
    }
    const owned = (await env.DB.prepare('SELECT item FROM owned WHERE user=?').bind(me.id).all()).results.map(x => x.item);
    return json({ points, owned, equipped: row.cosm || '', admin: !!isAdmin, mult: multOf(row.role), gained,
      invite: { active: istart > 0, count, need: INVITE_NEED, done: idone, max: INVITE_MAX, reward: Math.round(INVITE_REWARD * multOf(row.role)) },
      catalog: CATALOG, titles: TITLES.map(t => t[0]), tiers: TIERS });
  }
  const d = await body();
  if (b === 'buy') {
    const id = String(d.id || ''), price = PRICES[id];
    if (price === undefined) return err(400, 'bad_item');
    if (await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(me.id, id).first()) return err(409, 'owned');
    if (id === 'gicons:1' && !(await hasPost(env, me.id))) return err(403, 'need_post');
    if (!isAdmin) {                                                          // l'admin a des points infinis : il paie « pour de faux » (les prix restent visibles)
      if (row.points < price) return err(402, 'not_enough');
      const r = await env.DB.prepare('UPDATE users SET points=points-?1 WHERE id=?2 AND points>=?1').bind(price, me.id).run();
      if (r.meta && r.meta.changes === 0) return err(402, 'not_enough');
    }
    const ins = await env.DB.prepare('INSERT OR IGNORE INTO owned(user,item,at) VALUES(?,?,?)').bind(me.id, id, Date.now()).run();
    if (ins.meta && ins.meta.changes === 0) { if (!isAdmin) await env.DB.prepare('UPDATE users SET points=points+? WHERE id=?').bind(price, me.id).run(); return err(409, 'owned'); }
    return json({ ok: true, points: isAdmin ? row.points : row.points - price });
  }
  if (b === 'equip') {
    const slot = String(d.slot || '');
    if (!(slot in SLOTS)) return err(400, 'bad_slot');
    const cur = parseCosm(row.cosm);
    if (d.value === null || d.value === -1) delete cur[slot];
    else {
      const v = Number(d.value);
      if (!Number.isInteger(v) || v < 0 || v > SLOTS[slot]) return err(400, 'bad_item');
      const id = slot + ':' + v;
      if (!(id in PRICES)) return err(400, 'bad_item');
      if (!(await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(me.id, id).first())) return err(403, 'not_owned');
      if (slot === 'gicons' && !(await hasPost(env, me.id))) return err(403, 'need_post');
      cur[slot] = v;
    }
    const s = dumpCosm(cur);
    await env.DB.prepare('UPDATE users SET cosm=? WHERE id=?').bind(s || null, me.id).run();
    return json({ ok: true, equipped: s });
  }
  if (b === 'chest') {                                                      // ouverture d'un coffre : tirage côté serveur, 1 objet
    const ci = Number(d.c);
    if (!Number.isInteger(ci) || ci < 0 || ci >= CHESTS.length) return err(400, 'bad_chest');
    const ch = CHESTS[ci];
    if (!isAdmin) {
      const r = await env.DB.prepare('UPDATE users SET points=points-?1 WHERE id=?2 AND points>=?1').bind(ch.price, me.id).run();
      if (r.meta && r.meta.changes === 0) return err(402, 'not_enough');
    }
    const rnd = () => crypto.getRandomValues(new Uint32Array(1))[0] / 4294967296;
    let x = rnd() * 100, cls = 0;
    for (let i = 0; i < 10; i++) { cls = i; if (x < ch.w[i]) break; x -= ch.w[i]; }
    if (ch.w[cls] === 0) cls = ch.w.findIndex(v => v > 0);
    const ow = new Set((await env.DB.prepare('SELECT item FROM owned WHERE user=?').bind(me.id).all()).results.map(r => r.item));
    const pool = [];
    for (const k of Object.keys(KINDS)) pool.push(k + ':' + cls);
    const fresh = pool.filter(i => !ow.has(i)), pick = (fresh.length ? fresh : pool)[Math.floor(rnd() * (fresh.length ? fresh.length : pool.length))];
    let refund = 0;
    if (ow.has(pick)) refund = Math.round(PRICES[pick] * 0.4);
    else await env.DB.prepare('INSERT OR IGNORE INTO owned(user,item,at) VALUES(?,?,?)').bind(me.id, pick, Date.now()).run();
    if (refund > 0 && !isAdmin) await env.DB.prepare('UPDATE users SET points=points+? WHERE id=?').bind(refund, me.id).run();
    const now = await env.DB.prepare('SELECT points FROM users WHERE id=?').bind(me.id).first();
    return json({ ok: true, id: pick, cls, refund, points: now ? now.points : 0 });
  }
  if (b === 'invite') {                                                     // active la quête « inviter des amis »
    if (row.invite_start > 0) return json({ ok: true });
    if (row.invite_done >= INVITE_MAX) return err(409, 'invite_max');
    await env.DB.prepare('UPDATE users SET invite_start=? WHERE id=?').bind(Date.now(), me.id).run();
    return json({ ok: true });
  }
  return null;
}
