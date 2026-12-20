using System.Data;
using System.Data.Common;
using System.IO;
using System.Text.RegularExpressions;
using Npgsql;

namespace ERP.Desktop.Services;

internal static partial class LocalSecrets
{
    static partial void ResolveConnectionString(ref string? connectionString);
    static partial void ResolveSmtpAesMaterial(ref string? keySeed, ref string? ivSeed);

    public static string GetConnectionString()
    {
        var envCs = Environment.GetEnvironmentVariable("PURE_ERP_DB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(envCs)) return envCs.Trim();

        try
        {
            var cfgPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PureAccessory", "db.config");
            if (File.Exists(cfgPath))
            {
                var fileCs = File.ReadAllText(cfgPath).Trim();
                if (!string.IsNullOrWhiteSpace(fileCs)) return fileCs;
            }
        }
        catch { }

        string? embedded = null;
        ResolveConnectionString(ref embedded);
        return embedded ?? string.Empty;
    }

    public static (string KeySeed, string IvSeed) GetSmtpAesMaterial()
    {
        string? keySeed = Environment.GetEnvironmentVariable("PURE_ERP_AES_KEY");
        string? ivSeed = Environment.GetEnvironmentVariable("PURE_ERP_AES_IV");
        if (string.IsNullOrWhiteSpace(keySeed) || string.IsNullOrWhiteSpace(ivSeed))
        {
            ResolveSmtpAesMaterial(ref keySeed, ref ivSeed);
        }
        return (keySeed ?? "DefaultLocalKey", ivSeed ?? "DefaultLocalIv!");
    }
}

/// <summary>
/// Veritabanı sağlayıcı türü
/// </summary>
public enum DatabaseProviderType
{
    PostgreSql // Supabase / Cloud PostgreSQL
}

/// <summary>
/// Supabase PostgreSQL bulut veritabanı bağlantı ve sorgu yöneticisi.
/// </summary>
public class DatabaseService
{
    // Supabase PostgreSQL Canlı Bağlantı Bilgisi (ortam değişkeni, AppData\PureAccessory\db.config veya yerel Secrets.Local.cs üzerinden çözülür)
    public static string DefaultSupabaseConnectionString => LocalSecrets.GetConnectionString();

    /// <summary>
    /// Aktif bağlantı dizesi 'dev' şemasına bağlıysa true döner.
    /// </summary>
    public static bool IsDevDatabase
    {
        get
        {
            var cs = _workingConnectionString ?? DefaultSupabaseConnectionString;
            return cs.Contains("Search Path=dev", StringComparison.OrdinalIgnoreCase)
                || cs.Contains("SearchPath=dev", StringComparison.OrdinalIgnoreCase);
        }
    }

    private readonly string? _forcedConnectionString;
    private static string? _workingConnectionString;

    // Bağlantı doğrulama önbelleği (Gereksiz ping & SSL el sıkışmalarını önler; ağ hatasında anında sıfırlanır)
    private static DateTime _lastSuccessfulConnectionTime = DateTime.MinValue;
    private static readonly TimeSpan ConnectionCacheTtl = TimeSpan.FromMinutes(10);

    public static void InvalidateConnectionCache()
    {
        _lastSuccessfulConnectionTime = DateTime.MinValue;
    }

    public static void MarkConnectionSuccessful()
    {
        _lastSuccessfulConnectionTime = DateTime.UtcNow;
    }

    public DatabaseService(string? customConnectionString = null)
    {
        _forcedConnectionString = customConnectionString;
    }

    /// <summary>
    /// Aktif bağlantı dizesi (Varsayılan olarak Supabase Bulut Veritabanı)
    /// </summary>
    public string ConnectionString
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_forcedConnectionString))
                return _forcedConnectionString;

            return _workingConnectionString ?? DefaultSupabaseConnectionString;
        }
        set
        {
            _workingConnectionString = value;
            InvalidateConnectionCache();
        }
    }

    public DatabaseProviderType ProviderType => DatabaseProviderType.PostgreSql;

    public bool IsPostgres => true;

    /// <summary>
    /// Yeni bir NpgsqlConnection oluşturur.
    /// </summary>
    public DbConnection CreateConnection()
    {
        return new NpgsqlConnection(ConnectionString);
    }

    /// <summary>
    /// Açık bir NpgsqlConnection döndürür.
    /// </summary>
    public async Task<DbConnection> OpenConnectionAsync()
    {
        var conn = CreateConnection();
        await conn.OpenAsync();
        MarkConnectionSuccessful();
        return conn;
    }

    /// <summary>
    /// Bağlantıyı test eder. Son 30 saniye içinde başarılı bağlantı kurulmuşsa ağ trafiği yaratmadan doğrudan true döner.
    /// </summary>
    public async Task<bool> TestConnectionAsync(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _lastSuccessfulConnectionTime) < ConnectionCacheTtl)
        {
            return true;
        }

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync();
            MarkConnectionSuccessful();
            return true;
        }
        catch (Exception ex)
        {
            InvalidateConnectionCache();
            System.Diagnostics.Debug.WriteLine($"[DatabaseService] TestConnection hatası: {ex.Message}");
            return false;
        }
    }

    public string NormalizeSql(string sql) => DbHelper.NormalizeSql(sql, true);
}
