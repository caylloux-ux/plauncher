// Échanges et dons entre deux joueurs, depuis les messages privés. Tout est vérifié ici.
import { json, err } from './util.js';
import { PRICES, parseCosm } from './shop.js';

const LIFE = 60000;                                  // 1 minute pour conclure
const MAXI = 12;
const now = () => Date.now();
const items = s => { try { const a = JSON.parse(s || '[]'); return Array.isArray(a) ? a.filter(x => typeof x === 'string' && x in PRICES && x !== 'gicons:1') : []; } catch { return []; } };
const sys = (env, a, b, text) => env.DB.prepare('INSERT INTO dm_msgs(a,b,sender,body,media_key,created_at) VALUES(?,?,0,?,NULL,?)').bind(a, b, text, now()).run();

async function ending(env, t, state, text) {         // un seul gagnant grâce à la condition sur l'état
  const r = await env.DB.prepare("UPDATE trades SET state=?1 WHERE id=?2 AND state IN ('req','active')").bind(state, t.id).run();
  if (r.meta && r.meta.changes > 0 && text) await sys(env, t.a, t.b, text);
}

function view(t, me) {
  const mineA = t.a === me.id;
  const t0 = t.state === 'req' ? t.created_at : t.started_at;
  return { id: t.id, state: t.state, left: Math.max(0, LIFE - (now() - t0)), init: t.init === me.id,
    my_pts: mineA ? t.a_pts : t.b_pts, their_pts: mineA ? t.b_pts : t.a_pts,
    my_items: items(mineA ? t.a_items : t.b_items), their_items: items(mineA ? t.b_items : t.a_items),
    my_ok: !!(mineA ? t.a_ok : t.b_ok), their_ok: !!(mineA ? t.b_ok : t.a_ok) };
}

// échange en cours avec ce joueur (expire tout seul au bout d'une minute) — appelé par le GET des messages
export async function tradeState(env, me, peer) {
  const a = Math.min(me.id, peer.id), b = Math.max(me.id, peer.id);
  const t = await env.DB.prepare("SELECT * FROM trades WHERE a=? AND b=? AND state IN ('req','active') ORDER BY id DESC LIMIT 1").bind(a, b).first();
  if (!t) return null;
  const t0 = t.state === 'req' ? t.created_at : t.started_at;
  if (now() - t0 > LIFE) { await ending(env, t, 'cancel', '⏱ Échange expiré (1 minute écoulée).'); return null; }
  return view(t, me);
}

