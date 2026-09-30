using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using KairoMods.Protocol;

namespace KairoMods.SkyshipQuestStory;

internal sealed class GameControl : IDisposable
{
    internal sealed record Hook(string Type, string Method, string[] Parameters, string Returns,
        string Kind, string? Reader = null, bool Indexed = false, bool Static = false);
    private sealed record Binding(Hook Plan, MethodInfo? Reader);
    private sealed record Call(Binding Binding, object Owner, object[] Args, string Key, string Feature,
        FeatureState Setting, long Before, long Requested, string Identity);
    private static GameControl? current;
    private readonly Harmony harmony = new("snowcup.kairomods.skyshipqueststory.control");
    private readonly Dictionary<MethodBase, Binding> bindings = new();
    private readonly Dictionary<int, string> pointFeatures = new();
    private readonly ConcurrentQueue<string> messages = new();
    private readonly ControlState settings = new();
    private readonly ConsumptionGuard guard = new();
    private readonly ManualLogSource log;
    private readonly string directory;
    private readonly string session = Guid.NewGuid().ToString("N");
    private Type pointType = null!, inventoryType = null!;
    private bool attempted;
    private string? error;
    private long nextAttempt, sequence;
    private int mainThread, queued, dropped, errors;

    public GameControl(ManualLogSource log, string directory)
    {
        this.log = log; this.directory = directory; current = this;
        settings.Configure(ModConfiguration.Load(directory, 4424950, ControlState.FeatureIds, out var configError));
        if (configError != null) log.LogWarning("Saved configuration ignored; all features OFF | " + configError);
    }
    public ModControlResponse Handle(ModControlRequest request)
    {
        var reason = error;
        if (request.Protocol != ControlProtocol.Version) reason = "Unsupported protocol";
        else if (request.Action == "set")
        {
            if (reason == null) reason = settings.Configure(request.Features);
        }
        else if (request.Action != "status") reason = "Unknown command";
        return new(ControlProtocol.Version, 4424950, directory, session, error == null, settings.Snapshot(), reason);
    }
    private static unsafe bool NativeReady()
    {
        var klass = IL2CPP.GetIl2CppClass("Assembly-CSharp.dll", "main", "AppData");
        if (klass == IntPtr.Zero) return false;
        var field = IL2CPP.GetIl2CppField(klass, "apdat_");
        if (field == IntPtr.Zero) throw new MissingFieldException("main.AppData.apdat_");
        IntPtr pointer = IntPtr.Zero;
        IL2CPP.il2cpp_field_static_get_value(field, &pointer);
        return pointer != IntPtr.Zero;
    }
    public void Pump()
    {
        mainThread = Environment.CurrentManagedThreadId;
        if (!attempted && Environment.TickCount64 >= nextAttempt)
        {
            nextAttempt = Environment.TickCount64 + 1000;
            try { if (NativeReady()) { attempted = true; Install(); } }
            catch (Exception ex)
            {
                attempted = true; error = "Control setup failed; see log; restart required";
                harmony.UnpatchSelf(); log.LogError(error + " | " + ex);
            }
        }

        for (var i = 0; i < 20 && messages.TryDequeue(out var line); i++) { Interlocked.Decrement(ref queued); log.LogInfo(line); }
        var lost = Interlocked.Exchange(ref dropped, 0);
        if (lost > 0) log.LogWarning("Mod log buffer full | dropped=" + lost);
    }
    private void Install()
    {
        var assembly = Assembly.Load("Assembly-CSharp");
        pointType = assembly.GetType("game.Player+Point", true)!;
        inventoryType = assembly.GetType("data.BaseDataExt", true)!;
        using var stream = typeof(GameControl).Assembly.GetManifestResourceStream("ControlPlan.json")!;
        var plan = JsonSerializer.Deserialize<Hook[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        foreach (var hook in plan)
        {
            var type = assembly.GetType(hook.Type, true)!;
            var target = GameSignatures.Find(type, hook.Method, hook.Parameters, hook.Returns, hook.Static);
            if (hook.Kind == "access") continue;
            var reader = hook.Reader == null ? null : type.GetMethod(hook.Reader, hook.Indexed ? new[] { typeof(int) } : Type.EmptyTypes)
                ?? throw new MissingMethodException(hook.Type, hook.Reader);
            bindings.Add(target, new(hook, reader));
        }
        foreach (var (name, feature) in new[] { ("TYPE_MONEY", "moneyReverse"), ("TYPE_FOOD", "pointReverse"),
            ("TYPE_OIL", "pointReverse"), ("TYPE_MATERIAL", "pointReverse"), ("TYPE_MEDAL", "pointReverse") })
            pointFeatures.Add(Convert.ToInt32(pointType.GetProperty(name)!.GetValue(null)), feature);
        var secureType = pointType.GetProperty("valueMax_")!.PropertyType.GetGenericArguments()[0];
        if (secureType.GetProperty("Value")?.PropertyType != typeof(long)) throw new MissingMemberException("XLong.Value");
        foreach (var target in bindings.Keys)
            harmony.Patch(target, new HarmonyMethod(typeof(GameControl), nameof(Before)),
                finalizer: new HarmonyMethod(typeof(GameControl), nameof(Finish)));
        log.LogInfo($"Skyship control hooks ready | hooks={bindings.Count} | features={ControlState.FeatureIds.Length} | default OFF | actual spending | no hotkeys");
    }
    private static string NativeType(object owner)
    {
        var klass = IL2CPP.il2cpp_object_get_class(((Il2CppObjectBase)owner).Pointer);
        return Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_namespace(klass)) + "." + Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(klass));
    }
    private static long Read(Binding binding, object owner, object[] args) => Convert.ToInt64(binding.Reader!.Invoke(owner, binding.Plan.Indexed ? new[] { args[0] } : null));
    private static object Property(object owner, string name) => owner.GetType().GetProperty(name)!.GetValue(owner)!;
    private static void Before(object __instance, MethodBase __originalMethod, object[] __args, out Call? __state)
    {
        __state = null;
        var self = current;
        if (self == null) return;
        if (Environment.CurrentManagedThreadId != self.mainThread) return;
        string? entered = null;
        try
        {
            var binding = self.bindings[__originalMethod];
            var plan = binding.Plan;
            if (plan.Kind == "lifecycle")
            {
                self.guard.BeginLoad();
                __state = new(binding, __instance, __args, "", "", new(), 0, 0, "");
                return;
            }
            object owner = plan.Kind == "point" && plan.Type == "game.Player" ? Property(__instance, "point_") : __instance;
            var feature = plan.Kind switch {
                "point" => self.pointFeatures.GetValueOrDefault(Convert.ToInt32(__args[0])),
                "inventory" => ControlState.InventoryFeature(NativeType(owner)),
                _ => null };
            if (feature == null) return;
            var key = feature + ":" + plan.Kind + ":" + (plan.Indexed ? Convert.ToString(__args[0]) : "") + "@" + ((Il2CppObjectBase)owner).Pointer.ToString("X");
            var absolute = plan.Method.StartsWith("Set", StringComparison.Ordinal) || plan.Method == "set_Num";
            if (!self.guard.Enter(key)) return;
            entered = key;
            var before = Read(binding, __instance, __args);
            var amount = Convert.ToInt64(__args[plan.Indexed ? 1 : 0]);
            var requested = absolute ? (amount < before ? -1 : 0) : amount;
            var identity = key;
            if (plan.Kind == "inventory") identity += ":" + Property(__instance, "id_") + ":" + Property(__instance, "Name");
            __state = new(binding, __instance, __args, key, feature, self.settings.Get(feature), before, requested, Clean(identity));
        }
        catch (Exception ex) { if (entered != null) self.guard.Exit(entered); self.Report(ex); }
    }
    private long Maximum(Call call)
    {
        switch (call.Binding.Plan.Kind)
        {
            case "point":
                // Native money assignment bypasses valueMax_; preserve the nonnegative Int64 range.
                if (call.Feature == "moneyReverse") return long.MaxValue;
                var point = call.Binding.Plan.Type == "game.Player" ? Property(call.Owner, "point_") : call.Owner;
                var array = Property(point, "valueMax_");
                var indexer = array.GetType().GetProperty("Item", new[] { typeof(int) })!;
                var secure = indexer.GetValue(array, new[] { call.Args[0] })!;
                return Convert.ToInt64(Property(secure, "Value"));
            case "inventory": return Convert.ToInt64(inventoryType.GetProperty("MaxNum")!.GetValue(call.Owner));
            default: return 0;
        }
    }
    private void Write(Call call, long value)
    {
        switch (call.Binding.Plan.Kind)
        {
            case "point":
                var point = call.Binding.Plan.Type == "game.Player" ? Property(call.Owner, "point_") : call.Owner;
                pointType.GetMethod("SetValue")!.Invoke(point, new object[] { call.Args[0], value }); break;
            case "inventory": inventoryType.GetProperty("Num")!.SetValue(call.Owner, checked((int)value)); break;
        }
    }
    private static Exception? Finish(Exception? __exception, Call? __state)
    {
        var self = current;
        if (self == null || __state == null) return __exception;
        var call = __state;
        if (call.Binding.Plan.Kind == "lifecycle") { self.guard.EndLoad(); return __exception; }
        try
        {
            if (__exception != null) return __exception;
            var after = Read(call.Binding, call.Owner, call.Args);
            long refund = 0;
            if (call.Before > after && call.Requested < 0 && call.Setting.Enabled)
            {
                var maximum = self.Maximum(call);
                refund = ControlState.Refund(call.Before, after, call.Requested, call.Setting, maximum);
                if (refund > 0)
                {
                    self.guard.Refunding = true;
                    try { self.Write(call, checked(after + refund)); }
                    finally { self.guard.Refunding = false; }
                    var actual = Read(call.Binding, call.Owner, call.Args);
                    if (actual != after + refund) self.Enqueue("Mod reversal limited | resource=" + call.Feature + " | requested=" + (after + refund) + " | actual=" + actual);
                    refund = actual - after; after = actual;
                }
                else self.Enqueue(FormattableString.Invariant($"Mod reversal skipped | resource={call.Feature} | owner={call.Identity} | before={call.Before} | after={after} | maximum={maximum} | multiplier={call.Setting.Multiplier} | target={(decimal)call.Before + ((decimal)call.Before - after) * call.Setting.Multiplier} | reason=game limit or unsupported balance"));
            }
            if (after != call.Before || refund != 0)
                self.Enqueue(FormattableString.Invariant($"ResourceResult | time={DateTimeOffset.Now:O} | id={++self.sequence} | resource={call.Feature} | owner={call.Identity} | before={call.Before} | after={after} | delta={(decimal)after - call.Before} | refund={refund} | requested={call.Requested} | method={call.Binding.Plan.Method}"));
        }
        catch (Exception ex) { self.Report(ex); }
        finally { self.guard.Exit(call.Key); }
        return __exception;
    }
    private static string Clean(string value) => value.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
    private void Report(Exception ex) { if (++errors <= 10) Enqueue("Mod operation failed | " + Clean(ex.GetBaseException().Message)); }
    private void Enqueue(string line)
    {
        if (Interlocked.Increment(ref queued) > 500) { Interlocked.Decrement(ref queued); Interlocked.Increment(ref dropped); return; }
        messages.Enqueue(line);
    }
    public void Dispose() { harmony.UnpatchSelf(); current = null; }
}
