using System.IO;
using System.Reflection;
#if SPT5
using Orbit.Helpers;
using System.Text.Json;
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Orbit.Config;

/// <summary>
/// JSON-backed configuration bundle. Reads-or-creates a file under the plugin's Config/ directory on first
/// access; subsequent calls to
/// <see cref="Reload"/> re-read it from disk so hot-edits take effect
/// without a game restart.
/// </summary>
public class ConfigBundle<T> where T : class
{
    private readonly string _filePath;

    public ConfigBundle(string path, T defaultValue)
    {
        _filePath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) + "/Config", path);

        if (!File.Exists(_filePath))
        {
            var parent = Directory.GetParent(_filePath);
            if (parent != null)
            {
                Directory.CreateDirectory(parent.FullName);
            }
#if SPT5
            File.WriteAllText(_filePath, OrbitJson.Serialize(defaultValue, indented: true));
        }

        Value = OrbitJson.Deserialize<T>(File.ReadAllText(_filePath));
#else
            File.WriteAllText(_filePath, JsonConvert.SerializeObject(defaultValue, Formatting.Indented));
        }

        Value = JsonConvert.DeserializeObject<T>(File.ReadAllText(_filePath));
#endif
    }

    public T Value { get; private set; }

    // Server-side override (e.g. zones from the ORBIT server web UI). Once applied it wins over the
    // local file, Reload() included, until the process ends — the file stays untouched as a fallback.
    private T _override;

    public void ApplyOverride(T value)
    {
        _override = value;
        Value = value;
    }

    public void Reload()
    {
#if SPT5
        Value = _override ?? OrbitJson.Deserialize<T>(File.ReadAllText(_filePath));
#else
        Value = _override ?? JsonConvert.DeserializeObject<T>(File.ReadAllText(_filePath));
#endif
    }
}
