from pathlib import Path
root=Path(__file__).resolve().parents[2]
source=(root/'Orbit/Helpers/ServerConfig.cs').read_text(encoding='utf-8-sig')
sections=source[source.index('    public sealed class ArchetypeSection'):source.index('    private static readonly JsonSerializerOptions BehaviorJson')]
settings=source[source.index('    private static readonly JsonSerializerOptions BehaviorJson'):source.index('    private static Root _baseConfig')]
out='using System.Text.Json; using System.Text.Json.Serialization; using UnityEngine; namespace Orbit.Helpers; public static partial class ServerConfig {\n'+sections+settings+'''
    internal static PersonalitiesSection Decode(string json) => OrbitJson.Deserialize<PersonalitiesSection>(json, BehaviorJson);
}
'''
(Path(__file__).parent/'ClientConfig.Generated.cs').write_text(out,encoding='utf-8')
