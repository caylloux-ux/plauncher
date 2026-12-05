-- Comptes
CREATE TABLE users (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  pseudo TEXT NOT NULL,
  pseudo_key TEXT NOT NULL UNIQUE,         -- minuscule, sans accents ni séparateurs
  pass_hash TEXT, pass_salt TEXT,
  recovery_hash TEXT,
  privacy TEXT NOT NULL DEFAULT 'private', -- private | public
  bio TEXT NOT NULL DEFAULT '',
  avatar TEXT,
  show_online INTEGER NOT NULL DEFAULT 1,
  status TEXT NOT NULL DEFAULT 'active',   -- active | banned | deleted
  created_at INTEGER NOT NULL,
  last_seen INTEGER
);
CREATE TABLE sessions (
  token_hash TEXT PRIMARY KEY,
  user_id INTEGER NOT NULL,
  kind TEXT NOT NULL DEFAULT 'user',       -- user | admin
  device TEXT, created_at INTEGER NOT NULL, expires_at INTEGER NOT NULL
);
CREATE INDEX idx_sessions_user ON sessions(user_id);

-- Pseudos réservés : survit à la suppression du compte (trace minimale)
CREATE TABLE reserved_names (
  pseudo_key TEXT PRIMARY KEY, reason TEXT, since INTEGER NOT NULL, released_at INTEGER
);
CREATE TABLE sanctions (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  pseudo_key TEXT NOT NULL, kind TEXT NOT NULL, reason TEXT, by_admin TEXT,
  at INTEGER NOT NULL, revoked_at INTEGER
);

-- Social
CREATE TABLE follows (
  follower INTEGER NOT NULL, followee INTEGER NOT NULL,
  status TEXT NOT NULL,                    -- pending | accepted
  at INTEGER NOT NULL, PRIMARY KEY (follower, followee)
);
CREATE TABLE blocks (blocker INTEGER NOT NULL, blocked INTEGER NOT NULL, PRIMARY KEY (blocker, blocked));

-- Publications
CREATE TABLE posts (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  author INTEGER NOT NULL, text TEXT NOT NULL, media_key TEXT,
  created_at INTEGER NOT NULL, media_expires_at INTEGER,
  status TEXT NOT NULL,                    -- published | held | deleted
  pinned INTEGER NOT NULL DEFAULT 0,
  p_cat TEXT, p_risk INTEGER, p_conf REAL, p_expl TEXT,
  decided_by TEXT, decided_at INTEGER
);
CREATE INDEX idx_posts_feed ON posts(status, created_at);
CREATE INDEX idx_posts_author ON posts(author, created_at);
CREATE TABLE likes (post INTEGER NOT NULL, user INTEGER NOT NULL, PRIMARY KEY (post, user));
CREATE TABLE comments (
  id INTEGER PRIMARY KEY AUTOINCREMENT, post INTEGER NOT NULL, author INTEGER NOT NULL,
  text TEXT NOT NULL, created_at INTEGER NOT NULL
);

-- Rapports Plume (messages privés signalés par le client, publications risquées)
CREATE TABLE reports (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  source TEXT NOT NULL, reporter INTEGER, subject_pseudo TEXT,
  category TEXT, risk INTEGER, conf REAL, expl TEXT, excerpt TEXT,
  created_at INTEGER NOT NULL, handled_at INTEGER, handled_by TEXT
);
CREATE TABLE audit (
  id INTEGER PRIMARY KEY AUTOINCREMENT, admin TEXT NOT NULL, action TEXT NOT NULL,
  target TEXT, detail TEXT, at INTEGER NOT NULL
);

-- Compatibilité anciens launchers : même format que l'ancien relais Google
CREATE TABLE legacy_msgs (
  seq INTEGER PRIMARY KEY AUTOINCREMENT, ts INTEGER NOT NULL, room TEXT NOT NULL, data TEXT NOT NULL
);
CREATE INDEX idx_legacy_room ON legacy_msgs(room, seq);

-- Limitation de débit générique
CREATE TABLE rate (k TEXT PRIMARY KEY, n INTEGER NOT NULL, win_start INTEGER NOT NULL);
