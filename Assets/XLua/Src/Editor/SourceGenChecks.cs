/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

// The Editor's side of the xLua source generator (docs/design/source-generator.md,
// sections 5.3 and 5.7, milestone M5):
//
// - after each domain reload, an error for every assembly that has xLua
//   configuration but no generated bindings, which is what a generator that did
//   not run leaves (most often warning CS9057, or CS8032 on Unity 2021.3: the compiler is older than the
//   one the generator was built against; CS8032 also stands for any other load error);
// - before a build the same check, which fails an IL2CPP build when such an
//   assembly has [CSharpCallLua] types (they would throw InvalidCastException
//   in the player) and warns otherwise;
// - after each reload and before a build, a warning that names upstream's configuration lists that no
//   attribute replaces, which the generator does not read; an IL2CPP
//   build fails if one is a [CSharpCallLua] list;
// - for the managed code stripper, one link.xml made of the fragments the
//   generator writes per assembly (LinkXml.Xml): the members Lua reaches by
//   reflection.
//
// The reload check and the link.xml do nothing unless the generator is
// installed (its DLL with the RoslynAnalyzer label), so a project without it,
// which binds everything through reflection, gets no error in the Editor. The
// build check runs in every project since the legacy generator went (milestone
// M11): without generated bindings an IL2CPP player cannot convert Lua
// functions to [CSharpCallLua] delegates, whatever the reason; it replaces
// Generate Code's post-build check. All three read the assemblies loaded in
// the Editor; a player build compiles the same configuration, except for code
// under player-only #if branches.

#if !XLUA_GENERAL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;
using UnityEngine;

namespace XLua
{
    public static class SourceGenChecks
    {
        // The generator is installed: XLua.SourceGenerator.dll with the label
        // Unity runs analyzers by (Tools/build_source_generator.py --install).
        public static bool GeneratorInstalled()
        {
            return AssetDatabase.FindAssets("XLua.SourceGenerator l:RoslynAnalyzer").Length > 0;
        }

        static readonly Type[] configurationAttributes =
        {
            typeof(LuaCallCSharpAttribute), typeof(CSharpCallLuaAttribute), typeof(GCOptimizeAttribute), typeof(ReflectionUseAttribute),
        };

        // Assemblies with xLua configuration ([LuaCallCSharp], [CSharpCallLua],
        // [GCOptimize] or [ReflectionUse] on a type or at assembly level) and
        // without [assembly: XLua.Binding.GeneratedBindings]; the value says
        // whether the assembly has [CSharpCallLua] configuration.
        public static Dictionary<Assembly, bool> AssembliesWithoutBindings()
        {
            var configured = new Dictionary<Assembly, bool>();
            Action<Assembly, bool> mark = (assembly, callLua) =>
            {
                bool before;
                configured[assembly] = (configured.TryGetValue(assembly, out before) && before) || callLua;
            };
            foreach (var attribute in configurationAttributes)
            {
                foreach (var type in TypeCache.GetTypesWithAttribute(attribute))
                {
                    mark(type.Assembly, attribute == typeof(CSharpCallLuaAttribute));
                }
            }
            var xlua = typeof(LuaEnv).Assembly;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                if (assembly != xlua && !assembly.GetReferencedAssemblies().Any(r => r.Name == xlua.GetName().Name)) continue;
                object[] attributes;
                try
                {
                    attributes = assembly.GetCustomAttributes(false);
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (var a in attributes)
                {
                    if (configurationAttributes.Contains(a.GetType())) mark(assembly, a is CSharpCallLuaAttribute);
                }
            }
            var missing = new Dictionary<Assembly, bool>();
            foreach (var kv in configured)
            {
                bool hasBindings;
                try
                {
                    hasBindings = kv.Key.GetCustomAttributes(typeof(XLua.Binding.GeneratedBindingsAttribute), false).Length > 0;
                }
                catch (Exception)
                {
                    continue;
                }
                if (!hasBindings) missing.Add(kv.Key, kv.Value);
            }
            return missing;
        }

        internal const string LikelyCauses = "the xLua source generator did not run for it. Likely causes: the compiler is older than the one the "
            + "generator needs (warning CS9057, or CS8032, which can also mean another load error: read the full warning in the Console); XLua.SourceGenerator.dll lost its RoslynAnalyzer label; the assembly does not "
            + "reference the XLua assembly next to which the generator is installed; Unity is older than 2022.3 (2021.3 works on macOS only)";

