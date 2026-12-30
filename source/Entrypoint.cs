using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using StellarMetadataShim;

// ReSharper disable once CheckNamespace
namespace Doorstop;

// Doorstop calls this instead of BepInEx. We repair metadata, then hand over to BepInEx.
public static class Entrypoint
{
    private const string Default = "{GameDataPath}/il2cpp_data/Metadata/global-metadata.dat";
    private const string Ours = "{BepInEx}/cache/global-metadata.dat";

    public static void Start()
    {
        var core = Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location)!;
        var bepinex = Path.GetDirectoryName(core)!;
        var log = Path.Combine(bepinex, "metadata-shim.log");

        try { File.WriteAllText(log, ""); Repair(bepinex, log); }
        catch (Exception e) { TryLog(log, "FAILED: " + e); }

        var target = Path.Combine(core, "BepInEx.Unity.IL2CPP.dll");
        Environment.SetEnvironmentVariable("DOORSTOP_INVOKE_DLL_PATH", target);
        Assembly.LoadFrom(target)
            .GetType("Doorstop.Entrypoint", true)!
            .GetMethod("Start", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null);
    }

    private static void Repair(string bepinex, string log)
    {
        var exe = Environment.GetEnvironmentVariable("DOORSTOP_PROCESS_PATH")
                  ?? throw new InvalidOperationException("DOORSTOP_PROCESS_PATH not set");
        var original = Path.Combine(Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe) + "_Data",
                                    "il2cpp_data", "Metadata", "global-metadata.dat");
        var config = Path.Combine(bepinex, "config", "BepInEx.cfg");
        var current = ReadSetting(config);
        if (current != null && current != Default && current != Ours)
        {
            TryLog(log, "Custom GlobalMetadataPath set, leaving it alone.");
            return;
        }

        var info = new FileInfo(original);
        if (!info.Exists || info.Length != 0)
        {
            TryLog(log, info.Exists ? $"Metadata is {info.Length} bytes, nothing to do." : "No metadata at " + original);
            if (current == Ours) WriteSetting(config, Default);
            return;
        }

        // Never reuse an old dump: after a game patch it would be wrong.
        var output = Path.Combine(bepinex, "cache", "global-metadata.dat");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.Delete(output);
        if (current == Ours) WriteSetting(config, Default);

        var blob = Metadata.Find(new ProcessMemory());
        if (blob == null)
        {
            TryLog(log, "Metadata is 0 bytes and no valid copy was found in memory.");
            return;
        }
        File.WriteAllBytes(output, blob);
        WriteSetting(config, Ours);
        TryLog(log, $"Dumped {blob.Length} bytes to {output}");
    }

    private static string? ReadSetting(string config)
    {
        if (!File.Exists(config)) return null;
        var m = Regex.Match(File.ReadAllText(config), @"^GlobalMetadataPath *= *([^\r\n]*)", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    private static void WriteSetting(string config, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        var text = File.Exists(config) ? File.ReadAllText(config) : "";
        var line = "GlobalMetadataPath = " + value;
        var key = new Regex(@"^GlobalMetadataPath *=[^\r\n]*", RegexOptions.Multiline);
        var section = new Regex(@"^\[IL2CPP\][^\r\n]*", RegexOptions.Multiline);
        if (key.IsMatch(text)) text = key.Replace(text, _ => line);
        else if (section.IsMatch(text)) text = section.Replace(text, m => m.Value + Environment.NewLine + line, 1);
        else text += $"{Environment.NewLine}[IL2CPP]{Environment.NewLine}{line}{Environment.NewLine}";
        File.WriteAllText(config, text);
    }

    private static void TryLog(string log, string message)
    {
        try { File.AppendAllText(log, message + Environment.NewLine); } catch { /* logging must not stop the game */ }
    }
}
