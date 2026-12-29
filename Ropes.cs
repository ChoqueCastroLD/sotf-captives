using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// A rope between two moving points. It hangs, swings and pulls tight; the sums are done on plain numbers because every
// Vector3 operation is a call into the game.
public sealed class Cord
{
    const int N = 14;
    readonly float[] _x = new float[N], _y = new float[N], _z = new float[N], _px = new float[N], _py = new float[N], _pz = new float[N];
    readonly Il2CppStructArray<Vector3> _out = new(N);
    LineRenderer _line;
    bool _on;

    static Material _mat;

    static Material Hemp()
    {
        if (_mat) return _mat;
        _mat = new Material(Shader.Find("HDRP/Lit")) { name = "CaptivesHemp", hideFlags = HideFlags.HideAndDontSave };
        _mat.SetColor("_BaseColor", Color);
        _mat.SetFloat("_Smoothness", 0.05f);
        // Strands twisted around each other, one turn every 5 cm.
        var t = new Texture2D(16, 16, TextureFormat.RGBA32, true) { name = "CaptivesHemp", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat };
        for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
            {
                var v = 0.3f + 0.7f * MathF.Pow(MathF.Sin((x + y) % 16 / 16f * MathF.PI), 0.7f);
                t.SetPixel(x, y, new Color(v, v, v, 1));
            }
        t.Apply();
        _mat.SetTexture("_BaseColorMap", t);
        _mat.SetTextureScale("_BaseColorMap", new Vector2(20, 1));
        return _mat;
    }

    public static Color Color = new(0.66f, 0.5f, 0.31f);
    public static float Width = 0.028f, Girth = 0.24f;

    public static LineRenderer Line(string name, int points, float width)
    {
        var go = new GameObject(name);
        var l = go.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.sharedMaterial = Hemp();
        l.widthMultiplier = width;
        l.textureMode = LineTextureMode.Tile;
        l.positionCount = points;
        l.numCornerVertices = 2;
        l.generateLightingData = true;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        Object.DontDestroyOnLoad(go);
        return l;
    }

    public void Hide()
    {
        if (!_on) return;
        _on = false;
        if (_line) _line.enabled = false;
    }

    public void Cut()
    {
        if (_line) Object.Destroy(_line.gameObject);
        _line = null;
        _on = false;
    }

    // floor: the height nothing hangs below. body: whoever wears it (it goes around them, not through them).
    public void Step(Vector3 a, Vector3 b, float length, float floor, Vector3 body)
    {
        if (!_line) _line = Line("CaptiveRope", N, Width);
        float ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z;
        float dx = bx - ax, dy = by - ay, dz = bz - az;
        var far = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        float J(int i, float x, float y, float z) => (_x[i] - x) * (_x[i] - x) + (_y[i] - y) * (_y[i] - y) + (_z[i] - z) * (_z[i] - z);
        if (!_on || J(0, ax, ay, az) > 4 || J(N - 1, bx, by, bz) > 4)
        {
            // Just tied, or someone was moved: it starts out hanging.
            var sag = MathF.Min(0.6f, MathF.Sqrt(MathF.Max(0, length * length - far * far)) * 0.5f);
            for (var i = 0; i < N; i++)
            {
                var t = i / (N - 1f);
                _px[i] = _x[i] = ax + dx * t;
                _py[i] = _y[i] = MathF.Max(floor, ay + dy * t - sag * 4 * t * (1 - t));
                _pz[i] = _z[i] = az + dz * t;
            }
            _on = true;
            _line.enabled = true;
        }
        var dt = MathF.Min(Time.deltaTime, 0.034f);
        var g = 9.8f * dt * dt;
        for (var i = 1; i < N - 1; i++)
        {
            float x = _x[i], y = _y[i], z = _z[i];
            _x[i] += (x - _px[i]) * 0.965f;
            _y[i] += (y - _py[i]) * 0.965f - g;
            _z[i] += (z - _pz[i]) * 0.965f;
            _px[i] = x;
            _py[i] = y;
            _pz[i] = z;
        }
        _x[0] = ax; _y[0] = ay; _z[0] = az;
        _x[N - 1] = bx; _y[N - 1] = by; _z[N - 1] = bz;
        var seg = MathF.Max(length, far) / (N - 1);
        for (var k = 0; k < 10; k++)
            for (var i = 0; i < N - 1; i++)
            {
                float ex = _x[i + 1] - _x[i], ey = _y[i + 1] - _y[i], ez = _z[i + 1] - _z[i];
                var m = MathF.Sqrt(ex * ex + ey * ey + ez * ez);
                if (m <= seg || m < 1e-4f) continue;
                var c = (m - seg) / m;
                float w0 = i == 0 ? 0 : i + 1 == N - 1 ? 1 : 0.5f, w1 = i + 1 == N - 1 ? 0 : i == 0 ? 1 : 0.5f;
                _x[i] += ex * c * w0; _y[i] += ey * c * w0; _z[i] += ez * c * w0;
                _x[i + 1] -= ex * c * w1; _y[i + 1] -= ey * c * w1; _z[i + 1] -= ez * c * w1;
            }
        float ox = body.x, oz = body.z;
        for (var i = 0; i < N; i++)
        {
            if (i > 0 && i < N - 1)
            {
                float cx = _x[i] - ox, cz = _z[i] - oz, r = cx * cx + cz * cz;
                if (r < Girth * Girth && r > 1e-6f) { r = Girth / MathF.Sqrt(r); _x[i] = ox + cx * r; _z[i] = oz + cz * r; }
                if (_y[i] < floor) { _y[i] = floor; _px[i] = _x[i]; _pz[i] = _z[i]; }
            }
            _out[i] = new Vector3 { x = _x[i], y = _y[i], z = _z[i] };
        }
        _line.SetPositions(_out);
    }
}

