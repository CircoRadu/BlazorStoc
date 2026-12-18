-- version: 126
-- description: Pontaj: luna precompletata cu norma zilnica la prima deschidere (PROP-0075)
-- note: one row per month that was already filled in with the daily norm (the first time the month page was opened); a day deleted by hand afterwards is not filled in again
-- column: pontaj_luni_precompletate.pre_year
-- column: pontaj_luni_precompletate.pre_month
-- column: pontaj_luni_precompletate.done_utc
-- column: pontaj_luni_precompletate.done_by
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_luni_precompletate` (
  `pre_year` INT NOT NULL,
  `pre_month` INT NOT NULL,
  `done_utc` VARCHAR(40) NOT NULL DEFAULT '',
  `done_by` VARCHAR(100) NOT NULL DEFAULT '',
  PRIMARY KEY (`pre_year`, `pre_month`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
