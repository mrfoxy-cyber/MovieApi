UPDATE dbo.Review
SET MovieId = @MovieId
WHERE Id = @ReviewId;
