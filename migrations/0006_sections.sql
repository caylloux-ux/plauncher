ALTER TABLE posts ADD COLUMN section TEXT;
CREATE INDEX idx_posts_section ON posts(section, status, id);
CREATE TABLE section_views (day TEXT NOT NULL, section TEXT NOT NULL, n INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (day, section));