public partial class Captive
{
    Cord _cord;
    LineRenderer _knot;
    float _tiedW;
    readonly Il2CppStructArray<Vector3> _coil = new(22);

    // The rope from its wrists to your hand, to your belt while it is in the bag, or to the post.
    void Ropes(bool close)
    {
        var bound = R.Stage == Stage.Bound;
        var leader = bound ? Camp.Player(Owner) : null;
        if (!close || !_hand || Leaving || R.Stage > Stage.Tied || bound && (!leader || Waiting > 0))
        {
            _cord?.Hide();
            if (_knot) _knot.enabled = false;
            _tiedW = 0;
            return;
        }
        var wrists = Wrists();
        _cord ??= new Cord();
        if (bound) _cord.Step(wrists, Camp.InHand(Owner) ? Hand(leader) : Belt(leader), 4.2f, Mathf.Min(Pos.y, leader.position.y) + 0.03f, Pos);
        else _cord.Step(wrists, Anchor + Vector3.up * 0.9f, 1.7f, Pos.y + 0.03f, Pos);
    }

    void Unrope()
    {
        _cord?.Cut();
        _cord = null;
        if (_knot) Object.Destroy(_knot.gameObject);
        _knot = null;
        _tiedW = 0;
    }

    static readonly Dictionary<IntPtr, Transform> Hands = new();

    // The hand a player holds the rope in.
    static Vector3 Hand(Transform player)
    {
        if (!Hands.TryGetValue(player.Pointer, out var h) || !h)
        {
            var an = player == Camp.Self ? LocalPlayer.Animator : player.GetComponentInChildren<Animator>();
            h = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (Hands.Count > 32) Hands.Clear();
            if (h) Hands[player.Pointer] = h;
        }
        return h ? h.position : player.position + Vector3.up * 1.05f + player.right * 0.28f + player.forward * 0.25f;
    }

    static readonly Dictionary<IntPtr, Transform> Hips = new();

    static Vector3 Belt(Transform player)
    {
        if (!Hips.TryGetValue(player.Pointer, out var h) || !h)
        {
            var an = player == Camp.Self ? LocalPlayer.Animator : player.GetComponentInChildren<Animator>();
            h = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (Hips.Count > 32) Hips.Clear();
            if (h) Hips[player.Pointer] = h;
        }
        return (h ? h.position : player.position + Vector3.up * 0.95f) + player.right * 0.17f - player.forward * 0.05f;
    }