        internal const string NotInstalled = "the xLua source generator is not installed, so nothing generates bindings. Install it next to the "
            + "XLua asmdef: python3 Tools/build_source_generator.py --output <build folder> --install Assets/XLua/Src/Analyzers (the UPM package brings it)";

        // Why an assembly has no bindings, for the messages.
        internal static string Causes()
        {
            return GeneratorInstalled() ? LikelyCauses : NotInstalled;
        }

        // The configuration lists of upstream xLua that no attribute replaces
        // (Generator.UnconvertedLists), in the assemblies that reference xLua. An
        // assembly without any list is remembered by its MVID until the Editor
        // closes, so a reload that did not change it (each start of play mode)
        // does not read its types again: about 60 ms for 20,000 types.
        public static List<CSObjectWrapEditor.UnconvertedList> UnconvertedLists()
        {
            var xlua = typeof(LuaEnv).Assembly;
            var assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic
                && (a == xlua || a.GetReferencedAssemblies().Any(r => r.Name == xlua.GetName().Name))).ToList();
            var before = SessionState.GetString(WithoutLists, "").Split(',');
            var without = new List<string>();
            var classes = new List<Type>();
            foreach (var assembly in assemblies)
            {
                string id = assembly.ManifestModule.ModuleVersionId.ToString();
                if (!before.Contains(id))
                {
                    Type[] types;
                    try
                    {
                        types = assembly.GetTypes();
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types;
                    }
                    var found = CSObjectWrapEditor.Generator.ClassesWithLists(types);
                    classes.AddRange(found);
                    if (found.Count > 0) continue;
                }
                without.Add(id);
            }
            SessionState.SetString(WithoutLists, string.Join(",", without.ToArray()));
            return CSObjectWrapEditor.Generator.UnconvertedLists(classes, assemblies);
        }

        internal const string WithoutLists = "XLua.AssembliesWithoutLists";

        // One message for all lists: the Editor hides what a player lacks.
        internal static string ListsMessage(IEnumerable<CSObjectWrapEditor.UnconvertedList> lists)
        {
            return "xLua: these configuration lists are not converted: " + string.Join("; ", lists.Select(l => l.ToString()).ToArray())
                + ". The xLua source generator reads attributes only. The Editor makes up for it, so all seems well here, but in a player "
                + "a [CSharpCallLua] delegate or interface throws \"This type must add to CSharpCallLua\", and a [LuaCallCSharp] type goes through reflection: "
                + "slow, and stripped members are nil. Convert the lists once with XLua > Migrate Configuration to Attributes, then delete them "
                + "(docs/UPGRADING.md)";
        }

        // The Editor layer: after each domain reload.
        [InitializeOnLoadMethod]
        static void CheckAfterReload()
        {
            EditorApplication.delayCall += () =>
            {
                if (!GeneratorInstalled()) return;
                foreach (var kv in AssembliesWithoutBindings().OrderBy(kv => kv.Key.GetName().Name, StringComparer.Ordinal))
                {
                    Debug.LogError("xLua: assembly " + kv.Key.GetName().Name + " has xLua configuration but no generated bindings, so its types are bound "
                        + "through reflection; " + LikelyCauses);
                }
                var lists = UnconvertedLists();
                if (lists.Count > 0) Debug.LogWarning(ListsMessage(lists));
            };
        }

        // KeyedCollection<int, T> has two indexers with an int: its own takes a key, and that of
        // its base class a position. The linker removes the first, at every stripping level, when
        // no C# code calls it, and list[5] in Lua then gave the sixth element. required="0" keeps it
        // only in a game that has such a type. Test/UnityMatrix/il2cpp_linux.py reads this text.
        internal const string KeyIndexerXml = @"<linker><assembly fullname=""mscorlib""><type fullname=""System.Collections.ObjectModel.KeyedCollection`2"" required=""0""><property name=""Item""/></type></assembly></linker>";

