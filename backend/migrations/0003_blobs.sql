-- Photos de publications : stockées dans D1 (compressées par le launcher), supprimées après 24 h sauf épinglées
CREATE TABLE media_blobs (key TEXT PRIMARY KEY, data TEXT NOT NULL);
