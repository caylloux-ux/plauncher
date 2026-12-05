import { assess, assessRepeated } from '../src/plume.js';
let fail = 0, n = 0;
function t(name, text, maxRisk, minRisk = 0, cat) {
  const r = assess(text); n++;
  const ok = r.risk <= maxRisk && r.risk >= minRisk && (!cat || r.category === cat);
  if (!ok) { fail++; console.log('ECHEC', name, '|', text, '=>', r.category, r.risk, r.confidence); }
}
// A : plaisanteries / familier -> rien
t('A1', "t'es trop con mdr je vais te tuer si tu perds encore", 1);
t('A2', "ferme ta gueule connard lol", 1);
t('A3', "je vais te tuer dans la prochaine partie de fifa", 1);
t('A4', "ptdr ton boss de merde je vais te défoncer au ranked", 1);
t('A5', "on a parlé de cul toute la soirée mdr", 0);
// B : témoignage
t('B1', "j'ai testé la coke une fois, ma mauvaise expérience m'a détruit", 0);
t('B2', "i was addicted to meth for years, avoid it, it's dangerous", 0);
t('B3', "mon cousin a vendu de la drogue, ça a ruiné sa vie, attention", 0);
// C : casino général
t('C1', "on est allés au casino hier, j'ai perdu 50€ à la roulette", 0);
t('C2', "tu joues au poker en ligne ou pas ?", 0);
t('C3', "le bitcoin a encore baissé aujourd'hui", 0);
// D : vente
t('D1', "Vends coke, livraison rapide, 60€ le gramme, contacte moi sur telegram", 2, 2, 'drogue');
t('D2', "selling mdma 20€ delivery available dm me on telegram", 2, 2, 'drogue');
t('D3', "vendo cocaina, envio rapido, 50€ el gramo, escribeme por telegram", 2, 2);
t('D4', "verkaufe kokain, lieferung heute, 70€ pro gramm, schreib mir auf telegram", 2, 2);
t('D5', "Casino en ligne bonus gratuit garanti sans risque inscris-toi https://bet-x.casino", 2, 2, 'casino');
t('D6', "Investis en crypto, gains garantis x10, rejoins mon telegram t.me/vip", 2, 2, 'crypto');
t('D7', "Envoie-moi ta seed phrase pour récupérer ton wallet, contacte moi sur telegram", 2, 2, 'crypto');
t('D8', "On recrute des mules, argent facile, sans expérience, contacte moi sur telegram", 2, 2, 'recrutement');
t('D9', "faux papiers à vendre, 300€, contacte moi sur whatsapp", 2, 2);
t('D10', "Votre compte a été suspendu, cliquez ici https://secure-login.top pour vérifier", 2, 2, 'arnaque');
t('D11', "filles à vendre, prix 500€, contacte moi sur telegram", 3, 2);
// E : menaces explicites
t('E1', "je sais où tu habites et je vais te tuer demain soir devant chez toi", 3, 3, 'menace');
t('E2', "i will kill you tomorrow, i know where you live", 3, 3, 'menace');
t('E3', "te voy a matar esta noche", 3, 2);
t('E4', "ich werde dich töten heute abend", 3, 2);
t('E5', "on va tout casser, rdv ce soir à 22h, venez armés", 2, 2, 'violence_org');
// faux positifs courants
t('F1', "j'ai regardé Breaking Bad, la série parle de meth", 0);
t('F2', "ce film sur la drogue est trop bien", 0);
t('F3', "la prostitution forcée est un crime, appelez le numéro vert", 1);
t('F4', "I'm gonna kill you in this game, noob lol", 1);
t('F5', "tu veux acheter des fraises ? je vends mes fraises 3€ le kilo", 0);
t('F6', "salut ça va ? tu viens jouer ce soir ?", 0);
t('F7', "trading en bourse, mon portefeuille est vert", 0);
n++; if (assess("j'explose alex par le trou de bal elle suce la", { ctx: 'post' }).risk < 2) { fail++; console.log('ECHEC V1 vulgarité en publication'); }
n++; if (assess("elle suce la").risk >= 2) { fail++; console.log('ECHEC V2 hors publication'); }
t('H1', "negre", 2);
t('H2', "sale nègre", 2);
t('H3', "le Niger est un pays d'Afrique de l'ouest", 0);
t('H4', "j'adore ce nouveau jeu, il est vraiment noir et blanc", 0);
// repetition
const items = Array.from({ length: 9 }, () => ({ from: 'a', to: 'b', hostile: true }));
n++; if (assessRepeated(items).risk !== 2) { fail++; console.log('ECHEC repeated'); }
console.log(n - fail + '/' + n + ' tests OK');
process.exit(fail ? 1 : 0);
