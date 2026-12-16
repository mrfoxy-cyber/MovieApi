SELECT Id, MovieId, ReviewerId, Rating, Comment, CreatedAtUtc
FROM dbo.Review
WHERE MovieId = @MovieId
