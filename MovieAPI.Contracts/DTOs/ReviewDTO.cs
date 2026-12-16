using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

public class ReviewDTO
{
    public int Id { get; set; }
    public required string ReviewerName { get; set; }
    [MaxLength(TextLimits.ReviewComment)]
    public string? Comment { get; set; }
    public int Rating { get; set; }
}
