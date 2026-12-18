START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    DROP INDEX ux_coded_values_list_name;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    ALTER TABLE coded_values DROP CONSTRAINT ck_coded_values_list;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    ALTER TABLE coded_values ADD category_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    CREATE INDEX "IX_coded_values_category_id" ON coded_values (category_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    CREATE UNIQUE INDEX ux_coded_values_list_category_name ON coded_values (list, category_id, name_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    CREATE UNIQUE INDEX ux_coded_values_list_name ON coded_values (list, name_key) WHERE category_id IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    ALTER TABLE coded_values ADD CONSTRAINT ck_coded_values_list CHECK (list IN ('action-types', 'resolved-reasons', 'cant-resolve-reasons', 'action-categories'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    ALTER TABLE coded_values ADD CONSTRAINT fk_coded_values_category FOREIGN KEY (category_id) REFERENCES coded_values (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261217124739_ActionCategories') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261217124739_ActionCategories', '10.0.1');
    END IF;
END $EF$;
COMMIT;

