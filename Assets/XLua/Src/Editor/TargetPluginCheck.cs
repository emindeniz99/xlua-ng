// The native library of the active build target, for XLua > Validate Setup. The
// Editor loads its own library, so one that is missing for the phone shows only on
// the phone, as a DllNotFoundException. This looks at Unity's list of plugins and
// builds nothing. It speaks up only when no plugin whose file name contains "xlua"
// is enabled for the target, since a project may link the library in another way.

#if !XLUA_GENERAL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace XLua
{
    static class TargetPluginCheck
    {
        internal static List<string> Problems()
        {
            var problems = new List<string>();
            var target = EditorUserBuildSettings.activeBuildTarget;
            var all = PluginImporter.GetAllImporters().Where(i => i != null && i.isNativePlugin
                && Path.GetFileName(i.assetPath).IndexOf("xlua", StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(i => i.assetPath, StringComparer.Ordinal).ToList();
            var enabled = all.Where(i => i.GetCompatibleWithAnyPlatform() ? !i.GetExcludeFromAnyPlatform(target) : i.GetCompatibleWithPlatform(target)).ToList();
            if (enabled.Count == 0)
            {
                problems.Add("Native plugin: I found no xlua library among the plugins of " + target + ", the active build target; a player without it throws "
                    + "DllNotFoundException. " + (all.Count == 0 ? "" : "These are in the project, but their import settings leave out " + target + ": " + names(all)
                    + ". If one of them is built for " + target + ", enable it there. ") + "Otherwise build it with " + script(target)
                    + " or take it from the xLua release. If you link it another way, ignore this.");
                return problems;
            }
            if (target != BuildTarget.Android) return problems;
            // An .aar has no CPU setting, and an empty one tells nothing.
            var cpus = enabled.Select(i => i.GetPlatformData(target, "CPU")).ToList();
            foreach (var architecture in new[] { AndroidArchitecture.ARM64, AndroidArchitecture.ARMv7 })
            {
                if ((PlayerSettings.Android.targetArchitectures & architecture) == 0) continue;
                if (cpus.Any(c => string.IsNullOrEmpty(c) || c == "AnyCPU" || c == architecture.ToString())) continue;
                problems.Add("Native plugin: Player Settings > Target Architectures has " + architecture + ", but no xlua library is set to that CPU: "
                    + string.Join(", ", enabled.Select((p, i) => p.assetPath + " (" + cpus[i] + ")").ToArray()) + ". A phone with that CPU throws "
                    + "DllNotFoundException. Set the CPU in the import settings, or build the library with " + script(target) + ".");
            }
            var small = enabled.Where(i => LoadAlignment(fileOf(i.assetPath)) < 16384).ToList();
            if (small.Count > 0)
            {
                problems.Add("Native plugin: not aligned to memory pages of 16 KB, which Google Play asks for: " + names(small)
                    + ". Build it again with " + script(target) + " of this xLua version (Assets/XLua/Doc/Faq_EN.md, \"16 KB compatible\").");
            }
            return problems;
        }

        // Packages/<name>/ is not a folder on disk for a package in the cache.
        static string fileOf(string asset)
        {
            var package = asset.StartsWith("Packages/", StringComparison.Ordinal) ? UnityEditor.PackageManager.PackageInfo.FindForAssetPath(asset) : null;
            return package == null ? asset : package.resolvedPath + asset.Substring(package.assetPath.Length);
        }

        static string names(List<PluginImporter> plugins)
        {
            return string.Join(", ", plugins.Take(6).Select(i => i.assetPath).ToArray()) + (plugins.Count > 6 ? " and " + (plugins.Count - 6) + " more" : "");
        }

        static string script(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.Android: return "build/make_android_lua55.sh";
                case BuildTarget.iOS: return "build/make_ios_lua55.sh";
                case BuildTarget.StandaloneOSX: return "build/make_osx_lua55.sh";
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return "build/make_win_lua55.bat";
                case BuildTarget.StandaloneLinux64: return "build/make_linux_lua55.sh";
                case BuildTarget.WSAPlayer: return "build/make_uwp_lua55.bat";
                default: return "the script for it (build/README.md)";
            }
        }

        // The smallest alignment of the segments that Android loads, from the program headers of a
        // 64-bit little-endian ELF file. long.MaxValue for any other file: 32-bit CPUs have pages of 4 KB.
        internal static long LoadAlignment(string path)
        {
            long smallest = long.MaxValue;
            try
            {
                using (var reader = new BinaryReader(File.OpenRead(path)))
                {
                    var header = reader.ReadBytes(64);
                    if (header.Length < 64 || header[0] != 0x7F || header[1] != 'E' || header[2] != 'L' || header[3] != 'F' || header[4] != 2 || header[5] != 1) return smallest;
                    long table = BitConverter.ToInt64(header, 32);
                    int size = BitConverter.ToUInt16(header, 54), count = BitConverter.ToUInt16(header, 56);
                    for (int i = 0; i < count; i++)
                    {
                        reader.BaseStream.Position = table + (long)i * size;
                        var entry = reader.ReadBytes(56);
                        if (entry.Length < 56) return long.MaxValue;
                        if (BitConverter.ToInt32(entry, 0) == 1) smallest = Math.Min(smallest, BitConverter.ToInt64(entry, 48));   // PT_LOAD
                    }
                }
            }
            catch (Exception)
            {
                return long.MaxValue;   // a file that cannot be read says nothing
            }
            return smallest;
        }
    }
}
#endif
