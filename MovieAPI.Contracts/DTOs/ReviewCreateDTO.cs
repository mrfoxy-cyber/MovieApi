using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

public class ReviewCreateDTO
{
    [Range(1, int.MaxValue)]
    public int ReviewerId { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [MaxLength(TextLimits.ReviewComment)]
    public string? Comment { get; set; }
}
