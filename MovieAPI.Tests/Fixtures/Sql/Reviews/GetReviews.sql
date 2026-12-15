SELECT Id, MovieId, ReviewerId, Rating, Comment
FROM dbo.Review
WHERE MovieId = @MovieId
