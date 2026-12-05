ALTER TABLE users ADD COLUMN role TEXT NOT NULL DEFAULT 'user';        -- user | supporter  (admin = liste serveur ADMIN_USERS)
ALTER TABLE users ADD COLUMN extra_accounts INTEGER NOT NULL DEFAULT 0; -- comptes supplémentaires autorisés par l'admin

-- Un appareil = un compte, sauf autorisation (supporter = 3, ou extra_accounts accordé par l'admin)
CREATE TABLE device_accounts (
  device TEXT NOT NULL, user_id INTEGER NOT NULL, first_at INTEGER NOT NULL,
  PRIMARY KEY (device, user_id)
);
CREATE INDEX idx_dev_user ON device_accounts(user_id);

-- Messages privés (a < b = identifiants des deux participants)
CREATE TABLE dm_msgs (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  a INTEGER NOT NULL, b INTEGER NOT NULL, sender INTEGER NOT NULL,
  body TEXT NOT NULL DEFAULT '', media_key TEXT,
  created_at INTEGER NOT NULL, removed INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX idx_dm_pair ON dm_msgs(a, b, id);
CREATE TABLE dm_read (user INTEGER NOT NULL, other INTEGER NOT NULL, last_id INTEGER NOT NULL, PRIMARY KEY (user, other));

-- Médias temporaires (R2) : 24 h sauf publications épinglées
CREATE TABLE media (
  key TEXT PRIMARY KEY, owner INTEGER NOT NULL, mime TEXT NOT NULL, size INTEGER NOT NULL,
  created_at INTEGER NOT NULL, expires_at INTEGER, used INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX idx_media_exp ON media(expires_at);

-- Demandes de réattribution de pseudo (faites sans être connecté)
CREATE TABLE name_requests (
  id INTEGER PRIMARY KEY AUTOINCREMENT, pseudo_key TEXT NOT NULL, pseudo TEXT, message TEXT, contact TEXT,
  created_at INTEGER NOT NULL, handled_at INTEGER, handled_by TEXT
);
