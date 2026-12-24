using System;
using System.IO;

internal static class OrbitTestPaths
{
    private static readonly string Root = FindRepository();

    private static string FindRepository()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Orbit.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("Run the harness from a build inside the ORBIT checkout.");
    }

    public static string Repo(string path) => Path.Combine(Root, path);
    public static string Output(string relativePath)
    {
        var path = Repo(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        return path;
    }

    public static string Spt(string path) =>
        Path.Combine(Environment.GetEnvironmentVariable("SPT_ROOT") ?? Environment.GetEnvironmentVariable("SPTPath") ?? Repo("refs/5.0"), path);
    public static string FikaDll => Environment.GetEnvironmentVariable("FIKA_DLL") ?? Spt("BepInEx/plugins/Fika/Fika.Core.dll");
}
