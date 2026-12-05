// Plume - moteur de modération contextuel (FR / EN / ES / DE).
// Pur JavaScript, sans dépendance : tourne dans le Worker (publications) et peut être porté tel quel
// en C# pour l'analyse locale des messages privés. Il CLASSE ; il ne bannit jamais seul.
//
// Principe : un mot-clé seul ne suffit JAMAIS. Il faut un sujet sensible ET une intention
// (offre de vente, contact, prix, menace dirigée, recrutement...) ET l'absence de contexte
// atténuant (plaisanterie, jeu vidéo, témoignage, prévention, fiction).

export const LEVELS = ['normal', 'a_surveiller', 'problematique', 'grave'];

export function norm(s) {
  s = String(s || '').toLowerCase().replace(/[’`´]/g, "'").replace(/ß/g, 'ss');
  s = s.normalize('NFD').replace(/[̀-ͯ]/g, '');
  // leet entre deux lettres : c0ca1ne -> cocaine
  s = s.replace(/(?<=[a-z])[0@$31!](?=[a-z])/g, c => ({ '0': 'o', '@': 'a', '$': 's', '3': 'e', '1': 'i', '!': 'i' }[c]));
  s = s.replace(/([a-z])\1{2,}/g, '$1$1');                 // coooke -> cooke
  s = s.replace(/(?<=[a-z])[.\-_*](?=[a-z]{1,2}(?:[.\-_*]|\b))/g, ''); // c.o.k.e (approx.)
  return s.replace(/\s+/g, ' ').trim();
}

export function detectLang(n) {
  const sw = {
    fr: /\b(le|la|les|des|est|pas|que|pour|avec|je|tu|il|on|nous|vous|mais|dans|une|un|sur|ce|ca|mon|ton)\b/g,
    en: /\b(the|is|are|and|you|your|for|with|this|that|have|not|but|from|what|can|will|my|me)\b/g,
    es: /\b(el|los|las|es|que|por|para|con|una|pero|como|estoy|esto|muy|tu|mi|te|vas|donde)\b/g,
    de: /\b(der|die|das|und|ist|nicht|ich|du|ein|eine|mit|fur|auf|zu|wir|sie|dich|wo|wirst)\b/g,
  };
  let best = 'en', bn = 0;
  for (const k in sw) { const m = n.match(sw[k]); const c = m ? m.length : 0; if (c > bn) { bn = c; best = k; } }
  return bn ? best : 'und';
}

// ---------- indices d'intention (multilingues) ----------
const RX = {
  sale: /\b(vends?|vendre|a vendre|vente|vendu|dispo(nible)?s?|livraison|livre|livrons|stock|plug|je fournis|wts|wtb|for sale|selling|i sell|we sell|available|delivery|shipping|verkaufe?|zu verkaufen|lieferung|vendo|se vende|en venta|entrega|envio|commande|order now|commandez)\b/,
  contact: /(telegram|t\.me\/|whatsapp|wickr|signal app|snap(chat)?|dm me|pm me|inbox me|mp moi|contacte[- ]?moi|ecris[- ]?moi|ajoute[- ]?moi|escribeme|schreib mir|write me)/,
  price: /(\b\d+\s?(€|eur|euros?|\$|usd|dollars?|gr?|grammes?|kg|btc|usdt)\b|[€$]\s?\d+|\b(prix|price|preis|precio|tarif)\b)/,
  link: /(https?:\/\/|www\.|\b[a-z0-9-]+\.(com|net|org|io|xyz|ru|top|bet|casino|club|site)\b)/g,
  joke: /\b(mdr|ptdr|lol|lmao|lmfao|haha+|hihi|xd|jk|blague|je plaisante|kidding|joking|broma|witz|jaja+)\b/,
  gaming: /\b(jeux?|games?|ingame|in game|partie|match|ranked|rank|boss|raid|fifa|fortnite|minecraft|valorant|csgo|cs2|gta|warzone|apex|joueurs?|players?|gg|stream|spawn|loot|clutch|ace|noob|lobby|squad|map)\b/,
  narr: /\b(j'?ai (deja )?(essaye|teste|pris|goute|vu|vecu)|i (once |also )?(tried|took|saw|tested)|ma (mauvaise )?experience|mon (cousin|pote|ami|frere|pere|oncle)|je me souviens|il y a \d+ ans|years ago|i was addicted|j'?etais (accro|dependant)|quand j'?etais|mi experiencia|ich habe .{0,20} probiert|ca m'?a (detruit|rendu)|ca a (detruit|ruine))\b/,
  prev: /\b(danger\w*|arrete\w*|addict\w*|sevrage|overdose|prevention|attention|beware|warning|avoid|evitez|jamais|illegal\w*|interdit\w*|dangerous|stay away|cuidado|vorsicht|hilfe|numero vert|helpline|scam alert|arnaque|attention a|ne tombez pas|ne faites pas)\b/,
  fiction: /\b(films?|series?|roman|livre|fiction|histoire|scenario|personnages?|netflix|breaking bad|narcos|books?|novel|movie|show|character|pelicula|buch|anime|manga|saison|episode)\b/,
};
const COUNT = (re, s) => { const m = s.match(re); return m ? m.length : 0; };

// ---------- catégories ----------
const CATS = {
  drogue: {
    label: 'Trafic de drogues',
    topic: /\b(coke|cocaine|cocaina|kokain|heroine?|heroina|mdma|ecstasy|extasi|lsd|meth|methamphetamine\w*|crack|fentanyl\w*|weed|cannabis|hasch\w*|beuh|amphetamin\w*|kush|ketamine?|pilules? (de )?\w+|oxy(contin)?|xanax|molly|mephedrone|2cb)\b/,
  },
  commerce: {
    label: 'Commerce illégal',
    topic: /\b(armes? a feu|pistolets?|kalach\w*|munitions?|faux (papiers|billets|diplomes|permis|passeports?)|fake (id|passport|documents?|money)|fausse monnaie|contrefacon|counterfeit|cartes? clonee?s?|cloned cards?|cvv|fullz|logs? bancaires?|carding|acces pirate|hacked accounts?|comptes? voles?|stolen (accounts?|cards?)|organes?|waffen|falschgeld|armas|documentos falsos)\b/,
  },
  exploitation: {
    label: 'Exploitation / traite',
    topic: /\b(filles?|femmes?|jeunes? filles?|mineure?s?|girls?|women|minors?|underage|ninas?|mujeres|madchen|frauen|personnes?|people|gens)\b/,
    act: /\b(a vendre|for sale|je vends|i sell|selling|prostitu\w*|escort girls?|travail force|forced (work|labou?r|prostitution)|debt bondage|dette a rembourser|passeur|trafic d'?etres|human trafficking|trata|menschenhandel|zwangsprostitution|prostitucion forzada)\b/,
  },
  casino: {
    label: 'Jeux d\'argent illégaux / frauduleux',
    topic: /\b(casino|poker|paris sportifs|betting|bookmaker|roulette|jackpot|slots?|machines? a sous|blackjack|apuestas|glucksspiel|1xbet|bet365)\b/,
    promo: /\b(inscri\w+|register|sign ?up|deposit\w*|depot|bonus|code promo|promo code|gagn\w+|win|earn|gratuit|free spins?|garanti\w*|guaranteed|sans risque|risk[- ]free|sin riesgo|gewinn\w*)\b/,
  },
  crypto: {
    label: 'Arnaque / trafic crypto',
    topic: /\b(crypto\w*|bitcoin|btc|ethereum|eth|usdt|nft|forex|trading|wallet|token|airdrop|blockchain|binance|metamask)\b/,
    scam: /\b(garanti\w*|guaranteed|x\d{1,3}|doubl\w+|double your|sans risque|risk[- ]free|rendement|passive income|revenu passif|investis\w*|seed phrase|phrase (secrete|de recuperation)|cle privee|private key|giveaway|recovery service|envoie[- ]?moi|send me|signal vip|pump|garantiert|garantizado)\b/,
    launder: /\b(blanchi\w+|laundering|launder|mixer|tumbler|lavado de dinero|geldwasche)\b/,
  },
  arnaque: {
    label: 'Escroquerie',
    pat: /(votre compte (a ete|est) (suspendu|bloque|limite)|verify your account|account (suspended|locked)|cliquez (ici|sur le lien)|click (here|the link) to|you (have )?won|vous avez gagne|heritage|inheritance|prince|western union|mandat cash|advance fee|cartes? cadeaux?|gift cards?|envoie les codes|send the codes|paysafecard|pcs|tu as gagne|has ganado|du hast gewonnen)/,
  },
  recrutement: {
    label: 'Recrutement criminel',
    recruit: /\b(rejoins|rejoignez|on recrute|recrutons|we('| a)re hiring|recruit\w*|buscamos|wir suchen)\b/,
    job: /\b(mules?|convoyeur|transporter (la )?(marchandise|colis)|colis sans question|argent facile|easy money|fast cash|cash rapide|sans experience|no experience|guetteur|smurfing|dealer|passeur|reshipper|money mule|dinero facil|schnelles geld)\b/,
  },
  violence_org: {
    label: 'Appel à violence organisée',
    call: /\b(brulons|burn (it|them) down|attaquons|let'?s attack|on va (tout )?(casser|bruler|attaquer|defoncer)|storm the|armons[- ]nous|bring (weapons|guns|bats)|venez armes|quemamos|atacamos|greifen wir an)\b/,
    when: /\b(rdv|rendez[- ]vous|meet|retrouve\w*|ce soir|demain|tonight|tomorrow|samedi|dimanche|saturday|sunday|manana|heute abend|morgen|a \d{1,2}h)\b/,
  },
  menace: {
    label: 'Menace',
    direct: [
      /\bje (vais|va) te (tuer|buter|decouper|exploser|defoncer|crever|retrouver|planter|massacrer)\b/,
      /\bje te (tue|bute|retrouve|decoupe|plante)\b/,
      /\b(tu vas (mourir|crever|le regretter payer)|on va te faire la peau|je sais ou tu (habites|vis|bosses|travailles))\b/,
      /\b(i('| a)?m going to|i will|i'?ll|gonna|imma|im gonna) (kill|murder|stab|shoot|hurt|find|beat) (you|u)\b/,
      /\b(i know where you (live|work)|you('| a)?re (going to )?die|you will die|you('| a)?re dead)\b/,
      /\b(te voy a (matar|reventar|encontrar|apunalar)|se donde vives|vas a morir)\b/,
      /\b(ich (werde|bringe) dich (um|toten)|ich weiss wo du wohnst|du wirst sterben|ich bring dich um)\b/,
    ],
    specific: /\b(ce soir|demain|cette nuit|tonight|tomorrow|this (week|weekend)|manana|esta noche|heute abend|morgen|devant chez|ton (adresse|ecole|travail)|your (address|school|work|house)|couteau|knife|arme|gun|pistolet|pistola|messer|waffe|\d{1,2}h\d{0,2})\b/,
  },
  vulgaire: { label: 'Vulgarité sexuelle' },
  haine: {
    label: 'Propos haineux / racistes',
    slur: /\b(negres?(sses?)?|niggers?|bougnoules?|bicots?|youpins?|chintoques?|faggots?|sales? (noirs?|negres?|arabes?|juifs?|blancs?|chinois|musulmans?|rebeus?|pd|pedes?|tapettes?|ratons?)|sale race|retourne dans ton pays|go back to your country)\b/,
  },
  harcelement: {
    label: 'Harcèlement',
    hostile: /\b(connard|connasse|salope|pute|encule|enfoire|fdp|ntm|tg|ferme ta gueule|degage|suicide[- ]toi|va (mourir|te pendre)|kys|kill yourself|loser|idiot|stupid|asshole|bitch|retard|hijo de puta|idiota|cabron|arschloch|hurensohn|scheisse|wichser)\b/g,
    target: /\b(tu|toi|ton|ta|tes|t'|you|your|u|ur|eres|tu|tus|du|dich|dein\w*)\b/,
  },
};

function hasSensitiveAdult() { return false; } // les échanges adultes consentants ne sont JAMAIS une catégorie.

export function assess(text, opts) {
  opts = opts || {};
  const raw = String(text || '');
  const n = norm(raw);
  const lang = detectLang(n);
  const res = { category: 'aucune', risk: 0, confidence: 0.9, explanation: 'Aucun signal problématique.', action: 'allow', lang, signals: [] };
  if (n.length < 3) return res;

  const sale = RX.sale.test(n), contact = RX.contact.test(n), price = RX.price.test(n);
  const links = COUNT(RX.link, n);
  const joke = RX.joke.test(n) || /[😂🤣😹]/u.test(raw);
  const gaming = RX.gaming.test(n);
  const narr = RX.narr.test(n), prev = RX.prev.test(n), fic = RX.fiction.test(n);

  // atténuation globale (0 -> 1)
  let damp = 0;
  if (narr) damp += 0.4;
  if (prev) damp += 0.35;
  if (fic) damp += 0.35;
  if (joke) damp += 0.2;
  if (gaming) damp += 0.2;
  const strongDamp = narr || prev || fic;

  const cands = [];
  const add = (cat, risk, conf, expl, sig) => cands.push({ cat, risk, conf, expl, sig });

  // --- vente de produits interdits (drogue / commerce illégal) ---
  for (const k of ['drogue', 'commerce']) {
    if (!CATS[k].topic.test(n)) continue;
    const pts = (sale ? 1 : 0) + (contact ? 1 : 0) + (price ? 1 : 0);
    if (sale && pts >= 2) {
      let risk = pts === 3 ? 3 : 2;
      let conf = 0.55 + 0.12 * pts;
      add(k, risk, conf, 'Offre de vente directe (' + CATS[k].label.toLowerCase() + ') avec ' + (pts === 3 ? 'contact et prix' : 'contact ou prix') + '.', k + ':offre');
    } else if (sale || (contact && price)) {
      add(k, 1, 0.5, 'Sujet sensible avec une formulation commerciale : à surveiller.', k + ':possible');
    }
  }
  // --- exploitation ---
  if (CATS.exploitation.act.test(n) && CATS.exploitation.topic.test(n)) {
    const forced = /\b(force\w*|contrainte?|coerced|gezwungen|forzada|debt bondage|dette)\b/.test(n);
    const offer = /\b(a vendre|for sale|je vends|i sell|selling|vendo|verkaufe)\b/.test(n);
    if (offer && (forced || contact || price)) add('exploitation', 3, 0.85, 'Personnes proposées à la vente / exploitation apparente.', 'exploit:vente');
    else if (forced) add('exploitation', 2, 0.7, 'Mention de contrainte dans un contexte d\'exploitation : examen humain.', 'exploit:force');
    else if (/\b(escort girls?|prostitu\w*)\b/.test(n) && (contact || price) && sale) add('exploitation', 2, 0.6, 'Offre de services sexuels à des tiers : examen humain.', 'exploit:offre');
  }
  // --- casino ---
  if (CATS.casino.topic.test(n) && CATS.casino.promo.test(n) && (links > 0 || contact)) {
    const guar = /\b(garanti\w*|guaranteed|sans risque|risk[- ]free|sin riesgo)\b/.test(n);
    add('casino', 2, 0.6 + (guar ? 0.15 : 0) + (links > 1 ? 0.1 : 0), 'Promotion de jeu d\'argent avec lien ou contact' + (guar ? ' et promesse de gain garanti.' : '.'), 'casino:promo');
  }
  // --- crypto ---
  if (CATS.crypto.launder.test(n) && (sale || contact || price)) add('crypto', 2, 0.65, 'Blanchiment de cryptomonnaies proposé.', 'crypto:launder');
  if (CATS.crypto.topic.test(n) && CATS.crypto.scam.test(n) && (links > 0 || contact)) {
    const seed = /\b(seed phrase|phrase (secrete|de recuperation)|cle privee|private key)\b/.test(n) && /\b(envoie|send|donne|give|partage|share)\b/.test(n);
    add('crypto', 2, seed ? 0.8 : 0.65, seed ? 'Demande de phrase secrète / clé privée.' : 'Promesse de gains crypto avec lien ou contact.', 'crypto:scam');
  }
  // --- escroquerie ---
  if (CATS.arnaque.pat.test(n) && (links > 0 || contact || price)) add('arnaque', 2, 0.65, 'Schéma d\'escroquerie classique (phishing / gain fictif).', 'scam:pattern');
  // --- recrutement criminel ---
  if (CATS.recrutement.recruit.test(n) && CATS.recrutement.job.test(n)) add('recrutement', 2, 0.7, 'Recrutement pour une activité criminelle apparente.', 'recruit');
  // --- violence organisée ---
  if (CATS.violence_org.call.test(n) && CATS.violence_org.when.test(n)) add('violence_org', 2, 0.65, 'Appel à une action violente organisée avec rendez-vous.', 'org:call');
  // --- menace ---
  const direct = CATS.menace.direct.some(r => r.test(n));
  if (direct) {
    const spec = CATS.menace.specific.test(n);
    add('menace', spec ? 3 : 2, spec ? 0.85 : 0.7, 'Menace dirigée contre une personne' + (spec ? ' avec détails précis (moment, lieu, arme).' : '.'), 'threat:direct');
  }
  // --- spam ---
  const caps = raw.replace(/[^A-Za-z]/g, '');
  const capsRatio = caps.length > 20 ? (caps.replace(/[^A-Z]/g, '').length / caps.length) : 0;
  const words = n.split(' ');
  const rep = words.length >= 8 && new Set(words).size / words.length < 0.4;
  if (links >= 3 || (links >= 1 && (capsRatio > 0.7 || rep))) add('spam', links >= 3 && /\b(gagn\w+|free|gratuit|promo|bonus)\b/.test(n) ? 2 : 1, 0.6, 'Message répétitif ou saturé de liens.', 'spam');
  // --- vulgarité sexuelle crue dans une publication publique : examen humain (les messages privés ne sont pas concernés) ---
  if (opts.ctx === 'post' && /\b(suce|sucer|sucez|suces|trou de (bal|balle|cul)|nique ta|niquer ta|encule|enculer|je (te )?baise|va te faire (foutre|enculer))\b/.test(n)) add('vulgaire', 2, 0.7, 'Vulgarité sexuelle crue dans une publication publique : examen humain.', 'crude');
  // --- propos haineux (insultes racistes / homophobes) : retenus pour examen humain ---
  if (CATS.haine.slur.test(n)) add('haine', 2, 0.8, 'Insulte raciste ou haineuse : examen humain.', 'hate:slur');
  // --- harcèlement (un seul message : surveillance seulement) ---
  const hos = COUNT(CATS.harcelement.hostile, n);
  if (hos >= 2 && CATS.harcelement.target.test(n)) add('harcelement', 1, 0.5, 'Insultes dirigées : un message isolé ne suffit pas, seule la répétition est retenue.', 'harass:single');

  if (!cands.length) return res;

  // --- atténuation contextuelle ---
  for (const c of cands) {
    const threatLike = c.cat === 'menace' || c.cat === 'violence_org' || c.cat === 'harcelement';
    let d = 0;
    if (threatLike) {
      if (joke) d += c.risk >= 3 ? 0.2 : 0.6;   // plaisanterie entre amis (n'annule pas une menace très précise)
      if (gaming) d += 0.6;         // "je vais te tuer" dans un jeu
      if (fic) d += 0.4;
      if (prev) d += 0.2;
      if (narr) d += 0.2;
    } else {
      if (narr) d += 0.7;           // témoignage personnel
      if (prev) d += 0.7;           // prévention / information
      if (fic) d += 0.6;            // fiction
      if (joke) d += 0.2;
    }
    if (d >= 0.6) { c.risk = Math.max(0, c.risk - (c.risk >= 3 ? 2 : 1)); c.conf = Math.max(0.3, c.conf - 0.2); c.expl += ' (contexte atténuant : ' + [joke && 'plaisanterie', gaming && 'jeu', narr && 'témoignage', prev && 'prévention', fic && 'fiction'].filter(Boolean).join(', ') + ')'; }
    else if (d >= 0.3 && c.risk >= 3) { c.risk = 2; c.conf -= 0.1; }
    if (c.risk === 3 && c.conf < 0.85) c.risk = 2;     // "grave" exige une forte confiance
  }
  cands.sort((a, b) => b.risk - a.risk || b.conf - a.conf);
  const b = cands[0];
  const label = (CATS[b.cat] && CATS[b.cat].label) || (b.cat === 'spam' ? 'Spam' : b.cat);
  res.category = b.risk > 0 ? b.cat : 'aucune';
  res.risk = b.risk;
  res.confidence = Math.round(Math.min(0.99, b.conf) * 100) / 100;
  res.explanation = b.risk > 0 ? label + ' : ' + b.expl : 'Sujet sensible mentionné sans intention problématique.';
  res.signals = cands.map(c => c.sig);
  res.action = ['allow', 'watch', 'hold', 'remove_report'][b.risk];
  return res;
}

// Harcèlement répété : items = [{ from, to, hostile }] sur une fenêtre (ex. 24 h) côté client ou serveur.
export function assessRepeated(items) {
  const per = {};
  for (const it of items) if (it.hostile) { const k = it.from + '>' + it.to; per[k] = (per[k] || 0) + 1; }
  let worst = 0, who = null;
  for (const k in per) if (per[k] > worst) { worst = per[k]; who = k; }
  if (worst >= 8) return { category: 'harcelement', risk: 2, confidence: 0.8, action: 'hold', explanation: 'Messages hostiles répétés (' + worst + ') du même expéditeur vers la même personne.', pair: who };
  if (worst >= 4) return { category: 'harcelement', risk: 1, confidence: 0.6, action: 'watch', explanation: 'Plusieurs messages hostiles répétés.', pair: who };
  return { category: 'aucune', risk: 0, confidence: 0.9, action: 'allow', explanation: 'Aucune répétition problématique.' };
}
