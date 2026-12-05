-- Jeux et temps de jeu affichés sur le profil (JSON court, mis à jour par le launcher)
ALTER TABLE users ADD COLUMN stats TEXT;
