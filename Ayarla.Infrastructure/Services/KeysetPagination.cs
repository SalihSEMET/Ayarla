using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Common;

namespace Ayarla.Infrastructure.Services;

// A cursor is an untrusted seek position, never an authorization credential.
// Every caller scopes its query BEFORE applying this predicate.
internal static class KeysetPagination
{
    internal sealed record Position(DateTime AtUtc, Guid Id);

    internal static Position? Decode(CursorPageRequestDto request, string scope)
    {
        if (request.PageSize is < 1 or > 100 || request.Cursor?.Length > 512)
            throw new RequestValidationException("Page size must be 1–100 and the cursor must be valid.");
        if (request.Cursor is null) return null;
        try
        {
            var encoded = request.Cursor.Replace('-', '+').Replace('_', '/');
            encoded = encoded.PadRight((encoded.Length + 3) / 4 * 4, '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(encoded)).Split('|');
            if (parts.Length != 4 || parts[0] != "1" || parts[3] != ScopeHash(scope) ||
                !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                !Guid.TryParseExact(parts[2], "N", out var id) || id == Guid.Empty)
                throw new FormatException();
            return new Position(new DateTime(ticks, DateTimeKind.Utc), id);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        { throw new RequestValidationException("The pagination cursor is invalid for this list."); }
    }

    internal static string Encode(DateTime at, Guid id, string scope) => Convert.ToBase64String(
        Encoding.UTF8.GetBytes($"1|{at.Ticks.ToString(CultureInfo.InvariantCulture)}|{id:N}|{ScopeHash(scope)}"))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string ScopeHash(string scope) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope)));

    internal static IQueryable<T> Seek<T>(IQueryable<T> query, Position? position,
        Expression<Func<T, DateTime>> timestamp) where T : BaseEntity
    {
        if (position is null) return query;
        var parameter = timestamp.Parameters[0];
        var at = timestamp.Body;
        var id = Expression.Property(parameter, nameof(BaseEntity.Id));
        var before = Expression.OrElse(Expression.LessThan(at, Expression.Constant(position.AtUtc)),
            Expression.AndAlso(Expression.Equal(at, Expression.Constant(position.AtUtc)),
                Expression.LessThan(Expression.Call(id, nameof(Guid.CompareTo), Type.EmptyTypes,
                    Expression.Constant(position.Id)), Expression.Constant(0))));
        return query.Where(Expression.Lambda<Func<T, bool>>(before, parameter));
    }

    internal static CursorPageDto<T> Page<T>(IReadOnlyList<T> rows, CursorPageRequestDto request,
        string scope, Func<T, DateTime> timestamp, Func<T, Guid> id)
    {
        var items = rows.Take(request.PageSize).ToArray();
        var next = rows.Count > request.PageSize && items.Length > 0
            ? Encode(timestamp(items[^1]), id(items[^1]), scope) : null;
        return new(items, next);
    }
}
