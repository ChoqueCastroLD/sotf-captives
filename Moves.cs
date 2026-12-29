using System.Collections;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Captives;

// Walking. Anything further than a few metres goes through the game's own path finding: a copy of its "WalkTo" action
// towards a goal of ours. The last metres, and the places its map doesn't cover (your house, a boat), are walked
// straight, along the footsteps of whoever they follow.
public partial class Captive
{
    static readonly int SpeedId = Animator.StringToHash("Speed");
    static readonly float[] Straights = { 0.35f, 0.5f, 0.85f, 0.85f, 0.5f, 1 };

    GuardPointStimuli _goalS;
    Vector3 _aim;
    IntPtr _own;
    float _wentAt, _straightUntil, _speed;
    int _fails;

    // Our own walking action is still running.
    bool Going => _own != IntPtr.Zero && A._activeActionInstance is { } i && i.Pointer == _own;

    void Speed(float v)
    {
        // (When a walk of the game's own ends, it stops the body a moment later: by then it may be on its last steps already.)
        if (_speed == v && (v < 0.01f || _an.GetFloat(SpeedId) > 0.01f)) return;
        // (The game's own walk sets its pace once, when it sets off: it has to be ended, not slowed down.)
        if (v == 0 && Going) { Halt(); return; }
        _speed = v;
        _an.SetFloat(SpeedId, v);
    }

    // Which way it is turning. Outside its own actions the game forgets where an actor wants to face on every frame, and
    // most bodies can't turn on the spot by themselves: it is turned a little on each frame until it is done.
    Quaternion _turn;
    float _turnYaw, _turnUntil;
    public static float TurnRate = 190;

    void Turn(Vector3 d, float secs)
    {
        _turn = Quaternion.LookRotation(d);
        _turnYaw = MathF.Atan2(d.x, d.z) * 57.29578f;
        _turnUntil = Time.time + secs;
        A._goalRotation = _turn;
    }

    // Every frame.
    void Turning()
    {
        if (_turnUntil <= 0) return;
        if (Time.time > _turnUntil || Minds || _own != IntPtr.Zero || !A) { _turnUntil = 0; return; }
        A._goalRotation = _turn;
        var body = _move;
        var off = Mathf.DeltaAngle(body.Yaw(), _turnYaw);
        if (Mathf.Abs(off) > 1.5f) body.AddYaw(Mathf.Clamp(off * 5, -TurnRate, TurnRate) * Time.deltaTime);
    }

    void Halt()
    {
        _turnUntil = 0;
        if (Going) { A.InterruptCurrentAction(InterruptReason.Unknown); A.ClearActiveAction(); _speed = -1; }
        _own = IntPtr.Zero;
        Speed(0);
    }

    // One tick of walking to a goal: true once it is within stop of it (measured flat).
    bool Move(Vector3 goal, Pace pace, float stop)
    {
        var d = Fx.Flat(goal - Pos);
        var far = d.magnitude;
        if (far <= stop && Mathf.Abs(goal.y - Pos.y) < 3)
        {
            Halt();
            Set("Limping", R.Stage <= Stage.Tied);
            _stuck = _fails = _edges = 0;
            _leftGoal = default;
            return true;
        }
        if (_posed) { Up(); _poseAt = 0; }
        if (Swerves()) return false;
        if (Time.time > _stuckAt) Check(goal, far);
        if (Time.time < _straightUntil || far < 3.5f && (!Going || R.Stage == Stage.Tied || Circles(d, far))) Straight(d, pace);
        else Travel(goal, pace, stop);
        return false;
    }

    // Those on all fours run where others walk, and turn in wide bends: round and round a spot right beside them. (Unless their
    // way leads around something.)
    bool Circles(Vector3 d, float far) => Kind.Fours && far < 3 && Vector3.Angle(A.transform.forward, d) > 55 && Remaining() < far + 0.7f;

    // Every 3 s of walking: has it come closer (along its path), or at least got somewhere else? If not, it is pushing
    // against something: straight on for a while, or around it.
    float _left;
    Vector3 _leftGoal;

    void Check(Vector3 goal, float far)
    {
        var left = Going && Remaining() is var r and > 0 ? r : far;
        var fresh = (goal - _leftGoal).sqrMagnitude > 2.25f;
        var moved = (Pos - _last).magnitude;
        var ok = fresh ? moved > 0.4f || _speed == 0 : moved > 1.6f || left < _left - 0.6f;
        _leftGoal = goal;
        _left = left;
        _last = Pos;
        _stuckAt = Time.time + 3;
        if (ok) { _stuck = _edges = 0; return; }
        _stuck++;
        if (!Going) return;
        Halt();
        _straightUntil = Time.time + 2;
    }

