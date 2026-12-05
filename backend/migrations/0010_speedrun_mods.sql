-- Tags (moddeur, speedrunner), lien speedrun.com, publications mods
ALTER TABLE users ADD COLUMN tags TEXT;
ALTER TABLE users ADD COLUMN sr_name TEXT;
ALTER TABLE users ADD COLUMN sr_state INTEGER NOT NULL DEFAULT 0;      -- 0 aucun, 1 en attente de validation, 2 validé
ALTER TABLE users ADD COLUMN sr_data TEXT;
ALTER TABLE users ADD COLUMN sr_score INTEGER NOT NULL DEFAULT 0;
ALTER TABLE users ADD COLUMN sr_at INTEGER NOT NULL DEFAULT 0;
ALTER TABLE posts ADD COLUMN topic TEXT;
ALTER TABLE posts ADD COLUMN media_extra TEXT;
ALTER TABLE posts ADD COLUMN link TEXT;
CREATE INDEX idx_posts_topic ON posts(topic, id);
CREATE INDEX idx_users_sr ON users(sr_state, sr_score);
