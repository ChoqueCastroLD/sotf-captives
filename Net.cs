using System.Collections;
using Bolt;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace Captives;

// Multiplayer: the host runs every captive. Clients get a snapshot 4 times a second, draw ropes and prompts from it,
// and send their actions to the host. Each player's own inventory is changed on their own side.
//
// A SonsSdk packet is one raw UDP datagram: at most 2400 bytes (bigger ones vanish), never sent again when lost.
// So every packet stays under about 1000 bytes, and the one-shot messages that matter are retried a few times:
// the hello on join, item requests from a client (an id, answered by an Ack) and items the host hands to a
// client (an id, answered by a GiveAck). No timer runs forever: each retry loop is started by its event.
public class Net : Packets.NetEvent
{
    public enum Req : byte { Bind, Rebind, Tag, Collect, Order, Lead, Tie, Intimidate, Head, Feed, Give }

    const byte Snapshot = 1, Request = 2, Status = 3, Sound = 4, Voice = 5, Say = 6, Give = 7, Area = 8, GivePlated = 9,
        Ack = 10, GiveAck = 11, Hello = 12;

    const int Retries = 5, MaxDowned = 20, MaxName = 24, MaxText = 120;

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
    static int _emptyLeft;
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
        // Once the camp is empty, the empty state still goes out for 2 s (8 snapshots), so one lost packet can't leave
        // ghost captives on a client.
        if (Camp.All.Count > 0 || DownedIds.Count > 0) _emptyLeft = 8;
        else if (_emptyLeft > 0) _emptyLeft--;
        else return;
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
        _emptyLeft = 0;
        Seen.Clear();
        SeenOrder.Clear();
        Grants.Clear();
        Pending.Clear();
        Applied.Clear();
        AppliedOrder.Clear();
        _gotSnap = false;
    }

    // Camp.Max (5) captives x ~110 bytes + 20 downed x 8: well under 1000 bytes. Bounded here even if a save has more.
    void SendSnapshot(BoltConnection to = null)
    {
        var n = Mathf.Min(Camp.All.Count, Camp.Max + 2);
        var d = Mathf.Min(DownedIds.Count, MaxDowned);
        var size = 8 + n * 130 + d * 8;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Snapshot);
        w.WriteByte((byte)n);
        for (var i = 0; i < n; i++)
        {
            var c = Camp.All[i];
            var r = c.R;
            w.WriteULong(c.A ? IdOf(c.A) : 0);
            w.WriteInt(r.Id);
            w.WriteString(Short(r.Name, MaxName));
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
        w.WriteByte((byte)d);
        foreach (var id in DownedIds.Take(d)) w.WriteULong(id);
        // 1.6.0, after the 1.5 fields: weapon and armour per captive, in the same order.
        for (var i = 0; i < n; i++)
        {
            w.WriteInt(Camp.All[i].R.Weapon);
            w.WriteByte((byte)(Camp.All[i].R.Armor + 1));
        }
        Send(p);
    }

    static string Short(string s, int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0, max);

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
        text = Short(text, MaxText);
        var p = Event.NewPacket(16 + text.Length * 2, GlobalTargets.Others);
        p.Packet.WriteByte(Say);
        p.Packet.WriteULong(player);
        p.Packet.WriteString(text);
        Event.Send(p);
    }

    // Grant ids start somewhere random so a client never mistakes a new session's grant for an old one.
    static int _grantId = Environment.TickCount & 0xFFFFFF;
    static readonly HashSet<int> Grants = new();

    // Puts an item in one player's inventory (or at their feet if they can't carry it). To a client it goes with an
    // id, sent again every second (5 times at most) until the client says it got it.
    public static void GiveTo(ulong player, int item, int count, bool plated = false)
    {
        if (player == 0 || player == Me || !Online)
        {
            if (!Camp.Ds) Camp.GiveBack(item, count, plated);
            return;
        }
        if (++_grantId == 0) _grantId = 1;
        Grants.Add(_grantId);
        SendGrant(_grantId, player, item, count, plated).RunCoro();
    }

    static IEnumerator SendGrant(int id, ulong player, int item, int count, bool plated)
    {
        for (var i = 0; i <= Retries; i++)
        {
            if (i > 0)
            {
                yield return new WaitForSeconds(1);
                if (!Grants.Contains(id) || !Online || Client) yield break;
                if (!Camp.Player(player)) { Grants.Remove(id); yield break; }
                RLog.Msg($"[Captives] grant {id} ({item} x{count}) to {player}: no answer, sending again");
            }
            var p = Event.NewPacket(24, GlobalTargets.Others);
            p.Packet.WriteByte(plated ? GivePlated : Give);
            p.Packet.WriteULong(player);
            p.Packet.WriteInt(id);
            p.Packet.WriteInt(item);
            p.Packet.WriteInt(count);
            Event.Send(p);
        }
        yield return new WaitForSeconds(1);
        if (Grants.Remove(id)) RLog.Warning($"[Captives] grant {id} ({item} x{count}) to {player} never confirmed");
    }

    // Host: the (player, request id) pairs already handled, so a repeated request is answered but not done twice.
    static readonly HashSet<(ulong, int)> Seen = new();
    static readonly Queue<(ulong, int)> SeenOrder = new();

    // ---- client side ----

    public static readonly HashSet<ulong> Downed = new();
    static float _nextStatus;

    // ---- client: hello on join ----

    static bool _gotSnap, _helloing;
    static int _hellos;

    // On joining: ask the host for its state (it answers with a snapshot, empty or not), again every 2 s until one
    // arrives, 5 times at most.
    public static void Join()
    {
        if (!Client) return;
        _gotSnap = false;
        _hellos = 0;
        SendHello();
        if (!_helloing) Hellos().RunCoro();
    }

    static void SendHello()
    {
        _hellos++;
        var p = Event.NewPacket(4, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(Hello);
        Event.Send(p);
    }

    static IEnumerator Hellos()
    {
        _helloing = true;
        while (Client && !_gotSnap && _hellos <= Retries)
        {
            yield return new WaitForSeconds(2);
            if (!Client || _gotSnap) break;
            RLog.Msg($"[Captives] no snapshot from the host yet, hello {_hellos + 1}");
            SendHello();
        }
        if (Client && !_gotSnap) RLog.Warning("[Captives] the host never answered the hello (does it have the mod?)");
        _helloing = false;
    }

    // ---- client: requests that cost or give items ----

    class Asked
    {
        public Req Req;
        public long Target;
        public int A, B;
        public Vector3 V;
        public Action Refund;
    }

    static readonly Dictionary<int, Asked> Pending = new();
    static int _reqId = Environment.TickCount & 0xFFFFFF;

    // Grants already put in this player's inventory (the host may send one again when our answer is lost).
    static readonly HashSet<int> Applied = new();
    static readonly Queue<int> AppliedOrder = new();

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
    // refund: for a request whose items this player already took or got; it goes with an id and is sent again every
    // second (5 times at most) until the host answers. If it never does, refund puts the inventory back as it was.
    public static void Ask(Req req, long target, int a = 0, int b = 0, Vector3 v = default, Action refund = null)
    {
        if (refund == null) { SendAsk(0, req, target, a, b, v); return; }
        if (++_reqId == 0) _reqId = 1;
        Pending[_reqId] = new Asked { Req = req, Target = target, A = a, B = b, V = v, Refund = refund };
        SendAsk(_reqId, req, target, a, b, v);
        Resend(_reqId).RunCoro();
    }

    static IEnumerator Resend(int id)
    {
        for (var i = 0; i < Retries; i++)
        {
            yield return new WaitForSeconds(1);
            if (!Client || !Pending.TryGetValue(id, out var q)) yield break;
            RLog.Msg($"[Captives] request {id} ({q.Req}) not answered, sending again");
            SendAsk(id, q.Req, q.Target, q.A, q.B, q.V);
        }
        yield return new WaitForSeconds(1);
        if (!Client || !Pending.Remove(id, out var lost)) yield break;
        RLog.Warning($"[Captives] request {id} ({lost.Req}) never answered, undoing it");
        try { lost.Refund(); }
        catch (Exception e) { Captives.Once(e); }
    }

    static void SendAsk(int id, Req req, long target, int a, int b, Vector3 v)
    {
        var p = Event.NewPacket(44, GlobalTargets.OnlyServer);
        var w = p.Packet;
        w.WriteByte(Request);
        w.WriteByte((byte)req);
        w.WriteInt(id);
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
                _gotSnap = true;
                ReadSnapshot(packet);
                break;
            case Hello when !Client:
                if (from != null) SendSnapshot(from);
                break;
            case Request when !Client:
            {
                var req = (Req)packet.ReadByte();
                var id = packet.ReadInt();
                var target = packet.ReadLong();
                var a = packet.ReadInt();
                var b = packet.ReadInt();
                var v = ReadV(packet);
                var player = PlayerOf(from);
                if (player == 0) break;
                if (id == 0) { Camp.Handle(req, player, target, a, b, v); break; }
                // A repeat (our answer was lost) gets the same answer and is not done again.
                if (Seen.Add((player, id)))
                {
                    SeenOrder.Enqueue((player, id));
                    while (SeenOrder.Count > 128) Seen.Remove(SeenOrder.Dequeue());
                    Camp.Handle(req, player, target, a, b, v);
                }
                else RLog.Msg($"[Captives] request {id} ({req}) from {player} again: answered, not redone");
                var ack = NewPacket(8, from);
                ack.Packet.WriteByte(Ack);
                ack.Packet.WriteInt(id);
                Send(ack);
                break;
            }
            case Ack when Client:
                Pending.Remove(packet.ReadInt());
                break;
            case GiveAck when !Client:
                Grants.Remove(packet.ReadInt());
                break;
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
            case Give or GivePlated when Client:
            {
                var to = packet.ReadULong();
                var id = packet.ReadInt();
                var item = packet.ReadInt();
                var count = packet.ReadInt();
                if (to != Me) break;
                // Always answered; applied once.
                var ack = NewPacket(8, GlobalTargets.OnlyServer);
                ack.Packet.WriteByte(GiveAck);
                ack.Packet.WriteInt(id);
                Send(ack);
                if (!Applied.Add(id)) { RLog.Msg($"[Captives] grant {id} again: already got it"); break; }
                AppliedOrder.Enqueue(id);
                while (AppliedOrder.Count > 64) Applied.Remove(AppliedOrder.Dequeue());
                Camp.GiveBack(item, count, kind == GivePlated);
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

// Bolt reports some SonsSdk packets as lost (they are raw, so Bolt never gets its own record of them) and then throws a
// NullReferenceException in EventChannel.Lost for each, with a stack trace in the log. The lost "packet" Bolt gets
// for them is null; skip those. Bolt's own packets go through unchanged. Several mods patching this is harmless.
[HarmonyPatch(typeof(BoltConnection), "PacketLost")]
static class SdkPacketLostFix
{
    static bool Prefix(Bolt.Packet packet) => packet != null;
}