    float Remaining()
    {
        if (!A._hasPath || A._pathNodes is not { } l) return 0;
        var at = Pos;
        var sum = 0f;
        for (var i = Mathf.Max(0, A._pathIndex); i < l.Count && i < 60; i++)
        {
            var p = l[i];
            sum += (p - at).magnitude;
            at = p;
        }
        return sum;
    }

    // ---- places it can't reach ----

    int _part;
    float _partAt;
    Vector3 _partOf;

    // The part of the map its spot lies on.
    int Mainland()
    {
        if (Time.time < _partAt && (_partOf - Anchor).sqrMagnitude < 4) return _part;
        _partAt = Time.time + 60;
        _partOf = Anchor;
        return _part = Native.Part(A, Anchor);
    }

    // The nearest place to a point that it can walk to from its spot.
    Vector3? OnMap(Vector3 p) => Native.On(A, Mainland(), p, out var at) ? at : null;

    // Can it walk there from its spot?
    public bool Reaches(Vector3 p, float r = 1.8f)
    {
        if (!AstarPath.active || Mainland() == 0) return true;
        return Native.On(A, _part, p, out var at) && Fx.Flat(at - p).magnitude < r && Mathf.Abs(at.y - p.y) < 1.8f;
    }

    // Walks in a row that led nowhere: it has got itself onto a ledge or into a crevice that its map doesn't know.
    int _lost;
    bool OffMap => _stuck >= 3 && !Reaches(Pos, 2.5f);

    void Unstick()
    {
        if (_lost < 2 || Brain || _lost < 5 && Seen()) return;
        _lost = 0;
        if (Native.On(A, Mainland(), Pos, out var at) && (at - Pos).sqrMagnitude < 40 * 40) Teleport(at);
        else Teleport(Anchor);
    }

    void Travel(Vector3 goal, Pace pace, float stop)
    {
        var going = Going;
        if (!_goalS) _goalS = Native.Goal("CaptivesGoal");
        if (!going || (goal - _aim).sqrMagnitude > 0.36f)
        {
            _aim = goal;
            // (Towards what it can't get to, a building over the water say, it goes as near as its own ground takes it.)
            _goalS.transform.position = Native.On(A, Native.Part(A, Pos), goal, out var near) ? near : Native.Near(A, goal);
        }
        var seq = Native.Go(A, pace, Mathf.Max(0.5f, stop - 0.25f));
        if (!seq) { Straight(Fx.Flat(goal - Pos), pace); return; }
        if (going && _pace == pace && _stopAt == stop) return;
        if (!going && _own != IntPtr.Zero)
        {
            // The walk ended short of the goal: no way there on the game's map. Straight on for a while.
            _own = IntPtr.Zero;
            _speed = -1;
            if (Time.time - _wentAt < 2 && ++_fails >= 2) { _fails = 0; _straightUntil = Time.time + 5; return; }
        }
        Set("Limping", R.Stage <= Stage.Tied);
        if (going) { A.InterruptCurrentAction(InterruptReason.Unknown); A.ClearActiveAction(); }
        A.SetActiveStimuli(_goalS.Cast<IStimuli>());
        A.SetActiveAction(seq);
        _own = A._activeActionInstance is { } i ? i.Pointer : IntPtr.Zero;
        _pace = pace;
        _stopAt = stop;
        _wentAt = Time.time;
        _speed = -1;
    }

    Pace _pace;
    float _stopAt;

    // Nothing to stand on a step ahead, or a slope it would slide down: walking straight on knows no map, and would take it off a cliff. (Down a ledge its
    // leader went down it follows.)
    static int _floor;
    int _edges;
    float _edgeAt;

    bool Edge(Vector3 way)
    {
        if (_floor == 0 && (_floor = ProjectSettings.StandableLayerMask()) == 0) _floor = -1;
        // (From well above its feet: the ground a step up a steep slope is up there.)
        var over = Pos + Fx.Flat(way).normalized * 1.1f + Vector3.up * 1.8f;
        return !Physics.Raycast(over, Vector3.down, 1.8f + (Follows ? 5 : 1.7f), _floor, QueryTriggerInteraction.Ignore);
    }

    // The game's own walk turns in wide bends, and swings out over an edge its way only runs along: there it stops, turns
    // on the spot to where its way goes on, and sets off again.
    float _pivotUntil, _lookAt;

