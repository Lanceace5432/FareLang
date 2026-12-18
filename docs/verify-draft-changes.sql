-- Run in the newly created FareLang101_Test_<id> database.
IF DB_NAME() NOT LIKE 'FareLang101[_]Test[_]%' OR OBJECT_ID('dbo.DraftCheck101') IS NULL
    THROW 51000, 'Select the isolated #101 checkpoint database.', 1;

SELECT Step, Operation, VersionId, Status, Revision, RuleId, Vehicle, BaseFare, RatePerKm
FROM dbo.DraftCheck101
ORDER BY Step, VersionId, Vehicle;

SELECT v.Id, v.VersionNumber, v.Status, r.Id AS RuleId, r.JeepneyType, r.BaseFare, r.RatePerKm,
       p.VersionId AS AuditVersion
FROM farelang.FareMatrixVersions AS v
LEFT JOIN farelang.FareRules AS r ON v.Id = r.FareMatrixVersionEntityId
LEFT JOIN farelang.FarePublications AS p ON p.VersionId = v.Id
ORDER BY v.Id, r.JeepneyType;

SELECT COUNT(*) AS OrphanRules FROM farelang.FareRules AS r
WHERE NOT EXISTS (SELECT 1 FROM farelang.FareMatrixVersions AS v WHERE v.Id = r.FareMatrixVersionEntityId);
