using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Common;

public sealed class CursorPageRequestDto
{
    [Range(1, 100)] public int PageSize { get; set; } = 30;
    [StringLength(512)] public string? Cursor { get; set; }
}

public sealed record CursorPageDto<T>(IReadOnlyList<T> Items, string? NextCursor)
{
    public bool HasMore => NextCursor is not null;
}
