START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215121003_Rule04Settings') THEN
    ALTER TABLE service_settings ADD rule04_include_cts_location_email boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215121003_Rule04Settings') THEN
    ALTER TABLE service_settings ADD rule04_include_sam_keepers boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215121003_Rule04Settings') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261215121003_Rule04Settings', '10.0.1');
    END IF;
END $EF$;
COMMIT;

