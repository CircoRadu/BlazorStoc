-- version: 115
-- description: Setari -> Teme: tema globala a aplicatiei (mod, paleta, decor)
-- note: app_theme_settings has one row (id 1), written by the administrator (Setari -> Teme). mode is light or dark; palette is original or the id of a palette of the light theme (wwwroot/theme-palettes.css); decor is none or the id of a seasonal decor (craciun). Every user may override each of the three in Setari afisare (user_display_settings); the code resolves user -> global -> default (light, original, none). The row is created by the code on the first save; until then the defaults apply.
-- column: app_theme_settings.id
-- column: app_theme_settings.mode
-- column: app_theme_settings.palette
-- column: app_theme_settings.decor
-- column: app_theme_settings.updated_by
-- column: app_theme_settings.updated_utc
-- statement
CREATE TABLE IF NOT EXISTS `app_theme_settings` (
  `id` INT NOT NULL,
  `mode` VARCHAR(10) NOT NULL DEFAULT 'light',
  `palette` VARCHAR(40) NOT NULL DEFAULT 'original',
  `decor` VARCHAR(40) NOT NULL DEFAULT 'none',
  `updated_by` VARCHAR(100) NOT NULL DEFAULT '',
  `updated_utc` VARCHAR(40) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
