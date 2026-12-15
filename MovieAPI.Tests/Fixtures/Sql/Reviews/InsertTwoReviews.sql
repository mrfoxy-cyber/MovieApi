INSERT INTO dbo.Review (MovieId, ReviewerId, Rating, Comment)
VALUES (@MovieId, @FirstReviewerId, @FirstRating, @FirstComment),
       (@MovieId, @SecondReviewerId, @SecondRating, @SecondComment);
