-- Échanges entre joueurs (messages privés) + points passifs
ALTER TABLE users ADD COLUMN pass_at INTEGER NOT NULL DEFAULT 0;
CREATE TABLE trades (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  a INTEGER NOT NULL, b INTEGER NOT NULL,          -- a < b = les deux joueurs
  init INTEGER NOT NULL,                           -- qui a proposé
  state TEXT NOT NULL DEFAULT 'req',               -- req / active / done / cancel
  created_at INTEGER NOT NULL, started_at INTEGER NOT NULL DEFAULT 0,
  a_pts INTEGER NOT NULL DEFAULT 0, b_pts INTEGER NOT NULL DEFAULT 0,
  a_items TEXT NOT NULL DEFAULT '[]', b_items TEXT NOT NULL DEFAULT '[]',
  a_ok INTEGER NOT NULL DEFAULT 0, b_ok INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX idx_trade_pair ON trades(a, b, id);
