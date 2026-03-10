using Microsoft.Data.Sqlite;

namespace LTS.Data;

public class Db : IDisposable
{
    readonly string _connStr;

    public Db(string path)
    {
        _connStr = $"Data Source={path}";
        Exec("PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;");
    }

    SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connStr);
        conn.Open();
        return conn;
    }

    public void Exec(string sql)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    static void Bind(SqliteCommand cmd, object?[] p)
    {
        for (int i = 0; i < p.Length; i++)
        {
            var param = cmd.CreateParameter();
            param.ParameterName = $"@p{i}";
            param.Value = p[i] ?? DBNull.Value;
            cmd.Parameters.Add(param);
        }
    }

    static string Parameterize(string sql, int paramCount)
    {
        int idx = 0;
        var sb = new System.Text.StringBuilder();
        foreach (char c in sql)
        {
            if (c == '?' && idx < paramCount)
                sb.Append($"@p{idx++}");
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    Dictionary<string, object?> ReadRow(SqliteDataReader reader)
    {
        var row = new Dictionary<string, object?>();
        for (int i = 0; i < reader.FieldCount; i++)
        {
            var name = reader.GetName(i);
            row[name] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        }
        return row;
    }

    public Dictionary<string, object?>? QueryRow(string sql, params object?[] p)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = Parameterize(sql, p.Length);
        Bind(cmd, p);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadRow(reader) : null;
    }

    public List<Dictionary<string, object?>> QueryAll(string sql, params object?[] p)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = Parameterize(sql, p.Length);
        Bind(cmd, p);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();
        while (reader.Read())
            rows.Add(ReadRow(reader));
        return rows;
    }

    public (int changes, long lastId) Execute(string sql, params object?[] p)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = Parameterize(sql, p.Length);
        Bind(cmd, p);
        int changes = cmd.ExecuteNonQuery();

        cmd.Parameters.Clear();
        cmd.CommandText = "SELECT last_insert_rowid()";
        long lastId = (long)cmd.ExecuteScalar()!;
        return (changes, lastId);
    }

    public void Dispose() { }
}

public static class RowExt
{
    public static string Str(this Dictionary<string, object?> r, string k)
        => r.TryGetValue(k, out var v) && v != null ? v.ToString()! : "";
    public static long Int(this Dictionary<string, object?> r, string k)
        => r.TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v) : 0;
    public static double Dbl(this Dictionary<string, object?> r, string k)
        => r.TryGetValue(k, out var v) && v != null ? Convert.ToDouble(v) : 0;
    public static bool IsNull(this Dictionary<string, object?> r, string k)
        => !r.TryGetValue(k, out var v) || v == null;
}