    bool Swerves()
    {
        if (Time.time < _pivotUntil && (Time.time < _pivotUntil - 1.1f || Mathf.Abs(Mathf.DeltaAngle(_move.Yaw(), _turnYaw)) > 25)) return true;
        if (!Going || Time.time < _lookAt) return false;
        _lookAt = Time.time + 0.08f;
        if (!_move._onGround || !Edge(A.transform.forward)) return false;
        var to = A._hasPath && A._pathNodes is { } l && A._pathIndex < l.Count ? l[Mathf.Max(0, A._pathIndex)] : _aim;
        Halt();
        if (Fx.Flat(to - Pos) is var d && d.sqrMagnitude > 0.01f) Turn(d, 1.4f);
        _pivotUntil = Time.time + 1.4f;
        if (++_edges >= 5) _stuck = Mathf.Max(_stuck, 3);
        return true;
    }

    void Straight(Vector3 d, Pace pace)
    {
        if (Going) Halt();
        _own = IntPtr.Zero;
        // (Not for the last step or two: there it would only walk in circles.)
        if (_stuck > 0 && Time.time > _detour && d.sqrMagnitude > 2.5f) { _detour = Time.time + 2f; _side = -_side; }
        var v = Straights[(int)pace];
        var way = Time.time < _detour ? Quaternion.Euler(0, 75 * _side, 0) * d : d;
        if (d.sqrMagnitude > 0.04f && _move._onGround && Edge(way))
        {
            // It stops there and looks for a way around. If that ends at an edge, too, there is none.
            Speed(0);
            _straightUntil = _detour = 0;
            if (Time.time > _edgeAt) { _edgeAt = Time.time + 1; if (++_edges >= 2) _stuck = Mathf.Max(_stuck, 3); }
            return;
        }
        if (d.sqrMagnitude > 0.001f) Turn(way, 0.2f);
        Set("Limping", R.Stage <= Stage.Tied && v < 0.6f);
        // A step or two away it turns first and then goes, instead of walking in a circle around the spot.
        var near = d.magnitude < 2.5f;
        Speed(near && Vector3.Angle(A.transform.forward, way) > (_speed > 0.1f ? 75 : 35) ? 0 : near ? Mathf.Min(v, 0.5f) : v);
    }

    void Face(Vector3 p)
    {
        var d = Fx.Flat(p - Pos);
        if (d.sqrMagnitude < 0.01f) return;
        if (_put is not { } put) { Turn(d, 2.5f); return; }
        // (Held in its place it turns on the spot; lying down it stays as it is.)
        var to = Quaternion.LookRotation(d);
        if (_lying == null && Quaternion.Angle(put.Turn, to) > 4) Lay(put.At, to, 0.35f);
    }

    // ---- following ----

    // The leader's footsteps, about a metre apart. Where the game's map has no way, a follower walks where its leader
    // walked, through the door they used instead of against the wall beside it.
    readonly List<Vector3> _trail = new();
    public static float TrailStep = 1f, TrailReach = 1.1f;
    const int TrailMax = 60;

    void Track(Vector3 leader)
    {
        if (_trail.Count == 0 || Fx.Flat(leader - _trail[^1]).sqrMagnitude > TrailStep * TrailStep)
        {
            if (_trail.Count >= TrailMax) _trail.RemoveAt(0);
            _trail.Add(leader);
        }
        // Past the furthest footstep it has reached (the leader may have walked in a loop).
        for (var j = _trail.Count - 1; j >= 0; j--)
            if (Fx.Flat(_trail[j] - Pos).sqrMagnitude < TrailReach * TrailReach) { _trail.RemoveRange(0, j + 1); break; }
    }

    // Its own place behind the leader: rows of three, so a squad never walks in a heap.
    public int Place;

    Vector3 Spot(Transform t)
    {
        var row = Place / 3;
        var side = (Place % 3) switch { 0 => 0f, 1 => -1.8f, _ => 1.8f } + (row % 2 == 1 ? 0.7f : 0);
        var f = Camp.Heading(Owner, t);
        return t.position - f * (2.8f + row * 1.9f) + new Vector3(f.z, 0, -f.x) * side;
    }

    void Follow()
    {
        var t = Leader;
        if (!t) return;
        var at = t.position;
        var d = Fx.Flat(at - Pos).magnitude;
        Track(at);
        // (Nobody walks across the island to a leader who has gone underground.)
        if (d < 30 || R.Area != 0) Trek = false;
        if ((d > 45 && !Trek || _stuck >= 3 && d > 8) && !Seen()) { Trek = false; Teleport(Behind(5)); return; }
        var spot = Spot(t);
        var off = Fx.Flat(spot - Pos).magnitude;
        // Standing by: it only sets off once the leader is well away from it.
        if (!_marching && d < 6f + Place / 3 * 1.6f && off < 6.5f) { Attend(t, d); return; }
        _marching = true;
        if (Time.time < _straightUntil && _trail.Count > 0 && d > 3) { Move(_trail[0], Pace.Follow, 0.3f); return; }
        if (Move(spot, Pace.Follow, 1.1f) || d < 2.2f && off < 3) { _marching = false; Halt(); _trail.Clear(); }
    }

