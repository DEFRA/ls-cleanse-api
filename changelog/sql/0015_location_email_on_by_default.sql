START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261216133121_LocationEmailOnByDefault') THEN
    ALTER TABLE service_settings ALTER COLUMN rule04_include_cts_location_email SET DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261216133121_LocationEmailOnByDefault') THEN
    UPDATE service_settings SET rule04_include_cts_location_email = TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261216133121_LocationEmailOnByDefault') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261216133121_LocationEmailOnByDefault', '10.0.1');
    END IF;
END $EF$;
COMMIT;

