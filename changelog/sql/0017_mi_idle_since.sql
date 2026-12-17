START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217123157_MiIdleSince') THEN
    ALTER TABLE mi_holding_states RENAME COLUMN in_progress_since_utc TO idle_since_utc;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217123157_MiIdleSince') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261217123157_MiIdleSince', '10.0.1');
    END IF;
END $EF$;
COMMIT;

