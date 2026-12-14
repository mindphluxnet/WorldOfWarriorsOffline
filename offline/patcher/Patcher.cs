// Kommandozeile fuer build.sh; die eigentliche Logik steht in PatchCore.cs.
//
//   mono Patcher.exe stub <in.dll> <out.dll>
//   mono Patcher.exe full <stub.dll> <WarriorsOffline.dll> <out.dll>
using System;
using Mono.Cecil;

static class Patcher
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "stub")
            {
                var asm = Read(args[1]);
                PatchCore.Stub(asm);
                asm.Write(args[2]);
                Console.WriteLine("stub ok: " + args[2]);
                return 0;
            }
            if (args.Length == 4 && args[0] == "full")
            {
                var asm = Read(args[1]);
                PatchCore.Full(asm, AssemblyDefinition.ReadAssembly(args[2]), s => Console.WriteLine("  " + s));
                asm.Write(args[3]);
                Console.WriteLine("full ok: " + args[3]);
                return 0;
            }
            if (args.Length == 3 && args[0] == "refasm")
            {
                var asm = Read(args[1]);
                MakeReference(asm);
                asm.Write(args[2]);
                Console.WriteLine("refasm ok: " + args[2]);
                return 0;
            }
            Console.Error.WriteLine("usage: Patcher stub <in> <out> | full <stub> <WarriorsOffline.dll> <out> | refasm <in> <out>");
            return 2;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("PATCH FAILED: " + e);
            return 1;
        }
    }

    // Referenz-Assembly: nur Signaturen, jeder Methodenrumpf wird "throw null", Ressourcen fliegen raus.
    // Reicht zum Kompilieren von WarriorsOffline.dll, enthaelt aber keinen Spielcode.
    static void MakeReference(AssemblyDefinition asm)
    {
        foreach (var mod in asm.Modules)
        {
            mod.Resources.Clear();
            foreach (var type in mod.GetTypes())
                foreach (var m in type.Methods)
                {
                    if (!m.HasBody) continue;
                    var body = m.Body;
                    body.Instructions.Clear();
                    body.ExceptionHandlers.Clear();
                    body.Variables.Clear();
                    body.InitLocals = false;
                    var il = body.GetILProcessor();
                    il.Emit(Mono.Cecil.Cil.OpCodes.Ldnull);
                    il.Emit(Mono.Cecil.Cil.OpCodes.Throw);
                }
        }
    }

    static AssemblyDefinition Read(string path)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
        return AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
    }
}
