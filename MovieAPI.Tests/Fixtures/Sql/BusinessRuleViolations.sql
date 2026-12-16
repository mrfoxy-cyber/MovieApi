-- Each result describes a violation in the final, committed test database.
SELECT 'Business rule settings are missing' AS [Value]
WHERE NOT EXISTS (SELECT 1 FROM dbo.BusinessRuleSettings WHERE Id = 1)

UNION ALL
SELECT CONCAT('BR-001 duplicate movie title ', Title) AS [Value]
FROM dbo.MovieMetadata
GROUP BY Title
HAVING COUNT_BIG(*) > 1

UNION ALL
SELECT CONCAT('BR-002 duplicate actor ', ActorId, ' in movie ', MovieId)
FROM dbo.MovieActor
GROUP BY MovieId, ActorId
HAVING COUNT_BIG(*) > 1

UNION ALL
SELECT CONCAT('BR-003 movie ', MovieId, ' has ', COUNT_BIG(*), ' reviews')
FROM dbo.Review
WHERE ArchivedAtUtc IS NULL
GROUP BY MovieId
HAVING COUNT_BIG(*) > (SELECT MaxReviewsPerMovie FROM dbo.BusinessRuleSettings)

UNION ALL
SELECT CONCAT('BR-004 multiple details records for movie ', MovieId)
FROM dbo.MovieDetails
GROUP BY MovieId
HAVING COUNT_BIG(*) > 1

UNION ALL
SELECT CONCAT('BR-005 documentary ', m.Id, ' has ', COUNT_BIG(*), ' actors')
FROM dbo.MovieMetadata m
JOIN dbo.Genre g ON g.Id = m.GenreId
JOIN dbo.MovieActor a ON a.MovieId = m.Id
WHERE UPPER(g.Name) = 'DOCUMENTARY'
GROUP BY m.Id
HAVING COUNT_BIG(*) > (SELECT MaxActorsPerDocumentary FROM dbo.BusinessRuleSettings)

UNION ALL
SELECT CONCAT('BR-006 documentary ', m.Id, ' exceeds the budget limit in ', c.Name)
FROM dbo.MovieMetadata m
JOIN dbo.Genre g ON g.Id = m.GenreId
JOIN dbo.MovieDetails d ON d.MovieId = m.Id
JOIN dbo.Budget b ON b.Id = d.BudgetId
JOIN dbo.Currencies c ON c.Id = b.CurrencyId
WHERE UPPER(g.Name) = 'DOCUMENTARY'
  AND b.Amount > (SELECT MaxDocumentaryBudget FROM dbo.BusinessRuleSettings)

UNION ALL
SELECT CONCAT('BR-007 multiple details records share budget ', BudgetId)
FROM dbo.MovieDetails
GROUP BY BudgetId
HAVING COUNT_BIG(*) > 1

UNION ALL
SELECT CONCAT('BR-008 below minimum budget ', Id)
FROM dbo.Budget
WHERE Amount < 0 OR Amount < (SELECT MinMovieBudget FROM dbo.BusinessRuleSettings)

-- A cascading delete can erase both sides. Check the actual delete protections.
UNION ALL
SELECT 'BR-009 cast membership must restrict actor deletion'
WHERE NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE parent_object_id = OBJECT_ID('dbo.MovieActor')
      AND name = 'FK_MovieActor_Actor_ActorId'
      AND delete_referential_action = 0 AND is_disabled = 0 AND is_not_trusted = 0
)

UNION ALL
SELECT 'BR-010 movies must restrict genre deletion'
WHERE NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE parent_object_id = OBJECT_ID('dbo.MovieMetadata')
      AND name = 'FK_MovieMetadata_Genre_GenreId'
      AND delete_referential_action = 0 AND is_disabled = 0 AND is_not_trusted = 0
)

UNION ALL
SELECT CONCAT('BR-011 movie ', m.Id, ' has no matching genre')
FROM dbo.MovieMetadata m
WHERE NOT EXISTS (SELECT 1 FROM dbo.Genre g WHERE g.Id = m.GenreId);
