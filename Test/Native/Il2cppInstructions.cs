// Looks in compiled assemblies for the IL instructions that the il2cpp of Unity 2021.3 cannot convert. One of them
// stops the build of a whole game. Each was tried on il2cpp itself, as were 35 others that convert and run.
// phone_check.py runs it on xLua, compiled for an IL2CPP player of that version.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

static class Program
{
    static readonly Dictionary<int, OpCode> s_OpCodes = new Dictionary<int, OpCode>();

    static int Main(string[] args)
    {
        foreach (FieldInfo field in typeof(OpCodes).GetFields())
        {
            var code = (OpCode)field.GetValue(null);
            s_OpCodes[(ushort)code.Value] = code;
        }

        // The two methods at the end, or this search finds nothing anywhere.
        string self = string.Join(", ", Find(typeof(Program).Assembly.Location));

        if (self != "Program.TypedReferences: refanyval, Program.VariableArguments: arglist")
        {
            Console.WriteLine("The search is broken. In its own assembly it found: " + self);
            return 2;
        }

        int found = 0;

        foreach (string file in args)
        {
            List<string> places = Find(file);
            found += places.Count;
            Console.WriteLine("{0}: {1} instructions that Unity 2021.3's il2cpp cannot convert", Path.GetFileName(file), places.Count);
            places.ForEach(place => Console.WriteLine("  " + place));
        }

        return found == 0 && args.Length > 0 ? 0 : 1;
    }

    static List<string> Find(string file)
    {
        var places = new List<string>();

        using (var pe = new PEReader(File.OpenRead(file)))
        {
            MetadataReader metadata = pe.GetMetadataReader();

            foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
            {
                MethodDefinition method = metadata.GetMethodDefinition(handle);

                if (method.RelativeVirtualAddress == 0)
                    continue;

                BlobReader il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();

                while (il.RemainingBytes > 0)
                {
                    int value = il.ReadByte();

                    if (value == 0xFE)
                        value = 0xFE00 | il.ReadByte();

                    OpCode code = s_OpCodes[value];
                    bool refused = code == OpCodes.Refanyval || code == OpCodes.Arglist || code == OpCodes.Jmp || code == OpCodes.Ckfinite;

                    switch (code.OperandType)
                    {
                        case OperandType.InlineNone: break;
                        case OperandType.ShortInlineBrTarget:
                        case OperandType.ShortInlineI:
                        case OperandType.ShortInlineVar: il.ReadByte(); break;
                        case OperandType.InlineVar: il.ReadInt16(); break;
                        case OperandType.InlineI8:
                        case OperandType.InlineR: il.ReadInt64(); break;
                        case OperandType.InlineSwitch: int cases = il.ReadInt32(); il.Offset += 4 * cases; break;
                        case OperandType.InlineSig:
                            // A function pointer to an instance method; C# makes only static ones.
                            var signature = (StandaloneSignatureHandle)MetadataTokens.EntityHandle(il.ReadInt32());
                            refused = metadata.GetBlobReader(metadata.GetStandaloneSignature(signature).Signature).ReadSignatureHeader().IsInstance;
                            break;
                        default: il.ReadInt32(); break;
                    }

                    if (refused)
                        places.Add(metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name) + "."
                            + metadata.GetString(method.Name) + ": " + code.Name);
                }
            }
        }

        return places;
    }

    static int TypedReferences(int value)
    {
        return __refvalue(__makeref(value), int);
    }

    static int VariableArguments(__arglist)
    {
        return new ArgIterator(__arglist).GetRemainingCount();
    }
}