        // The fragments the generator wrote (LinkXml.Xml in each assembly's
        // generated namespace), merged by assembly.
        public static string MergedLinkXml()
        {
            var merged = new SortedDictionary<string, SortedDictionary<string, XmlElement>>(StringComparer.Ordinal);
            var document = new XmlDocument();
            var fragments = new List<string>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                object[] markers;
                try
                {
                    markers = assembly.GetCustomAttributes(typeof(XLua.Binding.GeneratedBindingsAttribute), false);
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (XLua.Binding.GeneratedBindingsAttribute marker in markers)
                {
                    if (marker.Bindings == null) continue;
                    var holder = assembly.GetType(marker.Bindings.Namespace + ".LinkXml", false);
                    var field = holder == null ? null : holder.GetField("Xml", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    var xml = field == null ? null : field.GetRawConstantValue() as string;
                    if (!string.IsNullOrEmpty(xml)) fragments.Add(xml);
                }
            }
            // Last: what a project says about the same type stays as it says it.
            fragments.Add(KeyIndexerXml);
            foreach (var xml in fragments)
            {
                var fragment = new XmlDocument();
                fragment.LoadXml(xml);
                foreach (XmlElement a in fragment.DocumentElement.SelectNodes("assembly"))
                {
                    string name = a.GetAttribute("fullname");
                    SortedDictionary<string, XmlElement> types;
                    if (!merged.TryGetValue(name, out types)) merged.Add(name, types = new SortedDictionary<string, XmlElement>(StringComparer.Ordinal));
                    foreach (XmlElement t in a.SelectNodes("type"))
                    {
                        string typeName = t.GetAttribute("fullname");
                        XmlElement existing;
                        if (!types.TryGetValue(typeName, out existing))
                        {
                            types.Add(typeName, (XmlElement)document.ImportNode(t, true));
                        }
                        else if (existing.GetAttribute("preserve") != "all")
                        {
                            if (t.GetAttribute("preserve") == "all")
                            {
                                types[typeName] = (XmlElement)document.ImportNode(t, true);
                            }
                            else
                            {
                                foreach (XmlElement m in t.ChildNodes.OfType<XmlElement>()) existing.AppendChild(document.ImportNode(m, true));
                            }
                        }
                    }
                }
            }
            var linker = document.CreateElement("linker");
            document.AppendChild(linker);
            foreach (var a in merged)
            {
                var assembly = document.CreateElement("assembly");
                assembly.SetAttribute("fullname", a.Key);
                foreach (var t in a.Value.Values) assembly.AppendChild(t);
                linker.AppendChild(assembly);
            }
            // No XML declaration: a StringWriter is UTF-16, so XmlDocument.Save
            // declared encoding="utf-16", and UnityLinker stopped on the UTF-8
            // file with "There is no Unicode byte order mark" (every IL2CPP build
            // with the generator installed, 2026-10-18).
            var settings = new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true };
            using (var text = new StringWriter())
            {
                using (var writer = XmlWriter.Create(text, settings))
                {
                    document.Save(writer);
                }
                return text.ToString();
            }
        }
    }

    // The build layer (section 5.3, owner decision 9).
    class SourceGenBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            var target = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(report.summary.platformGroup);
            bool il2cpp = PlayerSettings.GetScriptingBackend(target) == ScriptingImplementation.IL2CPP;
            var lists = SourceGenChecks.UnconvertedLists();
            if (il2cpp && lists.Any(l => l.Kind == "CSharpCallLua" && l.Types.Count > 0)) throw new BuildFailedException(SourceGenChecks.ListsMessage(lists));
            if (lists.Count > 0) Debug.LogWarning(SourceGenChecks.ListsMessage(lists));
            var missing = SourceGenChecks.AssembliesWithoutBindings();
            if (missing.Count == 0) return;
            var names = string.Join(", ", missing.Keys.Select(a => a.GetName().Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
            var callLua = missing.Where(kv => kv.Value).Select(kv => kv.Key.GetName().Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (il2cpp && callLua.Length > 0)
            {
                throw new BuildFailedException("xLua: " + string.Join(", ", callLua) + " ha" + (callLua.Length == 1 ? "s" : "ve")
                    + " [CSharpCallLua] configuration but no generated bindings, so its delegates and interfaces would fail in this IL2CPP player; "
                    + SourceGenChecks.Causes());
            }
            Debug.LogWarning("xLua: " + names + " ha" + (missing.Count == 1 ? "s" : "ve") + " xLua configuration but no generated bindings; "
                + SourceGenChecks.Causes());
        }
    }

    // One link.xml for UnityLinker with the members Lua reaches by reflection
    // (section 5.7).
    class SourceGenLinkXml : IUnityLinkerProcessor
    {
        public int callbackOrder { get { return 0; } }

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            // Also without the source generator: KeyIndexerXml is for every game.
            string path = Path.GetFullPath(Path.Combine("Temp", "XLuaSourceGen", "link.xml"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, SourceGenChecks.MergedLinkXml(), new System.Text.UTF8Encoding(false));
            return path;
        }
    }
}
#endif
