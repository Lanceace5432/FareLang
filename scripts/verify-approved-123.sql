-- Run in the isolated FareLang123 database printed by the check.
SELECT Step, ActionName, Published, Drafts, LiveBase, DraftBase, Audits
FROM dbo.Check123 ORDER BY Step;

SELECT v.VersionNumber, CASE v.Status WHEN 1 THEN 'Published' ELSE 'Draft' END AS State,
       r.BaseFare AS Traditional, COUNT(p.VersionId) AS AuditRows
FROM farelang.FareMatrixVersions v
JOIN farelang.FareRules r ON r.FareMatrixVersionEntityId = v.Id AND r.JeepneyType = 0
LEFT JOIN farelang.FarePublications p ON p.VersionId = v.Id
GROUP BY v.VersionNumber, v.Status, r.BaseFare ORDER BY v.VersionNumber;
