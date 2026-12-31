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

// Multiplayer: the host runs every captive. Clients draw ropes, clothes, weapons and prompts from what it tells them,
// and send their actions to it. Each player's own inventory is changed on their own side.
//
// A SonsSdk packet is one raw UDP datagram: at most 2400 bytes (bigger ones vanish), never sent again when lost.
// So every packet stays under about 1000 bytes. What a captive is (name, clothes, orders...) goes in a Roster when it
// changes, three times over half a second apart, and again every few seconds. How it is doing goes in one small State
// for the whole camp, 4 times a second, only when something changed. One-shot messages that matter are retried: the
// hello on join, requests from a client (an id, answered by an Ack) and items the host hands to a client (an id,
// answered by a GiveAck). No timer runs forever: each retry loop is started by its event.
public class Net : Packets.NetEvent
{
    // Only add at the end: these go over the wire.
    public enum Req : byte { Bind, Rebind, Tag, Collect, Order, Lead, Tie, Intimidate, Head, Feed, Give, Help, Stance, Look, Name, All, Whistle, Talk, Found, Settle, Offer, Raise, Chief, Paint, Title, Abandon, Rally, Stock, Wire, Blood, Hand, Learn, Put, Fetch, Keep, Trip, Bury, Dine, Point, Disarm }

    // (1, 2 and 6 were used before 2.0.)
    const byte Status = 3, Sound = 4, Voice = 5, Give = 7, Area = 8, GivePlated = 9, Ack = 10, GiveAck = 11, Hello = 12, Roster = 20, State = 21, Request = 22, Whistled = 23,
        Colony = 24, Players = 25, Who = 26, Trough = 27, Barn = 28, Throw = 29, Fallen = 30, Plates = 218;

    const int Retries = 5, MaxDowned = 16, PerRoster = 5, PerState = 34;

    public static readonly Net Event = new();
    public override string Id => "Captives_Net";

    public static bool Online => BoltNetwork.isRunning;
    public static bool Client => BoltNetwork.isClient;

    static ulong _me;
    static float _meAt = -1;

    // A player is their BoltEntity id, the same on every machine. 0 is the host's own player. (Read once a second.)
    public static ulong Me
    {
        get
        {
            if (Camp.Ds || !Online) return 0;
            if (Time.time < _meAt && _me != 0) return _me;
            _meAt = Time.time + 1;
            return _me = LocalPlayer.Transform && LocalPlayer.Transform.GetComponent<BoltEntity>() is { } e ? e.networkId.PackedValue : 0;
        }
    }

    public static ulong IdOf(Component c) => c && c.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 0;

    public static T Find<T>(ulong id) where T : Component
    {
        if (id == 0 || !Online) return null;
        var e = BoltNetwork.FindEntity(new NetworkId(id));
        return e ? e.GetComponent<T>() : null;
    }

    // ---- host side ----

    static float _tickAt, _downedAt, _fullAt;
    static int _emptyLeft, _hash;
    static readonly HashSet<ulong> DownedIds = new();
    static readonly Dictionary<ulong, float> RopeSeen = new(), RopeCarried = new();
    static readonly List<Captive> Batch = new();

    // What a captive is has changed: everyone is told.
    public static void Dirty(Captive c)
    {
        c.TellLeft = 3;
        c.TellAt = 0;
    }

    // Someone is gone: the next state goes out at once.
    public static void Left() => _fullAt = 0;

    public static void HostTick()
    {
        if (!Online || Time.time < _tickAt) return;
        _tickAt = Time.time + 0.25f;
        TellColonies();
        TellPlayers();
        if (Time.time >= _downedAt)
        {
            _downedAt = Time.time + 0.5f;
            DownedIds.Clear();
            if (!Camp.Crowded)
                foreach (var a in VailActorManager.GetActiveActors())
                    if (a && a.ClassId == VailActorClassId.Cannibal && !a.IsDead() && Camp.Capturable(a) && !Camp.Held(a) && Camp.Subdued(a) && IdOf(a) is var id and > 0 && DownedIds.Count < MaxDowned)
                        DownedIds.Add(id);
        }
        // Once the camp is empty, the empty state still goes out for 2 s (8 times), so one lost packet can't leave
        // ghost captives on a client.
        if (Camp.All.Count > 0 || DownedIds.Count > 0) _emptyLeft = 8;
        else if (_emptyLeft > 0) { _emptyLeft--; _fullAt = 0; }
        else return;
        Batch.Clear();
        foreach (var c in Camp.All)
        {
            if (c.TellLeft > 0 ? Time.time < c.TellAt : Time.time < c.TellAgain) continue;
            if (c.TellLeft > 0) c.TellLeft--;
            c.TellAt = Time.time + 0.5f;
            c.TellAgain = Time.time + 12;
            Batch.Add(c);
            if (Batch.Count == PerRoster) break;
        }
        if (Batch.Count > 0) Event.SendRoster(Batch, 0, null);
        Event.SendState(null);
    }

