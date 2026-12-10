using Bolt;
using Sons.Ai.Vail;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace Captives;

// Multiplayer: the host runs every captive. Clients get a snapshot 4 times a second, draw ropes and prompts from it,
// and send their actions to the host. Each player's own inventory is changed on their own side.
public class Net : Packets.NetEvent
{
    public enum Req : byte { Bind, Rebind, Tag, Collect, Order, Lead, Tie, Intimidate, Head, Feed, Give }

    const byte Snapshot = 1, Request = 2, Status = 3, Sound = 4, Voice = 5, Say = 6, Give = 7, Area = 8, GivePlated = 9;

    public static readonly Net Event = new();
    public override string Id => "Captives_Net";

    public static bool Online => BoltNetwork.isRunning;
    public static bool Client => BoltNetwork.isClient;

    // A player is their BoltEntity id, the same on every machine. 0 is the host's own player.
    public static ulong Me => !Camp.Ds && Online && LocalPlayer.Transform && LocalPlayer.Transform.GetComponent<BoltEntity>() is { } e ? e.networkId.PackedValue : 0;

    public static ulong IdOf(Component c) => c && c.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 0;

    public static T Find<T>(ulong id) where T : Component
    {
        if (id == 0 || !Online) return null;
        var e = BoltNetwork.FindEntity(new NetworkId(id));
        return e ? e.GetComponent<T>() : null;
    }

    // ---- host side ----

    static float _nextSnap, _nextDowned;
    static bool _sentAny;
    static readonly HashSet<ulong> DownedIds = new();
    static readonly Dictionary<ulong, float> RopeSeen = new();

    public static void HostTick()
    {
        if (!Online || Time.time < _nextSnap) return;
        _nextSnap = Time.time + 0.25f;
        if (Time.time >= _nextDowned)
        {
            _nextDowned = Time.time + 0.5f;
            DownedIds.Clear();
            if (!Camp.IsFull)
                foreach (var a in VailActorManager.GetActiveActors())
                    if (a && a.ClassId == VailActorClassId.Cannibal && !a.IsDead() && Camp.Capturable(a) && Camp.Subdued(a) && !Camp.Held(a) && IdOf(a) is var id and > 0)
                        DownedIds.Add(id);
        }
        if (Camp.All.Count == 0 && DownedIds.Count == 0 && !_sentAny) return;
        _sentAny = Camp.All.Count > 0 || DownedIds.Count > 0;
        Event.SendSnapshot();
    }

    // A client holding the rope says so twice a second; silence for 1.5 s counts as letting go.
    public static bool HoldsRope(ulong player) => RopeSeen.TryGetValue(player, out var t) && Time.time - t < 1.5f;

    // 1.7.0: the cave or bunker each client is in, so their captives follow them in.
    static readonly Dictionary<ulong, int> Areas = new();
    public static int AreaOf(ulong player) => Areas.GetValueOrDefault(player);

    public static void Clear()
    {
        DownedIds.Clear();
        RopeSeen.Clear();
        Areas.Clear();
        _sentArea = -1;
        _sentAny = false;
    }

    void SendSnapshot()
    {
        var p = NewPacket(8 + Camp.All.Count * 130 + DownedIds.Count * 8, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Snapshot);
        w.WriteByte((byte)Camp.All.Count);
        foreach (var c in Camp.All)
        {
            var r = c.R;
            w.WriteULong(c.A ? IdOf(c.A) : 0);
            w.WriteInt(r.Id);
            w.WriteString(r.Name);
            w.WriteByte((byte)r.Stage);
            w.WriteByte((byte)r.Order);
            w.WriteFloat(r.Will);
            w.WriteFloat(r.Hunger);
            w.WriteInt(r.Sticks);
            w.WriteInt(r.Rocks);
            w.WriteByte((byte)((c.Waiting > 0 ? 1 : 0) | (c.Leaving ? 2 : 0) | (r.Gps ? 4 : 0) | (Time.time < c.Shaken ? 8 : 0) | (Camp.Wounded(c) ? 16 : 0)));
            w.WriteULong(c.Owner == 0 ? Me : c.Owner);
            w.WriteFloat(r.X);
            w.WriteFloat(r.Y);
            w.WriteFloat(r.Z);
            w.WriteInt(c.CarryId);
        }
        w.WriteByte((byte)DownedIds.Count);
        foreach (var id in DownedIds) w.WriteULong(id);
        // 1.6.0, after the 1.5 fields: weapon and armour per captive, in the same order.
        foreach (var c in Camp.All)
        {
            w.WriteInt(c.R.Weapon);
            w.WriteByte((byte)(c.R.Armor + 1));
        }
        Send(p);
    }

