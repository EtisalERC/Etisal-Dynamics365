using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using StorePortal.D365;

namespace StorePortal.Admin;

/// <summary>A D365 environment the portal can connect to (for example Dev, UAT or Production).</summary>
public sealed class PortalEnvironment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";

    /// <summary>Production is shown without the test warning.</summary>
    public bool IsProduction { get; set; }

    public string BaseUrl { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";

    /// <summary>The client secret, encrypted with ASP.NET Core data protection. Never shown back.</summary>
    public string ProtectedSecret { get; set; } = "";

    public string Company { get; set; } = "erc";
    public string Authority { get; set; } = "https://login.microsoftonline.com";
    public int TimeoutSeconds { get; set; } = 120;

    public bool HasSecret => !string.IsNullOrEmpty(ProtectedSecret);

    public bool IsComplete => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(TenantId)
                              && !string.IsNullOrWhiteSpace(ClientId) && HasSecret;
}

/// <summary>What is saved in the settings file.</summary>
public sealed class PortalSettingsFile
{
    public string ActiveEnvironmentId { get; set; } = "";
    public List<PortalEnvironment> Environments { get; set; } = new();
    public string AdminUser { get; set; } = "";
    public string AdminHash { get; set; } = "";
    public string AdminSalt { get; set; } = "";
    public int AdminIterations { get; set; }
}

/// <summary>
/// The portal's own settings: the administrator account and the D365 environments, kept in a JSON file
/// outside the web root (App_Data by default). Store users never see or change them.
/// </summary>
public sealed class PortalSettingsStore
{
    private const int Iterations = 210_000;
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockoutTime = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions FileJson = new() { WriteIndented = true };

    private readonly object _gate = new();
    private readonly string _file;
    private readonly string _setupCodeFile;
    private readonly IDataProtector _protector;
    private readonly D365Options _fromConfig;
    private readonly ILogger<PortalSettingsStore> _log;
    private PortalSettingsFile _data;
    private int _failures;
    private DateTimeOffset _lockedUntil;

    public PortalSettingsStore(string folder, IDataProtectionProvider protection, IOptions<D365Options> config, ILogger<PortalSettingsStore> log)
    {
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "portal-settings.json");
        _setupCodeFile = Path.Combine(folder, "admin-setup-code.txt");
        _protector = protection.CreateProtector("StorePortal.D365ClientSecret");
        _fromConfig = config.Value;
        _log = log;
        _data = File.Exists(_file)
            ? JsonSerializer.Deserialize<PortalSettingsFile>(File.ReadAllText(_file)) ?? new()
            : new();