    // ---- the colonies, their troughs and who is who ----

    static int _goneLeft, _playersLeft, _playersHash;
    static float _playersAt;

    // One was given up: said again a few times, so that nobody keeps seeing it.
    public static void TownsGone() => _goneLeft = 3;

    static void TellColonies()
    {
        foreach (var t in Towns.All)
        {
            if (t.TellLeft > 0 ? Time.time < t.TellAt : Time.time < t.TellAgain) continue;
            if (t.TellLeft > 0) t.TellLeft--;
            t.TellAt = Time.time + 0.5f;
            t.TellAgain = Time.time + 6;
            Event.SendColony(t, null);
            return;
        }
        if (_goneLeft > 0) { _goneLeft--; Event.SendColony(null, null); return; }
        foreach (var b in Buildings.All)
        {
            if (b.Kind != Site.Trough || !b.Root || (b.TellLeft > 0 ? Time.time < b.TellAt : Time.time < b.TellAgain)) continue;
            if (b.TellLeft > 0) b.TellLeft--;
            b.TellAt = Time.time + 0.5f;
            b.TellAgain = Time.time + 20;
            Event.SendTrough(b, null);
            return;
        }
        foreach (var t in Towns.All)
        {
            if (t.StoreLeft > 0 ? Time.time < t.StoreAt : t.Store.Count + t.Keep.Count == 0 || Time.time < t.StoreAgain) continue;
            if (t.StoreLeft > 0) t.StoreLeft--;
            t.StoreAt = Time.time + 0.75f;
            t.StoreAgain = Time.time + 15;
            Event.SendBarn(t, null);
            return;
        }
        if (Graves.TellLeft > 0 ? Time.time < Graves.TellAt : Graves.All.Count == 0 || Time.time < Graves.TellAt + 20) return;
        if (Graves.TellLeft > 0) Graves.TellLeft--;
        Graves.TellAt = Time.time + 0.5f;
        // (All of them, a few to a message.)
        for (var i = 0; i == 0 || i < Graves.All.Count; i += Graves.Each) Event.SendFallen(null);
    }