    public static void SendSound(string path, Vector3 at)
    {
        if (!Online || Client) return;
        var p = Event.NewPacket(16 + path.Length * 2, GlobalTargets.Others);
        p.Packet.WriteByte(Sound);
        p.Packet.WriteString(path);
        WriteV(p.Packet, at);
        Event.Send(p);
    }

    public static void SendVoice(VailActor a, string path, float secs)
    {
        if (!Online || Client || IdOf(a) is not (var id and > 0)) return;
        var p = Event.NewPacket(20 + path.Length * 2, GlobalTargets.Others);
        p.Packet.WriteByte(Voice);
        p.Packet.WriteULong(id);
        p.Packet.WriteString(path);
        p.Packet.WriteFloat(secs);
        Event.Send(p);
    }

    // Shows a HUD message to one player.
    public static void Tell(ulong player, string text)
    {
        if (player == 0 || player == Me || !Online) { Fx.Say(text); return; }
        var p = Event.NewPacket(16 + text.Length * 2, GlobalTargets.Others);
        p.Packet.WriteByte(Say);
        p.Packet.WriteULong(player);
        p.Packet.WriteString(text);
        Event.Send(p);
    }

    // Puts an item in one player's inventory (or at their feet if they can't carry it).
    public static void GiveTo(ulong player, int item, int count, bool plated = false)
    {
        if (player == 0 || player == Me || !Online)
        {
            if (!Camp.Ds) Camp.GiveBack(item, count, plated);
            return;
        }
        var p = Event.NewPacket(20, GlobalTargets.Others);
        p.Packet.WriteByte(plated ? GivePlated : Give);
        p.Packet.WriteULong(player);
        p.Packet.WriteInt(item);
        p.Packet.WriteInt(count);
        Event.Send(p);
    }

    // ---- client side ----

    public static readonly HashSet<ulong> Downed = new();
    static float _nextStatus;