    bool _marching;

    // Next to a leader who stands still: watches, looks around, and steps out of the way.
    void Attend(Transform t, float d)
    {
        if (Yield(t, d)) return;
        Speed(0);
        if (Time.time < _poseAt) return;
        _poseAt = Time.time + Random.Range(6f, 16f);
        if (_pose != null) { Pose(null); return; }
        if (Random.value < 0.5f) Face(Random.value < 0.5f ? t.position : Pos + Fx.Flat(Random.onUnitSphere) * 5);
        else Pose(Has("IdleLook") ?? "IdleFidget");
    }

    Vector3 _aside;
    float _asideUntil;

    // A player walking into it: one step to the side, so it never blocks a doorway.
    bool Yield(Transform t, float d)
    {
        if (Time.time < _asideUntil)
        {
            if (Fx.Flat(_aside - Pos).magnitude < 0.3f) { _asideUntil = 0; Halt(); return false; }
            Straight(Fx.Flat(_aside - Pos), Pace.Trot);
            return true;
        }
        if (d > 1.15f || !Camp.Moving(Owner)) return false;
        var away = Fx.Flat(Pos - t.position).normalized;
        var f = Camp.Heading(Owner, t);
        var side = new Vector3(f.z, 0, -f.x);
        _aside = Pos + (Vector3.Dot(away, side) >= 0 ? side : -side) * 1.4f + away * 0.4f;
        _asideUntil = Time.time + 1.5f;
        Up();
        return true;
    }

    void Leash()
    {
        var t = Leader;
        if (!t) return;
        var p = t.position;
        var d = Fx.Flat(p - Pos).magnitude;
        if ((d > 28 || _stuck >= 3 && d > 6) && !Seen()) { Teleport(Behind(4)); return; }
        Pose(null);
        Track(p);
        if (d <= 2.6f) { _trail.Clear(); Halt(); return; }
        if (Time.time < _straightUntil && _trail.Count > 0) Move(_trail[0], Pace.Leash, 0.3f);
        else Move(p, Pace.Leash, 2.4f);
    }

    // Teleports stay out of sight: of this machine's camera, of the leader and of whoever is nearest.
    public bool Seen()
    {
        bool By(Vector3 eye, Vector3 forward) => (Pos - eye).magnitude < 80 && Vector3.Dot(forward, (Pos - eye).normalized) > 0.35f;
        var cam = Camp.Ds ? null : TheForest.Utils.LocalPlayer.MainCamTr;
        if (cam && By(cam.position, cam.forward)) return true;
        bool Of(Transform t) => t && t != Camp.Self && By(t.position + Vector3.up * 1.6f, t.forward);
        return Of(Leader) || Of(Camp.Nearest(Pos));
    }

    Vector3 Behind(float d)
    {
        var t = Leader;
        if (!t) return Anchor;
        var cam = t == Camp.Self ? TheForest.Utils.LocalPlayer.MainCamTr : null;
        // In a cave the ground is found from the leader's height, not from above (that could land on the hill over it).
        var p = t.position - Fx.Flat(cam ? cam.forward : t.forward).normalized * d + Fx.Flat(t.right) * ((Place % 3 - 1) * 1.3f);
        return R.Area != 0 ? Fx.Ground(p, t.position.y + 1.5f) : Fx.Ground(p);
    }

    // The island has thin spots: whoever falls through one is put back where it belongs instead of falling forever.
    float _top;
    public static float Fell = 15;

    void Falling()
    {
        var y = Pos.y;
        if (_move._onGround || y > _top) { _top = y; return; }
        if (_top - y < Fell) return;
        if (Brain) Disengage();
        Drop();
        Teleport(Follows && Leader ? Behind(3) : R.Stage == Stage.Tied ? Anchor + Vector3.forward * 0.4f : Native.Near(A, Anchor, 10));
        _move.ClearFalling();
    }

    void Teleport(Vector3 p)
    {
        Halt();
        _top = p.y;
        A.SetPositionAndRotation(p, Quaternion.LookRotation(Fx.Flat((Leader ? Leader.position : Anchor) - p) + Vector3.forward * 0.001f), true);
        _trail.Clear();
        _last = p;
        _stuck = _fails = _edges = 0;
        _straightUntil = _pivotUntil = 0;
        _stuckAt = Time.time + 3;
    }
}
