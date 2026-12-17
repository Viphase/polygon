using Npgsql;

namespace Polygon.Data;

internal static class NeonConnection
{
    // Use the direct endpoint for EF migrations, including advisory locks.
    public static string? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url)
            || url.Scheme is not ("postgres" or "postgresql")
            || url.UserInfo.Split(':', 2) is not [var user, var password]
            || url.AbsolutePath.Length < 2)
            throw new InvalidOperationException("Invalid NEON_DATABASE_URL.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = url.Host,
            Port = url.Port > 0 ? url.Port : 5432,
            Database = Uri.UnescapeDataString(url.AbsolutePath[1..]),
            Username = Uri.UnescapeDataString(user),
            Password = Uri.UnescapeDataString(password),
            SslMode = SslMode.VerifyFull,
            MaxPoolSize = 12,
            Timeout = 30
        }.ConnectionString;
    }
}
