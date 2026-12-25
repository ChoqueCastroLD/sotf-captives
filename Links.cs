using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Captives;

// The wells of Water Wells, if that mod is there: thralls drink from them.
static class Wells
{
    static bool _looked;
    static System.Collections.IList _all;
    static FieldInfo _pos, _vol;

    public static Vector3? Near(Vector3 at, float r)
    {
        if (!_looked)
        {
            _looked = true;
            if (AccessTools.TypeByName("WaterWells.Wells") is { } wells && AccessTools.TypeByName("WaterWells.Well") is { } well)
            {
                _all = wells.GetField("All")?.GetValue(null) as System.Collections.IList;
                _pos = well.GetField("Pos");
                _vol = well.GetField("Vol");
            }
        }
        if (_all == null || _pos == null || _vol == null) return null;
        Vector3? best = null;
        var d = r * r;
        foreach (var w in _all)
        {
            if (_vol.GetValue(w) is not float and >= 1 || _pos.GetValue(w) is not Vector3 p || (p - at).sqrMagnitude is var x && x >= d) continue;
            d = x;
            best = p;
        }
        return best;
    }
}

// The colonies on the maps of Modern UI, if that mod is there: their borders and names.
static class Atlas
{
    delegate void Zone(string key, string name, float x, float z, float radius, Color colour);

    static bool _looked;
    static Zone _zone;
    static Action<string> _unzone;
    static readonly HashSet<string> Drawn = new();

    public static void Draw()
    {
        if (!_looked)
        {
            _looked = true;
            var api = AccessTools.TypeByName("Minimap.Api");
            if (api?.GetMethod("Zone") is { } z) _zone = (Zone)Delegate.CreateDelegate(typeof(Zone), z, false);
            if (api?.GetMethod("Unzone") is { } u) _unzone = (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), u, false);
        }
        if (_zone == null || _unzone == null) return;
        var now = Towns.All.ToDictionary(t => "Captives" + t.Id);
        foreach (var k in Drawn.Where(k => !now.ContainsKey(k)).ToList()) { _unzone(k); Drawn.Remove(k); }
        foreach (var (k, t) in now) { _zone(k, t.Name, t.Pos.x, t.Pos.z, t.Range, t.Dye); Drawn.Add(k); }
    }
}

// The soil of Garden Beds, if that mod is there: farmers water it and feed it. (On the host, which tells everyone.)
static class Earth
{
    static bool _looked;
    static MethodInfo _near, _handle, _now;
    static FieldInfo _wet, _rich;
    static object _water, _feed;

    static bool Here
    {
        get
        {
            if (_looked) return _handle != null;
            _looked = true;
            if (AccessTools.TypeByName("GardenBeds.Soil") is not { } soil || AccessTools.TypeByName("GardenBeds.Patch") is not { } patch) return false;
            _near = AccessTools.Method(soil, "Near", new[] { typeof(Vector3), typeof(float) });
            _now = AccessTools.PropertyGetter(soil, "Now");
            _wet = patch.GetField("Wet");
            _rich = patch.GetField("Rich");
            var handle = soil.GetMethod("Handle", BindingFlags.Public | BindingFlags.Static);
            if (_near == null || _now == null || _wet == null || _rich == null || handle == null || handle.GetParameters() is not { Length: 3 } p || !p[0].ParameterType.IsEnum) return false;
            if (!Enum.TryParse(p[0].ParameterType, "Water", out _water) || !Enum.TryParse(p[0].ParameterType, "Compost", out _feed)) return false;
            _handle = handle;
            return true;
        }
    }

    static bool Past(Vector3 at, FieldInfo until)
    {
        try { return Here && _near.Invoke(null, new object[] { at, 0.6f }) is { } p && (float)until.GetValue(p) < (float)_now.Invoke(null, null); }
        catch (Exception e) { Captives.Once(e); return false; }
    }

    public static bool Dry(Vector3 at) => Past(at, _wet);
    public static bool Poor(Vector3 at) => Past(at, _rich);

    static void Do(object kind, Vector3 at, int n)
    {
        try { if (Here) _handle.Invoke(null, new[] { kind, at, n }); }
        catch (Exception e) { Captives.Once(e); }
    }

    public static void Water(Vector3 at) => Do(_water, at, 4);
    public static void Feed(Vector3 at) => Do(_feed, at, 2);
}

// The vehicles of Joyride, if that mod is there: a tinker keeps their tanks full.
static class Motors
{
    static bool _looked;
    static System.Collections.IList _all;
    static FieldInfo _pos, _fuel, _spec, _engine;
    static MethodInfo _fill;

    public static bool Here
    {
        get
        {
            if (_looked) return _fill != null;
            _looked = true;
            if (AccessTools.TypeByName("Joyride.Garage") is not { } garage || AccessTools.TypeByName("Joyride.Vehicle") is not { } car) return false;
            _all = garage.GetField("All")?.GetValue(null) as System.Collections.IList;
            _pos = car.GetField("Pos");
            _fuel = car.GetField("Fuel");
            _spec = car.GetField("S");
            _engine = _spec?.FieldType.GetField("Engine");
            var fill = AccessTools.TypeByName("Joyride.Net")?.GetMethod("Fuel", BindingFlags.Public | BindingFlags.Static);
            if (_all == null || _pos == null || _fuel == null || _engine == null || fill?.GetParameters().Length != 3) return false;
            _fill = fill;
            return true;
        }
    }

    public sealed record Car(object Of, Vector3 Pos);

    public static Car Dry(Vector3 at, float r)
    {
        if (!Here) return null;
        Car best = null;
        var least = 0.76f;
        foreach (var v in _all)
        {
            if (v == null || _pos.GetValue(v) is not Vector3 p || Fx.Flat(p - at).sqrMagnitude > r * r || _fuel.GetValue(v) is not float fuel || fuel >= least || _engine.GetValue(_spec.GetValue(v)) is not true) continue;
            least = fuel;
            best = new Car(v, p);
        }
        return best;
    }

    public static void Fill(object car)
    {
        try { _fill?.Invoke(null, new[] { car, 0.25f, 1 }); }
        catch (Exception e) { Captives.Once(e); }
    }
}

// Gone Fishing's catch, if that mod is there: rare ones and whatever else hangs on a hook.
static class Waters
{
    static readonly int[] Rare = { 7401, 7402, 7403, 7404 }, Junk = { 415, 403, 405, 415, 506, 414 };
    static bool? _here;
    static bool Here => _here ??= SonsSdk.ItemTools.IsItemRegistered(7401);

    // What came up besides a common fish (0: nothing).
    public static int Hook(int grade)
    {
        if (!Here) return 0;
        var roll = UnityEngine.Random.value;
        return roll < 0.01f + 0.015f * grade ? Rare[UnityEngine.Random.Range(0, Rare.Length)] : roll < 0.14f ? Junk[UnityEngine.Random.Range(0, Junk.Length)] : 0;
    }
}