    public static void ClientTick(bool rope)
    {
        if (!rope || Time.time < _nextStatus) return;
        _nextStatus = Time.time + 0.5f;
        var p = Event.NewPacket(4, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(Status);
        Event.Send(p);
    }

    static int _sentArea = -1;
    static float _areaAt;

    // Says which cave this player is in when it changes (and every few seconds, in case a packet was lost).
    public static void ClientArea()
    {
        var a = (int)Sons.Areas.CaveEntranceManager.CurrentAreaMask;
        if (a == _sentArea && Time.time < _areaAt) return;
        if (a == 0 && _sentArea <= 0 && Camp.All.Count == 0) { _sentArea = 0; return; }
        _sentArea = a;
        _areaAt = Time.time + 3;
        var p = Event.NewPacket(8, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(Area);
        p.Packet.WriteInt(a);
        Event.Send(p);
    }

    // target: the captive's record id, or the actor's entity id for Bind. a/b: extra numbers, v: a position.
    public static void Ask(Req req, long target, int a = 0, int b = 0, Vector3 v = default)
    {
        var p = Event.NewPacket(40, GlobalTargets.OnlyServer);
        var w = p.Packet;
        w.WriteByte(Request);
        w.WriteByte((byte)req);
        w.WriteLong(target);
        w.WriteInt(a);
        w.WriteInt(b);
        WriteV(w, v);
        Event.Send(p);
    }

    public override void Read(UdpPacket packet, BoltConnection from)
    {
        var kind = packet.ReadByte();
        switch (kind)
        {
            case Snapshot when Client:
                ReadSnapshot(packet);
                break;
            case Request when !Client:
            {
                var req = (Req)packet.ReadByte();
                var target = packet.ReadLong();
                var a = packet.ReadInt();
                var b = packet.ReadInt();
                var v = ReadV(packet);
                var player = PlayerOf(from);
                if (player != 0) Camp.Handle(req, player, target, a, b, v);
                break;
            }
            case Area when !Client:
            {
                var a = packet.ReadInt();
                if (PlayerOf(from) is var who and > 0) Areas[who] = a;
                break;
            }
            case Status when !Client:
                if (PlayerOf(from) is var sender and > 0) RopeSeen[sender] = Time.time;
                break;
            case Sound when Client:
                Fx.PlayLocal(packet.ReadString(), ReadV(packet));
                break;
            case Voice when Client:
            {
                var id = packet.ReadULong();
                var path = packet.ReadString();
                var secs = packet.ReadFloat();
                Camp.All.FirstOrDefault(c => c.A && IdOf(c.A) == id)?.PlayVoice(path, secs);
                break;
            }
            case Say:
            {
                var to = packet.ReadULong();
                var text = packet.ReadString();
                if (to == Me) Fx.Say(text);
                break;
            }
            case Give or GivePlated:
            {
                var to = packet.ReadULong();
                var item = packet.ReadInt();
                var count = packet.ReadInt();
                if (to == Me) Camp.GiveBack(item, count, kind == GivePlated);
                break;
            }
        }
    }

    // The player entity a connection controls. Il2Cpp wrappers aren't unique, so compare connection ids.
    static ulong PlayerOf(BoltConnection c)
    {
        if (c == null) return 0;
        foreach (var p in PlayerTracker.Instance.AllPlayers)
            if (p && p.GetComponent<BoltEntity>() is { } e && e.isAttached && (e.source?.ConnectionId == c.ConnectionId || e.controller?.ConnectionId == c.ConnectionId)) return e.networkId.PackedValue;
        return 0;
    }

    static void ReadSnapshot(UdpPacket r)
    {
        var n = r.ReadByte();
        var seen = new HashSet<int>();
        var order = new List<Captive>();
        for (var i = 0; i < n; i++)
        {
            var actor = r.ReadULong();
            var id = r.ReadInt();
            var c = Camp.All.FirstOrDefault(x => x.R.Id == id);
            if (c == null) Camp.All.Add(c = new Captive(new Rec { Id = id }));
            seen.Add(id);
            order.Add(c);
            var rec = c.R;
            rec.Name = r.ReadString();
            rec.Stage = (Stage)r.ReadByte();
            rec.Order = (Order)r.ReadByte();
            rec.Will = r.ReadFloat();
            rec.Hunger = r.ReadFloat();
            rec.Sticks = r.ReadInt();
            rec.Rocks = r.ReadInt();
            var flags = r.ReadByte();
            c.Waiting = (flags & 1) != 0 ? float.MaxValue : 0;
            c.Leaving = (flags & 2) != 0;
            rec.Gps = (flags & 4) != 0;
            c.Shaken = (flags & 8) != 0 ? float.MaxValue : 0;
            c.Sore = (flags & 16) != 0;
            c.Owner = r.ReadULong();
            rec.X = r.ReadFloat();
            rec.Y = r.ReadFloat();
            rec.Z = r.ReadFloat();
            c.Mirror(actor, r.ReadInt());
        }
        foreach (var c in Camp.All.Where(c => !seen.Contains(c.R.Id)).ToArray())
        {
            c.Dispose();
            Camp.All.Remove(c);
        }
        Downed.Clear();
        var d = r.ReadByte();
        for (var i = 0; i < d; i++) Downed.Add(r.ReadULong());
        foreach (var c in order)
        {
            c.R.Weapon = r.ReadInt();
            c.R.Armor = r.ReadByte() - 1;
            c.Arm();
            c.Dress();
        }
    }

    static void WriteV(UdpPacket w, Vector3 v)
    {
        w.WriteFloat(v.x);
        w.WriteFloat(v.y);
        w.WriteFloat(v.z);
    }

    static Vector3 ReadV(UdpPacket r) => new(r.ReadFloat(), r.ReadFloat(), r.ReadFloat());
}