    // All the colonies there are, and what there is to know about one of them.
    void SendColony(Town t, BoltConnection to)
    {
        var size = 80 + (t == null ? 0 : 220 + t.Leaders.Count * 60 + t.Given.Count * 8);
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Colony);
        w.WriteByte((byte)Towns.All.Count);
        foreach (var x in Towns.All) w.WriteInt(x.Id);
        w.WriteInt(t?.Id ?? 0);
        if (t != null)
        {
            w.WriteString(Names.Clean(t.Name));
            WriteV(w, t.Pos);
            w.WriteByte((byte)t.Level);
            w.WriteByte((byte)t.Colour);
            w.WriteByte((byte)t.Faith);
            w.WriteInt(t.Day);
            w.WriteByte((byte)t.Leaders.Count);
            for (var i = 0; i < t.Leaders.Count; i++) { w.WriteULong(t.Leaders[i]); w.WriteString(t.Who[i]); }
            w.WriteByte((byte)t.Given.Count);
            foreach (var (item, n) in t.Given) { w.WriteInt(item); w.WriteInt(n); }
            w.WriteInt(t.Learnt);
            for (var i = 0; i < Trips.Count; i++) w.WriteByte((byte)Trips.Lacks(t, i));
            w.WriteByte((byte)(t.Trip?.Who.Count ?? 0));
            if (t.Trip is { Who.Count: > 0 } x)
            {
                foreach (var who in x.Who) w.WriteInt(who);
                w.WriteByte((byte)(x.Kind | x.Want << 3 | (x.Back ? 128 : 0)));
                w.WriteFloat(Trips.Left(t));
            }
        }
        Send(p);
    }

    static void ReadColony(UdpPacket r)
    {
        var ids = new HashSet<int>();
        for (int i = 0, n = r.ReadByte(); i < n; i++) ids.Add(r.ReadInt());
        var changed = Towns.All.RemoveAll(t => !ids.Contains(t.Id)) > 0;
        var id = r.ReadInt();
        if (id != 0)
        {
            var t = Towns.ById(id);
            if (t == null) Towns.All.Add(t = new Town { Id = id });
            var was = (t.Name, t.Pos, t.Level, t.Colour);
            t.Name = r.ReadString();
            (t.X, t.Y, t.Z) = ReadV(r) is var v ? (v.x, v.y, v.z) : default;
            t.Level = r.ReadByte();
            t.Colour = r.ReadByte();
            t.Faith = r.ReadByte();
            t.Day = r.ReadInt();
            t.Leaders.Clear();
            t.Who.Clear();
            for (int i = 0, n = r.ReadByte(); i < n; i++) { t.Leaders.Add(r.ReadULong()); t.Who.Add(r.ReadString()); }
            t.Given.Clear();
            for (int i = 0, n = r.ReadByte(); i < n; i++) { var item = r.ReadInt(); t.Given[item] = r.ReadInt(); }
            t.Learnt = r.ReadInt();
            for (var i = 0; i < Trips.Count; i++) t.Barred[i] = r.ReadByte();
            var away = r.ReadByte();
            t.Trip = away == 0 ? null : new Trip();
            if (away > 0)
            {
                for (var i = 0; i < away; i++) t.Trip.Who.Add(r.ReadInt());
                var how = r.ReadByte();
                (t.Trip.Kind, t.Trip.Want, t.Trip.Back) = (how & 7, how >> 3 & 15, how >= 128);
                t.Trip.Wait = r.ReadFloat();
            }
            changed |= was != (t.Name, t.Pos, t.Level, t.Colour);
        }
        if (changed) Towns.Relink();
    }

    void SendTrough(Building b, BoltConnection to)
    {
        var size = 24 + b.Food.Count * 2;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        p.Packet.WriteByte(Trough);
        WriteV(p.Packet, b.Pos);
        p.Packet.WriteByte((byte)b.Food.Count);
        foreach (var f in b.Food) p.Packet.WriteUShort((ushort)f);
        Send(p);
    }

    // What lies in a colony's storehouse and what its workshop keeps ready.
    void SendBarn(Town t, BoltConnection to)
    {
        var size = 16 + (t.Store.Count + t.Keep.Count) * 4;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Barn);
        w.WriteInt(t.Id);
        foreach (var l in new[] { t.Store, t.Keep })
        {
            w.WriteByte((byte)l.Count);
            foreach (var (item, n) in l) { w.WriteUShort((ushort)item); w.WriteUShort((ushort)Mathf.Clamp(n, 0, 65535)); }
        }
        Send(p);
    }

    static void ReadBarn(UdpPacket r)
    {
        var t = Towns.ById(r.ReadInt());
        if (t == null) return;
        foreach (var l in new[] { t.Store, t.Keep })
        {
            l.Clear();
            for (int i = 0, n = r.ReadByte(); i < n; i++) { var item = r.ReadUShort(); l[item] = r.ReadUShort(); }
        }
        Scenery.Heaps(t);
    }

    // The dead: who there is altogether, and a few of them in full.
    void SendFallen(BoltConnection to)
    {
        var l = Graves.Next();
        var size = 16 + Graves.All.Count * 4 + l.Count * 150;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Fallen);
        w.WriteByte((byte)Graves.All.Count);
        foreach (var d in Graves.All) w.WriteInt(d.Id);
        w.WriteByte((byte)l.Count);
        foreach (var d in l)
        {
            w.WriteInt(d.Id);
            w.WriteInt(d.Town);
            w.WriteULong(d.Master);
            w.WriteUShort((ushort)Mathf.Clamp(d.Day, 0, 65535));
            w.WriteUShort((ushort)Mathf.Clamp(d.Weapon, 0, 65535));
            w.WriteByte((byte)(d.Buried ? 1 : 0));
            WriteV(w, d.Pos);
            w.WriteString(Names.Clean(d.Name));
            w.WriteString(d.Deeds.Length > 60 ? d.Deeds.Substring(0, 60) : d.Deeds);
        }
        Send(p);
    }

    static void ReadFallen(UdpPacket r)
    {
        var ids = new HashSet<int>();
        for (int i = 0, n = r.ReadByte(); i < n; i++) ids.Add(r.ReadInt());
        var l = new List<Dead>();
        for (int i = 0, n = r.ReadByte(); i < n; i++)
        {
            var d = new Dead { Id = r.ReadInt(), Town = r.ReadInt(), Master = r.ReadULong(), Day = r.ReadUShort(), Weapon = r.ReadUShort(), Buried = r.ReadByte() == 1 };
            (d.X, d.Y, d.Z) = ReadV(r) is var v ? (v.x, v.y, v.z) : default;
            d.Name = r.ReadString();
            d.Deeds = r.ReadString();
            l.Add(d);
        }
        Graves.Told(ids, l);
    }

    // A hunter's spear, on its way.
    public static void SendThrow(Vector3 from, Vector3 to)
    {
        Fx.Throw(from, to);
        if (!Online || Client) return;
        var p = Event.NewPacket(28, GlobalTargets.Others);
        p.Packet.WriteByte(Throw);
        WriteV(p.Packet, from);
        WriteV(p.Packet, to);
        Event.Send(p);
    }

    // Who the players are: told when someone comes or goes, and now and then.
    static void TellPlayers()
    {
        var l = Folk.Online();
        var hash = l.Aggregate(l.Count, (h, x) => HashCode.Combine(h, x.Player, x.Steam));
        if (hash != _playersHash) { _playersHash = hash; _playersLeft = 3; }
        if (_playersLeft > 0 ? Time.time < _playersAt : Time.time < _playersAt + 20) return;
        if (_playersLeft > 0) _playersLeft--;
        _playersAt = Time.time + 0.5f;
        Event.SendPlayers(l, null);
    }

    void SendPlayers(List<(ulong Player, ulong Steam, string Name)> l, BoltConnection to)
    {
        for (var from = 0; from < l.Count; from += 12)
        {
            var n = Mathf.Min(12, l.Count - from);
            var p = to != null ? NewPacket(8 + n * 70, to) : NewPacket(8 + n * 70, GlobalTargets.Others);
            p.Packet.WriteByte(Players);
            p.Packet.WriteByte((byte)n);
            for (var i = from; i < from + n; i++)
            {
                p.Packet.WriteULong(l[i].Player);
                p.Packet.WriteULong(l[i].Steam);
                p.Packet.WriteString(l[i].Name);
            }
            Send(p);
        }
    }

    // Client: says who is playing, until the host has it.
    static bool _named;
    static float _whoAt;

    static void SayWho()
    {
        if (_named || Time.time < _whoAt || Me == 0) return;
        _whoAt = Time.time + 2;
        var p = Event.NewPacket(80, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(Who);
        p.Packet.WriteULong(Folk.Me);
        p.Packet.WriteString(Folk.MyName);
        Event.Send(p);
    }

    // A client holding the rope, or leading somebody with it in the bag, says so twice a second; silence counts as having
    // none. (A few packets may get lost, or its game may hang for a moment: who is led waits a little longer.)
    public static bool HoldsRope(ulong player) => RopeSeen.TryGetValue(player, out var t) && Time.time - t < 1.5f;
    public static bool CarriesRope(ulong player) => RopeCarried.TryGetValue(player, out var t) && Time.time - t < 4;

    // Whether one of them stands near this place with the rope in hand, and could still take somebody.
    public static bool RopeNear(Vector3 p, float reach)
    {
        foreach (var (who, at) in RopeSeen)
            if (Time.time - at < 1.5f && Camp.Player(who) is { } t && t && (t.position - p).sqrMagnitude < reach * reach && !Camp.Full(who)) return true;
        return false;
    }

    // 1.7.0: the cave or bunker each client is in, so their captives follow them in.
    static readonly Dictionary<ulong, int> Areas = new();
    public static int AreaOf(ulong player) => Areas.GetValueOrDefault(player);

    public static void Clear()
    {
        DownedIds.Clear();
        Downed.Clear();
        RopeSeen.Clear();
        RopeCarried.Clear();
        Areas.Clear();
        _sentArea = -1;
        _emptyLeft = _hash = 0;
        _tickAt = _downedAt = _fullAt = _nextStatus = _areaAt = 0;
        _me = 0;
        _meAt = -1;
        Seen.Clear();
        SeenOrder.Clear();
        Grants.Clear();
        Pending.Clear();
        Applied.Clear();
        AppliedOrder.Clear();
        _gotState = _named = false;
        _goneLeft = _playersLeft = _playersHash = 0;
        _playersAt = _whoAt = 0;
        HostMax = 3;
        HostColonies = 4;
        HostSize = 1;
        HostOpen = HostFull = false;
        Folk.Clear();
    }

    // A few captives, about 180 bytes each.
    void SendRoster(List<Captive> l, int from, BoltConnection to)
    {
        var n = Mathf.Min(PerRoster, l.Count - from);
        var size = 8 + n * 420;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(Roster);
        w.WriteByte((byte)n);
        for (var i = from; i < from + n; i++)
        {
            var c = l[i];
            var r = c.R;
            w.WriteInt(r.Id);
            w.WriteString(Names.Clean(r.Name));
            w.WriteByte((byte)r.Type);
            w.WriteByte((byte)r.Trait);
            w.WriteByte((byte)r.Rank);
            w.WriteByte((byte)r.Stage);
            w.WriteByte((byte)r.Order);
            w.WriteByte((byte)r.Stance);
            for (var k = 0; k < 6; k++) w.WriteByte((byte)(r.Look[k] + 1));
            w.WriteInt(r.Weapon);
            w.WriteByte((byte)((r.WeaponPlated ? 128 : 0) | (r.Armor + 1)));
            w.WriteULong(c.Owner == 0 ? Me : c.Owner);
            w.WriteFloat(r.X);
            w.WriteFloat(r.Y);
            w.WriteFloat(r.Z);
            w.WriteInt(c.Pal);
            w.WriteByte((byte)c.Steps);
            var best = Trades.Best(r);
            w.WriteByte((byte)((int)best | c.Grade(best) << 4));
            w.WriteString(Trades.Proof(r));
            w.WriteInt(r.NoteDay);
            w.WriteString(r.Note);
            w.WriteInt(r.Town);
            w.WriteByte((byte)r.Job);
            w.WriteByte((byte)((r.Radio ? 1 : 0) | (r.Bed != null ? 2 : 0) | (r.Rest > 0 ? 4 : 0)));
            w.WriteULong(r.Master);
            w.WriteString(Names.Clean(r.MasterName));
        }
        // (At the end, behind a mark: a player with an older version doesn't read this far.)
        w.WriteByte(Plates);
        for (var i = from; i < from + n; i++) w.WriteInt(l[i].R.Plates);
        Send(p);
    }

    static readonly List<Captive> Sorted = new();

    // Everyone, about 24 bytes each, and the downed cannibals that could be bound. A big camp takes more than one packet:
    // each speaks for the records from one id to another, so a lost one never makes anybody disappear.
    void SendState(BoltConnection to)
    {
        var n = Camp.All.Count;
        var d = DownedIds.Count;
        if (to == null)
        {
            // Nothing new to tell: once every two seconds is enough.
            var hash = n * 31 + d;
            for (var i = 0; i < n; i++)
            {
                var c = Camp.All[i];
                hash = HashCode.Combine(hash, c.A ? IdOf(c.A) : 0, Flags(c), (int)c.R.Will, (int)c.R.Hunger, c.Stash, HashCode.Combine(Held(c), c.Heart, Tenths(c), c.Busy, c.Habit_));
            }
            foreach (var id in DownedIds) hash ^= id.GetHashCode();
            if (hash == _hash && Time.time < _fullAt) return;
            _hash = hash;
            _fullAt = Time.time + 2;
        }
        Sorted.Clear();
        Sorted.AddRange(Camp.All);
        Sorted.Sort((a, b) => a.R.Id.CompareTo(b.R.Id));
        for (var from = 0; from == 0 || from < n; from += PerState) SendState(to, from, Mathf.Min(PerState, n - from), from == 0 ? d : 0);
    }

    void SendState(BoltConnection to, int from, int n, int d)
    {
        var size = 24 + n * 29 + d * 8;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteByte(State);
        w.WriteByte((byte)Camp.Band);
        w.WriteByte((byte)Towns.Limit);
        w.WriteByte((byte)Mathf.RoundToInt(Towns.Size * 20));
        w.WriteByte((byte)((Camp.Open ? 1 : 0) | (Camp.Crowded ? 2 : 0) | (from == 0 ? 4 : 0)));
        w.WriteInt(from == 0 ? int.MinValue : Sorted[from].R.Id);
        w.WriteInt(from + n >= Sorted.Count ? int.MaxValue : Sorted[from + n].R.Id - 1);
        w.WriteByte((byte)n);
        for (var i = from; i < from + n; i++)
        {
            var c = Sorted[i];
            var r = c.R;
            w.WriteInt(r.Id);
            w.WriteULong(c.A ? IdOf(c.A) : 0);
            w.WriteByte((byte)r.Stage);
            w.WriteByte(Flags(c));
            w.WriteByte((byte)r.Will);
            w.WriteByte((byte)r.Hunger);
            w.WriteByte((byte)Mathf.Clamp(r.Sticks, 0, 255));
            w.WriteByte((byte)Mathf.Clamp(r.Rocks, 0, 255));
            w.WriteByte((byte)Mathf.Clamp(r.Fish, 0, 255));
            w.WriteByte((byte)c.Heart);
            w.WriteByte((byte)Tenths(c));
            w.WriteByte((byte)c.Busy);
            w.WriteByte((byte)c.Habit_);
            // (Nothing in its hands: what the blueprint it stands at lacks, as a number below zero.)
            w.WriteInt(Held(c));
        }
        w.WriteByte((byte)d);
        if (d > 0) foreach (var id in DownedIds) w.WriteULong(id);
        Send(p);
    }

    static int Held(Captive c) => c.CarryId == 0 && c.Short > 0 ? -c.Short : c.CarryId;

    static int Tenths(Captive c) => Mathf.CeilToInt(c.Life * 10 - 0.01f);

    static byte Flags(Captive c) => (byte)((c.Waiting > 0 ? 1 : 0) | (c.Leaving ? 2 : 0) | (c.R.Gps ? 4 : 0) | (Time.time < c.Shaken ? 8 : 0) | (Camp.Wounded(c) ? 16 : 0) | (c.R.Down > 0 ? 32 : 0) | (c.Brain ? 64 : 0) | (c.Idle ? 128 : 0));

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

    // Who whistled hears it at once on their own machine.
    public static void SendWhistle(ulong player, Vector3 at, bool all)
    {
        if (!Online || Client) return;
        var p = Event.NewPacket(28, GlobalTargets.Others);
        p.Packet.WriteByte(Whistled);
        p.Packet.WriteULong(player);
        p.Packet.WriteByte((byte)(all ? 1 : 0));
        WriteV(p.Packet, at);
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
    // The host's settings that matter here: how many each player holds, how many colonies there can be and how big they
    // get, whether everyone may command everyone's, and whether the island is full.
    public static int HostMax = 3, HostColonies = 4;
    public static float HostSize = 1;
    public static bool HostOpen, HostFull;
    static float _nextStatus;

    // ---- client: hello on join ----

    static bool _gotState, _helloing;
    static int _hellos;

    // On joining: ask the host for its state (it answers with everything, even an empty camp), again every 2 s until one
    // arrives, 5 times at most.
    public static void Join()
    {
        if (!Client) return;
        _gotState = false;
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
        while (Client && !_gotState && _hellos <= Retries)
        {
            yield return new WaitForSeconds(2);
            if (!Client || _gotState) break;
            RLog.Msg($"[Captives] nothing from the host yet, hello {_hellos + 1}");
            SendHello();
        }
        if (Client && !_gotState) RLog.Warning("[Captives] the host never answered the hello (does it have the mod?)");
        _helloing = false;
    }

    // ---- client: requests that cost or give items ----

    class Asked
    {
        public Req Req;
        public long Target;
        public int A, B;
        public Vector3 V;
        public string S;
        public Action Refund;
    }

    static readonly Dictionary<int, Asked> Pending = new();
    static int _reqId = Environment.TickCount & 0xFFFFFF;

    // Grants already put in this player's inventory (the host may send one again when our answer is lost).
    static readonly HashSet<int> Applied = new();
    static readonly Queue<int> AppliedOrder = new();

    public static void ClientTick(bool hand, bool carried)
    {
        ClientArea();
        SayWho();
        if (!hand && !carried || Time.time < _nextStatus) return;
        _nextStatus = Time.time + 0.5f;
        var p = Event.NewPacket(4, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(Status);
        p.Packet.WriteByte((byte)(hand ? 1 : 0));
        Event.Send(p);
    }

    static int _sentArea = -1;
    static float _areaAt;

    // Says which cave this player is in when it changes (and every few seconds, in case a packet was lost).
    static void ClientArea()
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
    public static void Ask(Req req, long target, int a = 0, int b = 0, Vector3 v = default, Action refund = null, string s = "")
    {
        if (refund == null) { SendAsk(0, req, target, a, b, v, s); return; }
        if (++_reqId == 0) _reqId = 1;
        Pending[_reqId] = new Asked { Req = req, Target = target, A = a, B = b, V = v, S = s, Refund = refund };
        SendAsk(_reqId, req, target, a, b, v, s);
        Resend(_reqId).RunCoro();
    }

    static IEnumerator Resend(int id)
    {
        for (var i = 0; i < Retries; i++)
        {
            yield return new WaitForSeconds(1);
            if (!Client || !Pending.TryGetValue(id, out var q)) yield break;
            RLog.Msg($"[Captives] request {id} ({q.Req}) not answered, sending again");
            SendAsk(id, q.Req, q.Target, q.A, q.B, q.V, q.S);
        }
        yield return new WaitForSeconds(1);
        if (!Client || !Pending.Remove(id, out var lost)) yield break;
        RLog.Warning($"[Captives] request {id} ({lost.Req}) never answered, undoing it");
        try { lost.Refund(); }
        catch (Exception e) { Captives.Once(e); }
    }

    static void SendAsk(int id, Req req, long target, int a, int b, Vector3 v, string s)
    {
        var p = Event.NewPacket(52 + s.Length * 4, GlobalTargets.OnlyServer);
        var w = p.Packet;
        w.WriteByte(Request);
        w.WriteByte((byte)req);
        w.WriteInt(id);
        w.WriteLong(target);
        w.WriteInt(a);
        w.WriteInt(b);
        WriteV(w, v);
        w.WriteString(s);
        Event.Send(p);
    }

    public override void Read(UdpPacket packet, BoltConnection from)
    {
        var kind = packet.ReadByte();
        switch (kind)
        {
            case State when Client:
                _gotState = true;
                ReadState(packet);
                break;
            case Roster when Client:
                ReadRoster(packet);
                break;
            case Hello when !Client:
                if (from == null) break;
                for (var i = 0; i < Camp.All.Count; i += PerRoster) SendRoster(Camp.All, i, from);
                SendState(from);
                if (Towns.All.Count == 0) SendColony(null, from);
                foreach (var t in Towns.All) SendColony(t, from);
                foreach (var b in Buildings.All) if (b.Kind == Site.Trough && b.Root) SendTrough(b, from);
                foreach (var t in Towns.All) SendBarn(t, from);
                for (var i = 0; i < Graves.All.Count; i += Graves.Each) SendFallen(from);
                SendPlayers(Folk.Online(), from);
                break;
            case Who when !Client:
            {
                var steam = packet.ReadULong();
                var name = packet.ReadString();
                // (Who they really are is what their connection says, not what they say.)
                if (Sons.Multiplayer.MultiplayerUtilities.GetSteamId(from) is var real and > 0) steam = real;
                if (PlayerOf(from) is var body and > 0 && Folk.Tell(body, steam, name)) Camp.Known(body, steam);
                break;
            }
            case Players when Client:
                for (int i = 0, n = packet.ReadByte(); i < n; i++)
                {
                    var body = packet.ReadULong();
                    var steam = packet.ReadULong();
                    var name = packet.ReadString();
                    if (body == Me) _named = true;
                    else if (body != 0) Folk.Tell(body, steam, name);
                }
                break;
            case Colony when Client:
                ReadColony(packet);
                break;
            case Barn when Client:
                ReadBarn(packet);
                break;
            case Fallen when Client:
                ReadFallen(packet);
                break;
            case Throw when Client:
                Fx.Throw(ReadV(packet), ReadV(packet));
                break;
            case Trough when Client:
            {
                var at = ReadV(packet);
                var food = Enumerable.Range(0, packet.ReadByte()).Select(_ => (int)packet.ReadUShort()).ToArray();
                Buildings.Stocked(at, food);
                break;
            }
            case Request when !Client:
            {
                var req = (Req)packet.ReadByte();
                var id = packet.ReadInt();
                var target = packet.ReadLong();
                var a = packet.ReadInt();
                var b = packet.ReadInt();
                var v = ReadV(packet);
                var s = packet.ReadString();
                var player = PlayerOf(from);
                if (player == 0) break;
                if (id == 0) { Camp.Handle(req, player, target, a, b, v, s); break; }
                // A repeat (our answer was lost) gets the same answer and is not done again.
                if (Seen.Add((player, id)))
                {
                    SeenOrder.Enqueue((player, id));
                    while (SeenOrder.Count > 128) Seen.Remove(SeenOrder.Dequeue());
                    Camp.Handle(req, player, target, a, b, v, s);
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
                if (PlayerOf(from) is var sender and > 0)
                {
                    RopeCarried[sender] = Time.time;
                    if (packet.ReadByte() == 1) RopeSeen[sender] = Time.time;
                }
                break;
            case Sound when Client:
                Fx.PlayLocal(packet.ReadString(), ReadV(packet));
                break;
            case Voice when Client:
            {
                var id = packet.ReadULong();
                var path = packet.ReadString();
                var secs = packet.ReadFloat();
                foreach (var c in Camp.All) if (c.A && c.Actor == id) { c.PlayVoice(path, secs); break; }
                break;
            }
            case Whistled when Client:
            {
                var who = packet.ReadULong();
                var all = packet.ReadByte() == 1;
                var at = ReadV(packet);
                if (who != Me) Whistle.Play(at, all, false);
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

    static float _askedAt;

    static void ReadState(UdpPacket r)
    {
        HostMax = r.ReadByte();
        HostColonies = r.ReadByte();
        HostSize = r.ReadByte() / 20f;
        var bits = r.ReadByte();
        HostOpen = (bits & 1) != 0;
        HostFull = (bits & 2) != 0;
        var lo = r.ReadInt();
        var hi = r.ReadInt();
        var n = r.ReadByte();
        var stamp = Time.time;
        var unknown = false;
        for (var i = 0; i < n; i++)
        {
            var id = r.ReadInt();
            var actor = r.ReadULong();
            var c = Camp.ByRec(id);
            if (c == null) Camp.All.Add(c = new Captive(new Rec { Id = id }) { SeenAt = stamp });
            c.SeenAt = stamp;
            unknown |= !c.Known;
            var rec = c.R;
            var was = rec.Stage;
            rec.Stage = (Stage)r.ReadByte();
            var flags = r.ReadByte();
            c.Waiting = (flags & 1) != 0 ? float.MaxValue : 0;
            c.Leaving = (flags & 2) != 0;
            rec.Gps = (flags & 4) != 0;
            c.Shaken = (flags & 8) != 0 ? float.MaxValue : 0;
            c.Sore = (flags & 16) != 0;
            c.IsDown = (flags & 32) != 0;
            c.Brain = (flags & 64) != 0;
            c.Idle = (flags & 128) != 0;
            rec.Will = r.ReadByte();
            rec.Hunger = r.ReadByte();
            rec.Sticks = r.ReadByte();
            rec.Rocks = r.ReadByte();
            rec.Fish = r.ReadByte();
            c.Heart = (Feeling)r.ReadByte();
            c.Tenths = r.ReadByte();
            c.Task = (Order)r.ReadByte();
            c.Habit = r.ReadByte();
            c.Mirror(actor, r.ReadInt());
        }
        for (var i = Camp.All.Count - 1; i >= 0; i--)
            if (Camp.All[i].SeenAt != stamp && Camp.All[i].R.Id >= lo && Camp.All[i].R.Id <= hi)
            {
                Camp.All[i].Dispose();
                Camp.All.RemoveAt(i);
            }
        if ((bits & 4) != 0) Downed.Clear();
        var d = r.ReadByte();
        for (var i = 0; i < d; i++) Downed.Add(r.ReadULong());
        // Someone we were never told about (that packet was lost): asked for again.
        if (!unknown) _askedAt = Time.time + 1.5f;
        else if (Time.time > _askedAt) { _askedAt = Time.time + 3; SendHello(); }
    }

    static void ReadRoster(UdpPacket r)
    {
        var n = r.ReadByte();
        var told = new Captive[n];
        for (var i = 0; i < n; i++)
        {
            var id = r.ReadInt();
            var c = Camp.ByRec(id);
            // (The next state says whether it still exists.)
            if (c == null) Camp.All.Add(c = new Captive(new Rec { Id = id }));
            var rec = c.R;
            rec.Name = r.ReadString();
            rec.Type = r.ReadByte();
            rec.Trait = (Trait)r.ReadByte();
            rec.Rank = (Rank)r.ReadByte();
            rec.Stage = (Stage)r.ReadByte();
            rec.Order = (Order)r.ReadByte();
            rec.Stance = (Stance)r.ReadByte();
            for (var k = 0; k < 6; k++) rec.Look[k] = r.ReadByte() - 1;
            rec.Weapon = r.ReadInt();
            var armor = r.ReadByte();
            rec.WeaponPlated = (armor & 128) != 0;
            rec.Armor = (armor & 127) - 1;
            c.Owner = r.ReadULong();
            rec.X = r.ReadFloat();
            rec.Y = r.ReadFloat();
            rec.Z = r.ReadFloat();
            c.Pal = r.ReadInt();
            c.Steps = Mathf.Clamp(r.ReadByte(), 0, 10);
            var trade = r.ReadByte();
            Array.Clear(rec.Skill, 0, rec.Skill.Length);
            if ((trade & 15) < rec.Skill.Length) rec.Skill[trade & 15] = Trades.Need[Mathf.Clamp(trade >> 4, 0, 3)];
            c.Proof = r.ReadString();
            rec.NoteDay = r.ReadInt();
            rec.Note = r.ReadString();
            rec.Town = r.ReadInt();
            rec.Job = (Order)r.ReadByte();
            var has = r.ReadByte();
            rec.Radio = (has & 1) != 0;
            rec.Bed = (has & 2) != 0 ? new float[3] : null;
            rec.Rest = (has & 4) != 0 ? 1 : 0;
            rec.Master = r.ReadULong();
            rec.MasterName = r.ReadString();
            told[i] = c;
        }
        var known = r.CanRead(8) && r.ReadByte() == Plates;
        foreach (var c in told)
        {
            c.R.Plates = known ? r.ReadInt() : Captive.Plain(c.R.Armor);
            c.Told();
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
