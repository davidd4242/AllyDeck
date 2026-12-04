using System.Text.Json;
using System.Text.Json.Serialization;

namespace HaloDeck.Core.MultiScreen;

/// <summary>
/// 自动规则持久化：%LOCALAPPDATA%\AllyDeck\multiscreen-rules.json，带 schemaVersion，原子写入（临时文件 + 替换）。
/// 线程安全。
/// </summary>
public sealed class RuleStore
{
    public const int CurrentSchemaVersion = 1;
    public const string FileName = "multiscreen-rules.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private sealed class RuleFile
    {
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public List<MultiScreenRule> Rules { get; set; } = new();
    }

    private readonly string _path;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private List<MultiScreenRule> _rules = new();
    private bool _loaded;

    public RuleStore(string filePath, Func<DateTimeOffset>? clock = null)
    {
        _path = filePath;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public string FilePath => _path;

    /// <summary>最近一次加载时文件损坏（已改名为 .bad 备份并以空规则启动）。</summary>
    public bool LastLoadRecoveredFromCorruption { get; private set; }

    public event Action? Changed;

    public IReadOnlyList<MultiScreenRule> GetAll()
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _rules.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id, StringComparer.Ordinal).Select(r => r.Clone()).ToList();
        }
    }

    public MultiScreenRule? Get(string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _rules.FirstOrDefault(r => r.Id == id)?.Clone();
        }
    }

    public void Reload()
    {
        lock (_gate)
        {
            _loaded = false;
            EnsureLoaded();
        }
    }

    /// <summary>校验并规范化。返回错误文本，null 表示合法。</summary>
    public static string? Validate(MultiScreenRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.ProcessName)) return "进程名不能为空";
        if (rule.ProcessName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "进程名包含非法字符";
        if (string.IsNullOrWhiteSpace(rule.DisplayId)) return "目标屏幕不能为空";
        if (!PlacementModes.TryParse(rule.Mode, out _)) return $"未知的放置方式: {rule.Mode}";
        return null;
    }

    private static void Normalize(MultiScreenRule rule)
    {
        rule.ProcessName = WindowFilter.NormalizeProcessName(rule.ProcessName);
        rule.TitleContains = string.IsNullOrWhiteSpace(rule.TitleContains) ? null : rule.TitleContains.Trim();
        PlacementModes.TryParse(rule.Mode, out var m);
        rule.Mode = PlacementModes.ToWire(m);
        rule.DisplayName ??= "";
        rule.DisplayEdidKey = string.IsNullOrWhiteSpace(rule.DisplayEdidKey) ? null : rule.DisplayEdidKey;
    }

    private static bool SameKey(MultiScreenRule a, MultiScreenRule b)
        => string.Equals(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase)
           && string.Equals(a.TitleContains ?? "", b.TitleContains ?? "", StringComparison.OrdinalIgnoreCase);

    public enum SaveStatus { Ok, Invalid, NotFound }

    /// <summary>
    /// 新建或更新。有 Id 时更新该规则（不存在 → NotFound）；无 Id 时若已有同进程名 + 标题关键字的规则则更新那条，否则新建。
    /// </summary>
    public (SaveStatus Status, MultiScreenRule? Rule, string? Error) Save(MultiScreenRule input)
    {
        var rule = input.Clone();
        string? err = Validate(rule);
        if (err is not null) return (SaveStatus.Invalid, null, err);
        Normalize(rule);

        lock (_gate)
        {
            EnsureLoaded();
            var now = _clock();
            MultiScreenRule? existing;
            if (!string.IsNullOrWhiteSpace(rule.Id))
            {
                existing = _rules.FirstOrDefault(r => r.Id == rule.Id);
                if (existing is null) return (SaveStatus.NotFound, null, $"规则不存在: {rule.Id}");
                // 改成了和另一条规则相同的键：合并到这条，删掉另一条
                _rules.RemoveAll(r => r.Id != rule.Id && SameKey(r, rule));
            }
            else
            {
                existing = _rules.FirstOrDefault(r => SameKey(r, rule));
            }

            if (existing is null)
            {
                rule.Id = "r-" + Guid.NewGuid().ToString("N")[..8];
                rule.CreatedAt = now;
                rule.UpdatedAt = now;
                _rules.Add(rule);
            }
            else
            {
                rule.Id = existing.Id;
                rule.CreatedAt = existing.CreatedAt;
                rule.UpdatedAt = now;
                _rules[_rules.IndexOf(existing)] = rule;
            }
            Persist();
        }
        Changed?.Invoke();
        return (SaveStatus.Ok, rule.Clone(), null);
    }

    public bool Delete(string id)
    {
        bool removed;
        lock (_gate)
        {
            EnsureLoaded();
            removed = _rules.RemoveAll(r => r.Id == id) > 0;
            if (removed) Persist();
        }
        if (removed) Changed?.Invoke();
        return removed;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LastLoadRecoveredFromCorruption = false;
        _rules = new List<MultiScreenRule>();
        if (!File.Exists(_path)) return;

        try
        {
            string json = File.ReadAllText(_path);
            var file = JsonSerializer.Deserialize<RuleFile>(json, JsonOptions) ?? new RuleFile();
            // 更高版本写的文件：尽量读入已知字段；保存时按当前版本写回
            foreach (var r in file.Rules ?? new List<MultiScreenRule>())
            {
                if (r is null || Validate(r) is not null) continue;
                Normalize(r);
                if (string.IsNullOrWhiteSpace(r.Id)) r.Id = "r-" + Guid.NewGuid().ToString("N")[..8];
                if (_rules.Any(x => x.Id == r.Id || SameKey(x, r))) continue;
                _rules.Add(r);
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            LastLoadRecoveredFromCorruption = true;
            try { File.Copy(_path, _path + ".bad", overwrite: true); } catch { }
            _rules = new List<MultiScreenRule>();
        }
    }

    private void Persist()
    {
        string? dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var file = new RuleFile { SchemaVersion = CurrentSchemaVersion, Rules = _rules };
        string json = JsonSerializer.Serialize(file, JsonOptions);
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, json);
        if (File.Exists(_path))
        {
            File.Replace(tmp, _path, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tmp, _path);
        }
    }
}
