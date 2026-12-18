-- REV-02.10 / #119. Select the new local sample database in SSMS.
-- Run this whole batch after EACH setup pass (0) and before/after restarting with a saved draft (1).
-- Read-only. Compare the returned version and rule IDs across runs. Keep them local.
SET NOCOUNT ON;
DECLARE @ExpectDraft bit = 0;

IF (SELECT COUNT(*) FROM farelang.__EFMigrationsHistory) <> 1
    OR NOT EXISTS (SELECT 1 FROM farelang.__EFMigrationsHistory
                   WHERE MigrationId = N'20261217190243_InitialSqlServer')
    THROW 51190, 'Expected the initial SQL Server migration exactly once. Check the checkout and target.', 1;

IF (SELECT COUNT(*) FROM farelang.FareMatrixVersions) <> 1 + @ExpectDraft
    OR (SELECT COUNT(*) FROM farelang.FareRules) <> 2 + 2 * @ExpectDraft
    OR EXISTS (SELECT 1 FROM farelang.FarePublications)
    THROW 51191, 'Unexpected version, rule or publication count. Check the selected database and stage.', 1;

IF NOT EXISTS (
    SELECT 1 FROM farelang.FareMatrixVersions
    WHERE VersionNumber = 1 AND Status = 1 AND EffectiveDate = '20260928' AND Revision IS NULL
)
    THROW 51192, 'The published sample version is missing or changed.', 1;

IF @ExpectDraft = 1 AND NOT EXISTS (
    SELECT 1 FROM farelang.FareMatrixVersions
    WHERE VersionNumber = 2 AND Status = 0 AND EffectiveDate = '20300101'
      AND Source = N'Local setup check' AND ChangeNote = N'Restart check 119'
      AND Revision IS NOT NULL AND Revision <> '00000000-0000-0000-0000-000000000000'
)
    THROW 51193, 'Expected a saved draft with the documented date, source, note and revision.', 1;

-- Counts above exclude extra rows. Check every expected rule against its own version.
IF EXISTS (
    SELECT VersionNumber, JeepneyType, BaseFare, RatePerKm
    FROM (VALUES (1, 0, 14.00, 2.00), (1, 1, 17.00, 2.40),
                 (2, 0, 16.00, 2.50), (2, 1, 20.00, 3.00))
        AS expected(VersionNumber, JeepneyType, BaseFare, RatePerKm)
    WHERE VersionNumber = 1 OR @ExpectDraft = 1
    EXCEPT
    SELECT v.VersionNumber, r.JeepneyType, r.BaseFare, r.RatePerKm
    FROM farelang.FareMatrixVersions AS v
    JOIN farelang.FareRules AS r ON r.FareMatrixVersionEntityId = v.Id
)
    THROW 51194, 'The seeded or draft fare rules do not match the expected amounts.', 1;

SELECT v.VersionNumber, v.Id AS VersionId, r.Id AS RuleId, v.EffectiveDate,
       CASE v.Status WHEN 1 THEN 'Published' ELSE 'Draft' END AS VersionStatus,
       CASE r.JeepneyType WHEN 0 THEN 'Traditional' ELSE 'Modern' END AS Vehicle,
       r.BaseFare, r.RatePerKm
FROM farelang.FareMatrixVersions AS v
JOIN farelang.FareRules AS r ON r.FareMatrixVersionEntityId = v.Id
ORDER BY v.VersionNumber, r.JeepneyType;