    // ---- bound wrists ----

    Transform _upR, _lowR, _upL, _lowL, _hip, _chest;
    float _busyAt;
    bool _busy;

    bool On(string param) => _params.TryGetValue(param, out var h) && _an.GetBool(h);

    public static Vector3 WristAt = new(0, -0.12f, 0.3f);
    public static float WristGap = 0.045f;

    // Brings both wrists together in front of the belly, over whatever the animation does, and winds the rope around them.
    Vector3 Wrists()
    {
        if (Time.time > _busyAt)
        {
            _busyAt = Time.time + 0.2f;
            _busy = Camp.Host ? On("Sleep") || On("EatFood") || On("InvestigateBush") || On("Dying") : R.Down > 0 || _told != null && BothHands.Contains(_told.Hash_Recv);
        }
        var free = _busy || Brain || !_upR || !_upL || !_handL || !_lowR || !_lowL;
        _tiedW = Mathf.MoveTowards(_tiedW, free ? 0 : 1, Time.deltaTime * 3);
        if (_tiedW > 0)
        {
            var body = A.transform;
            var chest = Chest;
            var at = Vector3.Lerp((_hand.position + _handL.position) / 2, chest + body.rotation * WristAt, 0.75f);
            var side = body.right * WristGap;
            Ik(_upR, _lowR, _hand, Vector3.Lerp(_hand.position, at + side, _tiedW));
            Ik(_upL, _lowL, _handL, Vector3.Lerp(_handL.position, at - side, _tiedW));
        }
        var mid = _handL && _tiedW > 0.5f ? (_hand.position + _handL.position) / 2 : _hand.position;
        Coil(mid);
        return mid;
    }

    void Coil(Vector3 mid)
    {
        if (!_knot) _knot = Cord.Line("CaptiveKnot", _coil.Length, Cord.Width * 0.8f);
        _knot.enabled = _tiedW > 0.5f;
        if (!_knot.enabled) return;
        // Three turns around both wrists, along the forearms.
        var axis = (_hand.position - _lowR.position + _handL.position - _lowL.position).normalized;
        var u = A.transform.right;
        var v = Vector3.Cross(axis, u).normalized;
        for (var i = 0; i < _coil.Length; i++)
        {
            var t = i / (_coil.Length - 1f);
            var a = t * Mathf.PI * 6;
            _coil[i] = mid + u * (Mathf.Cos(a) * (WristGap + 0.045f)) + v * (Mathf.Sin(a) * 0.045f) - axis * (0.02f + t * 0.07f);
        }
        _knot.SetPositions(_coil);
    }

    // Two bones reaching for a point, bending the way they already bend.
    static void Ik(Transform up, Transform low, Transform end, Vector3 to)
    {
        Vector3 a = up.position, b = low.position, c = end.position;
        float l1 = (b - a).magnitude, l2 = (c - b).magnitude, d = Mathf.Clamp((to - a).magnitude, 0.05f, l1 + l2 - 0.005f);
        Vector3 ac = (c - a).normalized, ab = (b - a).normalized, bc = (c - b).normalized;
        var axis = Vector3.Cross(ac, ab);
        if (axis.sqrMagnitude < 1e-6f) return;
        axis.Normalize();
        float Acos(float x) => MathF.Acos(Math.Clamp(x, -1f, 1f)) * 57.29578f;
        var a0 = Acos(Vector3.Dot(ac, ab));
        var b0 = Acos(Vector3.Dot(-ab, bc));
        var a1 = Acos((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d));
        var b1 = Acos((l1 * l1 + l2 * l2 - d * d) / (2 * l1 * l2));
        var hold = end.rotation;
        up.rotation = Quaternion.AngleAxis(a1 - a0, axis) * up.rotation;
        low.rotation = Quaternion.AngleAxis(b1 - b0, axis) * low.rotation;
        up.rotation = Quaternion.FromToRotation(end.position - up.position, to - up.position) * up.rotation;
        end.rotation = hold;
    }
}
