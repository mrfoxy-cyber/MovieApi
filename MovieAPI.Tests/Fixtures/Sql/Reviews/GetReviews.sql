SELECT Id, MovieId, ReviewerId, Rating, Comment, CreatedAtUtc, ArchivedAtUtc
FROM dbo.Review
WHERE MovieId = @MovieId AND ArchivedAtUtc IS NULL