export async function trade(req, env, me, peer, act, isAdmin, canMessage, rate) {
  let d = {}; try { d = await req.json(); } catch { /* corps vide */ }
  const a = Math.min(me.id, peer.id), b = Math.max(me.id, peer.id), mineA = me.id === a;
  const adm = u => isAdmin(u.pseudo);

  if (act === 'give') {                                                    // don de points, immédiat
    if (!(await canMessage(env, me, peer))) return err(403, 'cannot_message');
    if (!(await rate(env, 'give:' + me.id, 20, 60000))) return err(429, 'rate');
    const n = Math.floor(Number(d.pts));
    if (!(n >= 1) || n > 1000000) return err(400, 'bad_amount');
    if (!adm(me)) {
      const r = await env.DB.prepare('UPDATE users SET points=points-?1 WHERE id=?2 AND points>=?1').bind(n, me.id).run();
      if (r.meta && r.meta.changes === 0) return err(402, 'not_enough');
    }
    await env.DB.prepare('UPDATE users SET points=points+? WHERE id=?').bind(n, peer.id).run();
    await sys(env, a, b, '🎁 ' + me.pseudo + ' a donné ' + n + ' points à ' + peer.pseudo + '.');
    return json({ ok: true });
  }

  const cur = await tradeState(env, me, peer);
  if (act === 'start') {
    if (cur) return err(409, 'already');
    if (!(await canMessage(env, me, peer))) return err(403, 'cannot_message');
    if (!(await rate(env, 'trade:' + me.id, 10, 60000))) return err(429, 'rate');
    await env.DB.prepare('INSERT INTO trades(a,b,init,state,created_at) VALUES(?,?,?,?,?)').bind(a, b, me.id, 'req', now()).run();
    await sys(env, a, b, '💱 ' + me.pseudo + ' propose un échange. ' + peer.pseudo + ' a 1 minute : tapez /accept.');
    return json({ ok: true, trade: await tradeState(env, me, peer) });
  }
  if (!cur) return err(404, 'no_trade');
  const t = await env.DB.prepare('SELECT * FROM trades WHERE id=?').bind(cur.id).first();

  if (act === 'cancel') { await ending(env, t, 'cancel', '❌ Échange annulé par ' + me.pseudo + '.'); return json({ ok: true, trade: null }); }
  if (act === 'accept') {
    if (t.state !== 'req' || t.init === me.id) return err(409, 'bad_state');
    await env.DB.prepare("UPDATE trades SET state='active', started_at=? WHERE id=? AND state='req'").bind(now(), t.id).run();
    await sys(env, a, b, '✅ ' + me.pseudo + ' a accepté. Vous avez 1 minute pour composer l\'échange.');
    return json({ ok: true, trade: await tradeState(env, me, peer) });
  }
  if (t.state !== 'active') return err(409, 'bad_state');

  if (act === 'offer') {                                                   // mon côté : points + cosmétiques ; réinitialise les deux validations
    const pts = Math.max(0, Math.min(1000000, Math.floor(Number(d.pts)) || 0));
    const want = [...new Set((Array.isArray(d.items) ? d.items : []).map(String))].filter(x => x in PRICES && x !== 'gicons:1').slice(0, MAXI);
    for (const id of want) {
      if (!(await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(me.id, id).first())) return err(403, 'not_owned');
      if (await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(peer.id, id).first()) return err(409, 'peer_owns');
    }
    if (pts > 0 && !adm(me)) {
      const r = await env.DB.prepare('SELECT points FROM users WHERE id=?').bind(me.id).first();
      if (!r || r.points < pts) return err(402, 'not_enough');
    }
    const q = mineA ? 'UPDATE trades SET a_pts=?1, a_items=?2, a_ok=0, b_ok=0 WHERE id=?3 AND state=\'active\'' : 'UPDATE trades SET b_pts=?1, b_items=?2, a_ok=0, b_ok=0 WHERE id=?3 AND state=\'active\'';
    await env.DB.prepare(q).bind(pts, JSON.stringify(want), t.id).run();
    return json({ ok: true, trade: await tradeState(env, me, peer) });
  }
  if (act === 'confirm') {
    await env.DB.prepare(mineA ? "UPDATE trades SET a_ok=1 WHERE id=? AND state='active'" : "UPDATE trades SET b_ok=1 WHERE id=? AND state='active'").bind(t.id).run();
    const f = await env.DB.prepare('SELECT * FROM trades WHERE id=?').bind(t.id).first();
    if (!(f.a_ok && f.b_ok)) return json({ ok: true, trade: view(f, me) });
    const claim = await env.DB.prepare("UPDATE trades SET state='done' WHERE id=? AND state='active' AND a_ok=1 AND b_ok=1").bind(t.id).run();
    if (!(claim.meta && claim.meta.changes > 0)) return json({ ok: true, trade: null });
    const ua = mineA ? me : peer, ub = mineA ? peer : me;
    const fail = async why => { await env.DB.prepare("UPDATE trades SET state='cancel' WHERE id=?").bind(t.id).run(); await sys(env, a, b, '⚠ Échange impossible : ' + why + '.'); return err(409, 'trade_failed'); };
    const give = [[ua, ub, f.a_pts, items(f.a_items)], [ub, ua, f.b_pts, items(f.b_items)]];
    for (const [from, to, , its] of give) for (const id of its) {
      if (!(await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(from.id, id).first())) return fail(from.pseudo + ' ne possède plus un objet');
      if (await env.DB.prepare('SELECT 1 x FROM owned WHERE user=? AND item=?').bind(to.id, id).first()) return fail(to.pseudo + ' possède déjà un objet');
    }
    const paid = [];
    for (const [from, , pts] of give) {                                    // retire les points d'abord (garde anti-solde négatif)
      if (pts > 0 && !adm(from)) {
        const r = await env.DB.prepare('UPDATE users SET points=points-?1 WHERE id=?2 AND points>=?1').bind(pts, from.id).run();
        if (r.meta && r.meta.changes === 0) { for (const [id, p] of paid) await env.DB.prepare('UPDATE users SET points=points+? WHERE id=?').bind(p, id).run(); return fail('solde insuffisant pour ' + from.pseudo); }
        paid.push([from.id, pts]);
      }
    }
    const st = [];
    for (const [from, to, pts, its] of give) {
      if (pts > 0) st.push(env.DB.prepare('UPDATE users SET points=points+? WHERE id=?').bind(pts, to.id));
      const eq = parseCosm((await env.DB.prepare('SELECT cosm FROM users WHERE id=?').bind(from.id).first() || {}).cosm); let ch = false;
      for (const id of its) {
        const [slot, v] = id.split(':'); if (eq[slot] === Number(v)) { delete eq[slot]; ch = true; }
        st.push(env.DB.prepare('DELETE FROM owned WHERE user=? AND item=?').bind(from.id, id));
        st.push(env.DB.prepare('INSERT OR IGNORE INTO owned(user,item,at) VALUES(?,?,?)').bind(to.id, id, now()));
      }
      if (ch) st.push(env.DB.prepare('UPDATE users SET cosm=? WHERE id=?').bind(Object.keys(eq).map(k => k + '=' + eq[k]).join(';') || null, from.id));
    }
    if (st.length) await env.DB.batch(st);
    await sys(env, a, b, '🤝 Échange terminé !');
    return json({ ok: true, trade: null, done: true });
  }
  return err(400, 'bad_action');
}