        if (!HasAdmin)
        {
            EnsureSetupCode();
        }
    }

    public string Folder => Path.GetDirectoryName(_file)!;

    public string SetupCodeFile => _setupCodeFile;

    public bool HasAdmin => !string.IsNullOrEmpty(_data.AdminHash);

    public string AdminUser => _data.AdminUser;

    public IReadOnlyList<PortalEnvironment> Environments
    {
        get { lock (_gate) { return _data.Environments.ToList(); } }
    }

    public PortalEnvironment? Active
    {
        get { lock (_gate) { return _data.Environments.FirstOrDefault(e => e.Id == _data.ActiveEnvironmentId); } }
    }

    public PortalEnvironment? Find(string id)
    {
        lock (_gate) { return _data.Environments.FirstOrDefault(e => e.Id == id); }
    }

    /// <summary>
    /// The connection in use: the active environment, or when none is chosen yet, the D365 section of
    /// appsettings / user secrets / environment variables.
    /// </summary>
    public D365Options Current => Active is { } env ? ToOptions(env) : _fromConfig;

    /// <summary>A short name of the connection in use, for the banner. Null when nothing is set up.</summary>
    public string? CurrentName => Active?.Name ?? (string.IsNullOrWhiteSpace(_fromConfig.ClientSecret) ? null : "From server settings");

    public bool CurrentIsProduction => Active?.IsProduction ?? false;

    /// <summary>
    /// Changes when the portal starts pointing at another D365 or company. Store users signed in before
    /// that are signed out, so nobody keeps working on the wrong system.
    /// </summary>
    public string ConnectionStamp
    {
        get
        {
            var o = Current;
            var text = $"{Active?.Id}|{o.BaseUrl.TrimEnd('/').ToLowerInvariant()}|{o.Company.ToLowerInvariant()}";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
        }
    }

    public D365Options ToOptions(PortalEnvironment env) => new()
    {
        BaseUrl = env.BaseUrl,
        TenantId = env.TenantId,
        ClientId = env.ClientId,
        ClientSecret = Unprotect(env.ProtectedSecret),
        Company = env.Company,
        Authority = string.IsNullOrWhiteSpace(env.Authority) ? "https://login.microsoftonline.com" : env.Authority,
        TimeoutSeconds = env.TimeoutSeconds <= 0 ? 120 : env.TimeoutSeconds
    };

    /// <summary>Adds or changes an environment. A blank secret keeps the saved one.</summary>
    public void SaveEnvironment(PortalEnvironment env, string? newSecret)
    {
        lock (_gate)
        {
            var existing = _data.Environments.FirstOrDefault(e => e.Id == env.Id);
            env.ProtectedSecret = !string.IsNullOrEmpty(newSecret) ? _protector.Protect(newSecret.Trim()) : existing?.ProtectedSecret ?? "";
            if (existing is not null)
            {
                _data.Environments[_data.Environments.IndexOf(existing)] = env;
            }
            else
            {
                _data.Environments.Add(env);
            }
            Save();
        }
    }

    public void DeleteEnvironment(string id)
    {
        lock (_gate)
        {
            _data.Environments.RemoveAll(e => e.Id == id);
            if (_data.ActiveEnvironmentId == id)
            {
                _data.ActiveEnvironmentId = "";
            }
            Save();
        }
    }

    public void Activate(string id)
    {
        lock (_gate)
        {
            if (_data.Environments.All(e => e.Id != id))
            {
                throw new InvalidOperationException("That environment does not exist.");
            }
            _data.ActiveEnvironmentId = id;
            Save();
        }
    }

    /// <summary>Creates the first administrator with the one-time setup code from the server.</summary>
    public bool CreateAdmin(string setupCode, string user, string password)
    {
        lock (_gate)
        {
            if (HasAdmin || !File.Exists(_setupCodeFile))
            {
                return false;
            }
            var expected = File.ReadAllText(_setupCodeFile).Trim();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(setupCode.Trim())))
            {
                return false;
            }
            SetAdminPassword(user, password);
            File.Delete(_setupCodeFile);
            return true;
        }
    }

    public void SetAdminPassword(string user, string password)
    {
        lock (_gate)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            _data.AdminUser = user.Trim();
            _data.AdminSalt = Convert.ToBase64String(salt);
            _data.AdminIterations = Iterations;
            _data.AdminHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32));
            Save();
        }
    }

    public enum SignInResult { Ok, Wrong, Locked }

    /// <summary>Checks the administrator's user name and password; locks for 15 minutes after 5 wrong tries.</summary>
    public SignInResult VerifyAdmin(string user, string password)
    {
        lock (_gate)
        {
            if (DateTimeOffset.UtcNow < _lockedUntil)
            {
                return SignInResult.Locked;
            }

            var ok = HasAdmin && string.Equals(user.Trim(), _data.AdminUser, StringComparison.OrdinalIgnoreCase);
            if (ok)
            {
                var hash = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(_data.AdminSalt), _data.AdminIterations, HashAlgorithmName.SHA256, 32);
                ok = CryptographicOperations.FixedTimeEquals(hash, Convert.FromBase64String(_data.AdminHash));
            }

            if (ok)
            {
                _failures = 0;
                return SignInResult.Ok;
            }

            if (++_failures >= MaxFailures)
            {
                _failures = 0;
                _lockedUntil = DateTimeOffset.UtcNow.Add(LockoutTime);
                _log.LogWarning("Portal administrator sign-in locked for {Minutes} minutes after {Count} wrong passwords.", LockoutTime.TotalMinutes, MaxFailures);
                return SignInResult.Locked;
            }
            return SignInResult.Wrong;
        }
    }

    private void EnsureSetupCode()
    {
        if (!File.Exists(_setupCodeFile))
        {
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
            File.WriteAllText(_setupCodeFile, code);
        }
        _log.LogWarning("No portal administrator yet. Open /Admin/Setup and enter the code in {File}.", _setupCodeFile);
    }

    private string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }
        try
        {
            return _protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            // The encryption keys were lost (for example a new server): the secret must be entered again.
            _log.LogError("The saved D365 client secret cannot be decrypted. Enter it again on the admin page.");
            return "";
        }
    }

    private void Save()
    {
        var temp = _file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_data, FileJson));
        File.Move(temp, _file, overwrite: true);
    }
}
