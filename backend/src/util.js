const enc = new TextEncoder();

export function json(obj, status = 200, extra) {
  return new Response(JSON.stringify(obj), { status, headers: Object.assign({ 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store', 'x-content-type-options': 'nosniff', 'referrer-policy': 'no-referrer', 'strict-transport-security': 'max-age=31536000', 'content-security-policy': "default-src 'none'" }, extra || {}) });
}
export const err = (status, code, extra) => json(Object.assign({ error: code }, extra || {}), status);

export function b64u(buf) {
  const a = new Uint8Array(buf); let s = '';
  for (const x of a) s += String.fromCharCode(x);
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}
export function unb64u(s) {
  s = s.replace(/-/g, '+').replace(/_/g, '/'); while (s.length % 4) s += '=';
  const b = atob(s), a = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) a[i] = b.charCodeAt(i); return a;
}
export function rnd(n) { return crypto.getRandomValues(new Uint8Array(n)); }
export function token() { return b64u(rnd(32)); }
export async function sha256hex(s) {
  const d = await crypto.subtle.digest('SHA-256', enc.encode(s));
  return [...new Uint8Array(d)].map(b => b.toString(16).padStart(2, '0')).join('');
}
// PBKDF2-SHA256 ; 100 000 itérations = maximum accepté par Workers.
let ITER = 100000;
export function setIter(n) { n = Number(n); if (n >= 1000 && n <= 100000) ITER = n; }
export async function hashPassword(password, saltB64, pepper) {
  const salt = saltB64 ? unb64u(saltB64) : rnd(16);
  const key = await crypto.subtle.importKey('raw', enc.encode(password + (pepper || '')), 'PBKDF2', false, ['deriveBits']);
  const bits = await crypto.subtle.deriveBits({ name: 'PBKDF2', salt, iterations: ITER, hash: 'SHA-256' }, key, 256);
  return { hash: b64u(bits), salt: b64u(salt) };
}
export function safeEq(a, b) {
  a = String(a); b = String(b); let d = a.length ^ b.length;
  for (let i = 0; i < Math.max(a.length, b.length); i++) d |= (a.charCodeAt(i) || 0) ^ (b.charCodeAt(i) || 0);
  return d === 0;
}
// Pseudo : 3-20 caractères, clé canonique sans casse/accents/séparateurs (évite Jean_1 vs jean1)
export function pseudoOk(p) { return typeof p === 'string' && /^[A-Za-z0-9_.\-]{3,20}$/.test(p); }
export function pseudoKey(p) { return String(p).toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[._\-]/g, '').replace(/l/g, '1').replace(/[o]/g, '0'); }

// TOTP RFC 6238 (SHA-1, 6 chiffres, pas 30 s)
function b32(s) {
  const A = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '', out = [];
  for (const c of s.replace(/=+$/, '').toUpperCase().replace(/\s/g, '')) { const v = A.indexOf(c); if (v < 0) throw new Error('b32'); bits += v.toString(2).padStart(5, '0'); }
  for (let i = 0; i + 8 <= bits.length; i += 8) out.push(parseInt(bits.substr(i, 8), 2));
  return new Uint8Array(out);
}
export async function totp(secretB32, step) {
  const key = await crypto.subtle.importKey('raw', b32(secretB32), { name: 'HMAC', hash: 'SHA-1' }, false, ['sign']);
  const msg = new Uint8Array(8); let c = step; for (let i = 7; i >= 0; i--) { msg[i] = c & 0xff; c = Math.floor(c / 256); }
  const h = new Uint8Array(await crypto.subtle.sign('HMAC', key, msg));
  const o = h[19] & 15;
  const v = ((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000;
  return String(v).padStart(6, '0');
}
// retourne le pas valide (fenêtre ±1) ou -1
export async function totpCheck(secretB32, code, nowMs) {
  const st = Math.floor(nowMs / 30000);
  for (const d of [0, -1, 1]) if (safeEq(await totp(secretB32, st + d), String(code))) return st + d;
  return -1;
}
