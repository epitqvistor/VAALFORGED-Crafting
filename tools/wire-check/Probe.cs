using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using LocalExile.Client.Host.Loading;
using LocalExile.Client.Sdk.Protocol;

namespace WireCheck;

/// <summary>Runs inside the installed LECE host, started by check.py. Every message goes through LECE's serializer and the mod's
/// (<c>ForgeJson</c>, the same code as in the server half) in the direction it has in the game. The samples are JSON as the server
/// half writes it; what is read is written again by ForgeJson and must be the same text.</summary>
public static class Probe
{
    static readonly string State = """{"itemId":12,"revision":3,"rarity":2,"corrupted":false,"title":"Storm Shell","baseName":"Vaal Regalia","""
        + """ "fields":[{"index":0,"suffix":false,"filled":true,"locked":false,"name":"Hale","tier":7,"tiers":8,"lines":["+45 to maximum Life","a \"b\""],"range":"40-49"}],"""
        + """ "currencies":[""" + string.Join(",", "Transmutation Augmentation Regal Exalted Alteration Chaos Conflict Divine Annulment Vaal".Split(' ')
            .Select(c => $$"""{"currency":"{{c}}","count":4,"refusals":[null,"This field is empty."]}""")) + """],"refusal":null}""";

    static readonly (string Type, string Json)[] ToServer =
    [
        ("BenchOpened", """{"contract":3}"""),
        ("CloseForge", """{"session":5}"""),
        ("SelectItem", """{"session":5,"itemId":52872}"""),
        ("PoolRequest", """{"session":5,"revision":7,"field":1,"page":0}"""),
        .. "Transmutation Augmentation Regal Exalted Alteration Chaos Conflict Divine Annulment Vaal".Split(' ').Select(c =>
            ("ForgeRequest", $$"""{"session":5,"request":1,"itemId":52872,"revision":7,"field":1,"currency":"{{c}}"}""")),
    ];

    static readonly (string Type, string Json)[] ToClient =
    [
        ("OpenForge", """{"session":5}"""),
        ("CloseForge", """{"session":5}"""),
        ("StateMessage", """{"session":5,"state":null}"""),
        ("StateMessage", $$"""{"session":5,"state":{{State}}}"""),
        ("ForgeResult", """{"session":5,"request":1,"done":false,"message":"It is gone.","state":null}"""),
        ("ForgeResult", $$"""{"session":5,"request":1,"done":true,"message":"Rerolled.","state":{{State}}}"""),
        ("PoolPage", """{"session":5,"revision":7,"field":1,"page":0,"pages":2,"families":[{"text":"+# to maximum Life","chance":0.25,"tiers":[{"name":"Hale","level":18,"lines":["+(40-49) to maximum Life"],"chance":0.125}]}]}"""),
    ];

    /// <summary>The number of failures; the lines go to <c>result.txt</c> in the folder.</summary>
    [UnmanagedCallersOnly]
    public static int Run(nint folder)
    {
        string work = Marshal.PtrToStringUni(folder)!;
        var lines = new StringBuilder();
        int failures;
        try
        {
            failures = Check(work, lines);
        }
        catch (Exception ex)
        {
            lines.AppendLine($"FAIL {ex}");
            failures = 1;
        }
        File.WriteAllText(Path.Combine(work, "result.txt"), lines.ToString());
        return failures;
    }

    static int Check(string work, StringBuilder lines)
    {
        Assembly mod = new ClientModLoadContext("vaalforged-crafting", work, Path.Combine(work, "shadow"))
            .LoadShadowCopy(Path.Combine(work, "vaalforged-crafting.Client.dll"));
        Type json = mod.GetType("Vaalytics.Mods.Forge.ForgeJson", throwOnError: true)!;
        MethodInfo read = json.GetMethod("TryRead")!, write = json.GetMethod("Write")!;
        MethodInfo pack = typeof(MessageCodec).GetMethod("CreateTypedEnvelope")!, unpack = typeof(MessageCodec).GetMethod("DeserializePayload")!;

        // As in the game: LECE has a copy of System.Text.Json of its own, and does not see the mod's attributes of it.
        Assembly own = typeof(JsonSerializer).Assembly;
        Assembly mods = AssemblyLoadContext.GetLoadContext(mod)!.LoadFromAssemblyName(own.GetName());
        lines.AppendLine($"System.Text.Json of LECE and of the mod: {(own == mods ? "the same copy (NOT as in the game)" : "two copies, as in the game")}");

        int failures = own == mods ? 1 : 0;
        foreach (var (direction, samples) in new[] { ("client -> server", ToServer), ("server -> client", ToClient) })
            foreach (var (name, sample) in samples)
            {
                Type type = mod.GetType($"Vaalytics.Mods.Forge.{name}", throwOnError: true)!;
                string text = "", problem = "";
                try
                {
                    object message = Read(type, sample) ?? throw new InvalidOperationException("the sample cannot be read");
                    string expected = Write(type, message);
                    object? arrived;
                    if (samples == ToServer)
                    {
                        text = ((ModEnvelope)pack.MakeGenericMethod(type).Invoke(null, ["vaalforged-crafting", message, null, 7L])!).PayloadJson;
                        arrived = Read(type, text);
                    }
                    else
                    {
                        text = expected;
                        var envelope = (ModEnvelope)pack.MakeGenericMethod(type).Invoke(null, ["vaalforged-crafting", message, null, 7L])!;
                        arrived = unpack.MakeGenericMethod(type).Invoke(null, [envelope with { PayloadJson = text }]);
                    }
                    if (arrived is null) problem = "is refused";
                    else if (Write(type, arrived) is var back && back != expected) problem = $"arrives as {back}";
                }
                catch (Exception ex)
                {
                    problem = $"fails: {(ex as TargetInvocationException)?.InnerException ?? ex}";
                }
                if (problem.Length > 0) failures++;
                lines.AppendLine($"{(problem.Length > 0 ? "FAIL" : "ok  ")} {direction} {name} {(text.Length > 120 ? text[..120] + "..." : text)} {problem}");
            }
        return failures;

        object? Read(Type type, string text)
        {
            object?[] arguments = [text, null];
            return (bool)read.MakeGenericMethod(type).Invoke(null, arguments)! ? arguments[1] : null;
        }

        string Write(Type type, object message) => (string)write.MakeGenericMethod(type).Invoke(null, [message])!;
    }
}
