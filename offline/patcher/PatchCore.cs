// Patch-Logik fuer Assembly-CSharp.dll von World of Warriors 1.13.1.
// Wird von Patcher.cs (build.sh) und vom verteilbaren Installer (offline/installer) genutzt.
using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class PatchCore
{
    static MethodDefinition Method(TypeDefinition t, string name, int paramCount = -1)
    {
        var m = t.Methods.SingleOrDefault(x => x.Name == name && (paramCount < 0 || x.Parameters.Count == paramCount));
        if (m == null) throw new Exception("Methode nicht gefunden: " + t.FullName + "::" + name);
        return m;
    }

    // Fuegt BaseHttpWebServiceRequest.OfflineComplete(string body, int status, int error) hinzu.
    // Gegen diese Version wird WarriorsOffline.dll kompiliert.
    public static void Stub(AssemblyDefinition asm)
    {
        var mod = asm.MainModule;
        var baseReq = mod.GetType("BaseHttpWebServiceRequest");
        if (baseReq.Methods.Any(m => m.Name == "OfflineComplete")) throw new Exception("bereits gepatcht");

        var responseData = baseReq.Fields.Single(f => f.Name == "_responseData");
        var success = Method(baseReq, "Success", 0);
        var failure = Method(baseReq, "Failure", 1);
        var startNext = Method(baseReq, "StartNextInQueue", 0);

        // public void OfflineComplete(string body, int status, int error)
        // {
        //     _responseData = body;
        //     if (status >= 200 && status < 300) Success(); else Failure((ServiceReturnError)error);
        //     StartNextInQueue();
        // }
        var m = new MethodDefinition("OfflineComplete", MethodAttributes.Public | MethodAttributes.HideBySig, mod.TypeSystem.Void);
        m.Parameters.Add(new ParameterDefinition("body", ParameterAttributes.None, mod.TypeSystem.String));
        m.Parameters.Add(new ParameterDefinition("status", ParameterAttributes.None, mod.TypeSystem.Int32));
        m.Parameters.Add(new ParameterDefinition("error", ParameterAttributes.None, mod.TypeSystem.Int32));
        var il = m.Body.GetILProcessor();
        var fail = il.Create(OpCodes.Ldarg_0);
        var next = il.Create(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, responseData);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Ldc_I4, 200);
        il.Emit(OpCodes.Blt, fail);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Ldc_I4, 300);
        il.Emit(OpCodes.Bge, fail);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Callvirt, success);
        il.Emit(OpCodes.Br, next);
        il.Append(fail);
        il.Emit(OpCodes.Ldarg_3);
        il.Emit(OpCodes.Callvirt, failure);
        il.Append(next);
        il.Emit(OpCodes.Call, startNext);
        il.Emit(OpCodes.Ret);
        baseReq.Methods.Add(m);
    }

    // Erwartet eine Assembly, auf die Stub() bereits angewendet wurde.
    //   - InternalRequest(): fragt zuerst WarriorsOffline.OfflineServer.TryHandle(this)
    //   - HttpServiceRequest.get_VerifyResponseSignatures(): immer false
    //   - Application.internetReachability: immer "per WLAN erreichbar"
    //   - IAPManager: Echtgeld-Kaeufe -> Muenz-Kaeufe (WarriorsOffline.OfflineIAP)
    public static void Full(AssemblyDefinition asm, AssemblyDefinition offline, Action<string> log)
    {
        var mod = asm.MainModule;
        var serverType = offline.MainModule.GetType("WarriorsOffline.OfflineServer");
        if (serverType == null) throw new Exception("WarriorsOffline.OfflineServer fehlt");
        var tryHandle = mod.ImportReference(Method(serverType, "TryHandle", 1));

        // 1) Hook am Anfang von InternalRequest()
        var baseReq = mod.GetType("BaseHttpWebServiceRequest");
        var internalRequest = Method(baseReq, "InternalRequest", 0);
        var il = internalRequest.Body.GetILProcessor();
        var first = internalRequest.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, il.Create(OpCodes.Call, tryHandle));
        il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
        il.InsertBefore(first, il.Create(OpCodes.Ret));

        // 2) Signaturpruefung der Server-Antworten abschalten
        var httpReq = mod.GetType("HttpServiceRequest");
        var verify = Method(httpReq, "get_VerifyResponseSignatures", 0);
        verify.Body.Instructions.Clear();
        verify.Body.ExceptionHandlers.Clear();
        verify.Body.Variables.Clear();
        var vil = verify.Body.GetILProcessor();
        vil.Emit(OpCodes.Ldc_I4_0);
        vil.Emit(OpCodes.Ret);

        // 3) Application.internetReachability -> ReachableViaLocalAreaNetwork (2)
        int replaced = 0;
        foreach (var type in mod.GetTypes())
            foreach (var method in type.Methods.Where(x => x.HasBody))
                foreach (var ins in method.Body.Instructions)
                {
                    var mr = ins.Operand as MethodReference;
                    if (ins.OpCode == OpCodes.Call && mr != null && mr.Name == "get_internetReachability"
                        && mr.DeclaringType.FullName == "UnityEngine.Application")
                    {
                        ins.OpCode = OpCodes.Ldc_I4_2;
                        ins.Operand = null;
                        replaced++;
                    }
                }
        log("internetReachability ersetzt: " + replaced + "x");

        // 4) Google Play Billing durch Muenz-Kaeufe ersetzen
        var iapType = offline.MainModule.GetType("WarriorsOffline.OfflineIAP");
        if (iapType == null) throw new Exception("WarriorsOffline.OfflineIAP fehlt");
        var iapManager = mod.GetType("IAPManager");
        Redirect(mod, iapManager, "get_HasProducts", iapType, "HasProducts", log);
        Redirect(mod, iapManager, "get_IsReady", iapType, "IsReady", log);
        Redirect(mod, iapManager, "get_RequestingProducts", iapType, "RequestingProducts", log);
        Redirect(mod, iapManager, "GetFormatedPrice", iapType, "GetFormatedPrice", log);
        Redirect(mod, iapManager, "RefreshProductDetails", iapType, "RefreshProductDetails", log);
        Redirect(mod, iapManager, "PurchaseItem", iapType, "PurchaseItem", log);

        // 5) Angebots-Popups (Einsteiger-Paket usw.) haben fest eingebaute Echtgeld-Preise im Prefab
        //    ("£3.99") -> nach Show() durch den Muenzpreis ersetzen
        Postfix(mod, mod.GetType("OfferPopup`1"), "Show", iapType, "FixOfferPrices", log);

        // 6) Vollbild (Navigationsleiste ausblenden, Display-Cutout nutzen) beim Start und nach jeder Pause
        var fullScreen = offline.MainModule.GetType("WarriorsOffline.FullScreen");
        if (fullScreen == null) throw new Exception("WarriorsOffline.FullScreen fehlt");
        var session = mod.GetType("SessionAnalytics");
        Postfix(mod, session, "Awake", fullScreen, "Apply", log);
        Postfix(mod, session, "OnApplicationPause", fullScreen, "Apply", log);
    }

    // Haengt an jedes "ret" einer void-Instanzmethode einen Aufruf Target(this) an.
    // Das ret selbst wird zu ldarg.0 umgebaut, damit Sprungziele erhalten bleiben.
    static void Postfix(ModuleDefinition mod, TypeDefinition type, string methodName, TypeDefinition targetType, string targetName, Action<string> log)
    {
        var method = Method(type, methodName);
        if (method.ReturnType.FullName != "System.Void") throw new Exception("Postfix nur fuer void: " + methodName);
        var target = mod.ImportReference(targetType.Methods.Single(m => m.Name == targetName && m.IsStatic && m.Parameters.Count == 1));
        var il = method.Body.GetILProcessor();
        foreach (var ret in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
        {
            ret.OpCode = OpCodes.Ldarg_0;
            ret.Operand = null;
            var call = il.Create(OpCodes.Call, target);
            il.InsertAfter(ret, call);
            il.InsertAfter(call, il.Create(OpCodes.Ret));
        }
        log("postfix: " + type.Name + "." + methodName + " -> " + targetType.Name + "." + targetName);
    }

    // Ersetzt den Rumpf einer Instanzmethode durch: return Target(this, arg1, ...);
    static void Redirect(ModuleDefinition mod, TypeDefinition type, string methodName, TypeDefinition targetType, string targetName, Action<string> log)
    {
        var method = Method(type, methodName);
        var target = targetType.Methods.Single(m => m.Name == targetName && m.IsStatic
                                                   && m.Parameters.Count == method.Parameters.Count + 1);
        var body = method.Body;
        body.Instructions.Clear();
        body.ExceptionHandlers.Clear();
        body.Variables.Clear();
        body.InitLocals = false;
        var il = body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        for (int i = 0; i < method.Parameters.Count; i++)
            il.Emit(OpCodes.Ldarg, method.Parameters[i]);
        il.Emit(OpCodes.Call, mod.ImportReference(target));
        il.Emit(OpCodes.Ret);
        log("umgeleitet: " + type.Name + "." + methodName + " -> " + targetType.Name + "." + targetName);
    }
}
