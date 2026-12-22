using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;

[BepInPlugin(Id,"Perk RU","1.0.0")]
[BepInDependency("tntt.whiteknuckle.ru")]
public sealed class PerkRu : BaseUnityPlugin {
    const string Id = "dakilir.whiteknuckle.perkru";
    static Func<string,bool,string> exact;
    Harmony patches;
    void Awake() {
        var method = AccessTools.Method("WhiteKnuckleRu.Translator:ExactOrUpper");
        exact = (Func<string,bool,string>)Delegate.CreateDelegate(typeof(Func<string,bool,string>),method);
        if(Translate("Fractal Implant")=="Fractal Implant") {
            Logger.LogWarning("Extended dictionary not loaded");
            return;
        }
        patches = new Harmony(Id);
        try {
            foreach(string name in new[]{"GetTitle","GetDescription"})
                patches.Patch(AccessTools.DeclaredMethod(typeof(Perk),name),transpiler:new HarmonyMethod(typeof(PerkRu),"BeforeFormatting"));
            Logger.LogInfo("RU perk titles and descriptions ready");
        } catch {patches.UnpatchSelf();throw;}
    }
    static string Translate(string text) {
        return string.IsNullOrEmpty(text) ? text : exact(text,false) ?? text;
    }
    static IEnumerable<CodeInstruction> BeforeFormatting(IEnumerable<CodeInstruction> instructions) {
        foreach(var op in instructions) {
            if(op.opcode==OpCodes.Ldstr) {
                string s=(string)op.operand;
                if(s.Contains("Trinket\n") || s.Contains("Binding\n"))
                    op.operand=s.Replace("Trinket\n","Талисман\n").Replace("Binding\n","Обет\n");
            }
            yield return op;
            var f=op.operand as FieldInfo;
            if(op.opcode==OpCodes.Ldfld && f!=null && f.DeclaringType==typeof(Perk)
                && (f.Name=="title" || f.Name=="description" || f.Name=="flavorText"))
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(PerkRu),"Translate"));
        }
    }
    void OnDestroy() {if(patches!=null) patches.UnpatchSelf();}
}
