using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FrcRl.Online
{
    public class Player
    {
        public int id;
        public string name;
        /// <summary>The robot wanted for the next match: 0 to 2 are blue, 3 to 5 red, -1 is none.</summary>
        public int spot;
    }

    /// <summary>What the host chose for the match.</summary>
    public struct Setup
    {
        public Game game;
        /// <summary>How many robots each alliance has, 1 to 3. Left at 0 it is 3.</summary>
        public int blueRobots, redRobots;
        public int blueLevel, redLevel;
        public bool blueDefends, redDefends;

        public int Robots(Alliance side)
        {
            int n = side == Alliance.Blue ? blueRobots : redRobots;
            return n <= 0 ? Session.PerSide : Math.Min(n, Session.PerSide);
        }

        public bool Duel => Robots(Alliance.Blue) == 1 && Robots(Alliance.Red) == 1;
        /// <summary>Such as "2v1", blue first.</summary>
        public string Size => $"{Robots(Alliance.Blue)}v{Robots(Alliance.Red)}";
        public int Level(Alliance side) => side == Alliance.Blue ? blueLevel : redLevel;
        public bool Defends(Alliance side) => side == Alliance.Blue ? blueDefends : redDefends;
    }

    public enum Stage { Connecting, Lobby, Match, Closed }

    /// <summary>
    /// A group of people playing together, from the first hello until everyone leaves: who is here, which robot each
    /// has, and when matches start and end. The host decides everything and tells the others. What happens inside a
    /// match goes through here too, but HostMatch and CopyMatch deal with it.
    /// </summary>
    public class Session : IDisposable
    {
        /// <summary>Raise this whenever packets change, so different versions refuse each other politely.</summary>
        public const int Protocol = 4;
        public const int Spots = 6, PerSide = Spots / 2, LongestName = 14;
        const int Magic = 0x52523232;
        const float PatienceForHello = 5f, Gone = 2.5f;

        readonly ILink link;
        readonly string version;
        readonly Packet outgoing = new Packet(), incoming = new Packet();
        readonly List<Player> players = new List<Player>();
        readonly int[] roster = { -1, -1, -1, -1, -1, -1 };
        // On the host: connections that have not said who they are, and robots whose drivers dropped out of this match.
        readonly Dictionary<int, float> strangers = new Dictionary<int, float>();
        readonly Dictionary<string, int> lost = new Dictionary<string, int>();
        readonly HashSet<int> loaded = new HashSet<int>();
        readonly Dictionary<int, float> heard = new Dictionary<int, float>();
        readonly string myName;
        Setup setup;

        public bool IsHost { get; }
        /// <summary>What friends type to join.</summary>
        public string Code { get; set; } = "";
        public Stage Stage { get; private set; }
        /// <summary>Why it ended, in words for the player. Empty when the player ended it.</summary>
        public string Ending { get; private set; } = "";
        public IReadOnlyList<Player> Players => players;
        public int Me { get; private set; }
        public Setup Setup => setup;
        /// <summary>Counts matches, so late packets from the previous one can be told apart.</summary>
        public int MatchNumber { get; private set; }
        /// <summary>A match is being played, whether or not this player is in it.</summary>
        public bool Playing { get; private set; }

        /// <summary>The players or the setup changed.</summary>
        public event Action Changed;
        /// <summary>Time to load the match.</summary>
        public event Action MatchStarting;
        /// <summary>The host took everyone back to the lobby.</summary>
        public event Action BackToLobby;
        public event Action Closed;

        // For the match being played.
        public event Action<int> PlayerLoaded, PlayerLeft;
        public event Action<int, Packet> MatchPacket;

        readonly Func<float> clock;

        public Session(ILink through, bool host, string name, string gameVersion, Func<float> time = null)
        {
            clock = time ?? (() => Time.realtimeSinceStartup);
            link = through;
            IsHost = host;
            version = gameVersion;
            myName = CleanName(name);
            link.Joined += PeerJoined;
            link.Left += PeerLeft;
            link.Received += PeerSent;
            if (!host) return;
            Stage = Stage.Lobby;
            players.Add(new Player { id = 0, name = myName, spot = 0 });
        }

        // ---- Asking ----

        public Player Find(int id) => players.Find(p => p.id == id);
        public Player Mine => Find(Me);

        /// <summary>Who drives a robot in the match being played, or null when it is the AI.</summary>
        public Player DriverOf(int spot) => roster[spot] < 0 ? null : Find(roster[spot]);

        /// <summary>The robot this player drives in the match being played, or -1.</summary>
        public int SpotOf(int id) => Array.IndexOf(roster, id);

        public static Alliance SideOf(int spot) => spot < PerSide ? Alliance.Blue : Alliance.Red;

        public bool IsOpen(int spot) => spot >= 0 && spot < Spots && spot % PerSide < setup.Robots(SideOf(spot));

        /// <summary>Why the host cannot start yet, or null.</summary>
        public string Waiting => players.Any(p => p.spot < 0) ? $"A {setup.Size} has room for {setup.Robots(Alliance.Blue) + setup.Robots(Alliance.Red)} players." : null;

        public bool HasLoaded(int id) => id == 0 || loaded.Contains(id);
        public bool EveryoneLoaded => players.All(p => SpotOf(p.id) < 0 || HasLoaded(p.id));

        /// <summary>Letters that cannot upset the display, and not too many of them.</summary>
        public static string CleanName(string name)
        {
            var clean = new string((name ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c) && c != '<' && c != '>' && c != '\\').ToArray()).Trim();
            if (clean.Length > LongestName) clean = clean.Substring(0, LongestName).Trim();
            return clean.Length > 0 ? clean : "Player";
        }

        // ---- Doing ----

        public void Poll()
        {
            if (Stage == Stage.Closed) return;
            link.Poll();
            if (Stage == Stage.Closed || !IsHost) return;
            foreach (int peer in strangers.Where(s => clock() - s.Value > PatienceForHello).Select(s => s.Key).ToArray())
            {
                strangers.Remove(peer);
                link.Drop(peer);
            }
        }

        public void Flush()
        {
            if (Stage != Stage.Closed) link.Flush();
        }

        /// <summary>Asks for a robot. The answer comes as a change to the lobby.</summary>
        public void WantSpot(int spot)
        {
            if (IsHost) { GiveSpot(Mine, spot); return; }
            outgoing.Start(Kind.Spot).Byte(spot);
            link.Send(0, outgoing, true);
        }

        /// <summary>The nearest open and empty spot in a direction, or the one the player already has.</summary>
        public int NextSpot(int from, int way)
        {
            for (int i = 1; i <= Spots; i++)
            {
                int spot = (from + way * i % Spots + 2 * Spots) % Spots;
                if (IsOpen(spot) && players.All(p => p.spot != spot)) return spot;
            }
            return from;
        }

        public void Change(Setup to)
        {
            if (!IsHost) return;
            bool resized = to.Size != setup.Size;
            setup = to;
            if (resized) Reseat();
            Announce();
        }

        /// <summary>
        /// After the alliances changed size. Everyone stays on their alliance if there is room, earliest first, and in
        /// the same robot if it is still there. The rest go to the other alliance, or wait.
        /// </summary>
        void Reseat()
        {
            var room = new[] { setup.Robots(Alliance.Blue), setup.Robots(Alliance.Red) };
            var moving = new List<(Player who, int side)>();
            foreach (Player p in players.Where(p => p.spot >= 0))
            {
                int side = p.spot / PerSide;
                if (room[side] == 0) side = 1 - side;
                if (room[side] > 0) room[side]--;
                else side = -1;
                if (side != p.spot / PerSide || !IsOpen(p.spot)) moving.Add((p, side));
            }
            foreach (var m in moving) m.who.spot = -1;
            foreach (var m in moving) if (m.side >= 0) m.who.spot = FreeSpot(m.side);
            SeatWaiting();
        }

        /// <summary>Gives robots to people who have none, as far as there are any left.</summary>
        void SeatWaiting()
        {
            foreach (Player p in players) if (p.spot < 0) p.spot = FreeSpot();
        }

        bool IsFree(int spot) => IsOpen(spot) && players.All(p => p.spot != spot);

        /// <summary>A spot on the side with fewer people, or -1 when it is full.</summary>
        int FreeSpot()
        {
            int People(int side) => players.Count(p => p.spot >= 0 && p.spot / PerSide == side);
            int fewer = People(1) <= People(0) ? 1 : 0;
            int spot = FreeSpot(fewer);
            return spot >= 0 ? spot : FreeSpot(1 - fewer);
        }

        int FreeSpot(int side)
        {
            for (int i = 0; i < PerSide; i++) if (IsFree(side * PerSide + i)) return side * PerSide + i;
            return -1;
        }

        void GiveSpot(Player to, int spot)
        {
            if (to == null || !IsFree(spot)) return;
            to.spot = spot;
            Announce();
        }

        /// <summary>Starts a match with everyone who is here.</summary>
        public void StartMatch()
        {
            if (!IsHost) return;
            SeatWaiting();
            if (Waiting != null) return;
            for (int i = 0; i < Spots; i++) roster[i] = -1;
            foreach (Player p in players) if (p.spot >= 0) roster[p.spot] = p.id;
            MatchNumber = MatchNumber % 250 + 1;
            Playing = true;
            Stage = Stage.Match;
            lost.Clear();
            loaded.Clear();
            Announce();
            foreach (Player p in players) if (p.id != 0) SendStart(p.id);
            MatchStarting?.Invoke();
        }

        void SendStart(int to)
        {
            outgoing.Start(Kind.Start).Byte(MatchNumber);
            link.Send(to, outgoing, true);
        }

        /// <summary>Ends the match for everyone.</summary>
        public void ReturnToLobby()
        {
            if (!IsHost || !Playing) return;
            EndMatch();
            SeatWaiting();
            foreach (Player p in players)
            {
                if (p.id == 0) continue;
                outgoing.Start(Kind.ToLobby);
                link.Send(p.id, outgoing, true);
            }
            Announce();
            BackToLobby?.Invoke();
        }

        void EndMatch()
        {
            Playing = false;
            Stage = Stage.Lobby;
            for (int i = 0; i < Spots; i++) roster[i] = -1;
            lost.Clear();
            loaded.Clear();
        }

        /// <summary>Tells the host that the match is on screen and snapshots can come.</summary>
        public void ReportLoaded()
        {
            if (IsHost) return;
            outgoing.Start(Kind.Loaded).Byte(MatchNumber);
            link.Send(0, outgoing, true);
        }

        /// <summary>A packet about the match, which starts with its number.</summary>
        public Packet MatchMessage(Kind kind)
        {
            outgoing.Start(kind).Byte(MatchNumber);
            return outgoing;
        }

        public void Send(int to, Packet packet, bool reliable) => link.Send(to, packet, reliable);

        public void SendToLoaded(Packet packet, bool reliable)
        {
            foreach (int id in loaded) link.Send(id, packet, reliable);
        }

        public void Leave() => Close("");

        void Close(string why)
        {
            if (Stage == Stage.Closed) return;
            if (IsHost)
                foreach (Player p in players)
                {
                    if (p.id == 0) continue;
                    outgoing.Start(Kind.Closing);
                    link.Send(p.id, outgoing, true);
                }
            link.Flush();
            Stage = Stage.Closed;
            Playing = false;
            Ending = why;
            link.Dispose();
            Closed?.Invoke();
        }

        public void Dispose() => Leave();

        // ---- Listening ----

        void PeerJoined(int peer)
        {
            if (IsHost) { strangers[peer] = clock(); return; }
            outgoing.Start(Kind.Hello).Int(Magic);
            outgoing.Short(Protocol);
            outgoing.Text(version);
            outgoing.Text(myName);
            link.Send(0, outgoing, true);
        }

        void PeerLeft(int peer)
        {
            if (!IsHost)
            {
                Close(Stage == Stage.Connecting ? "No answer from the host. Check the code, and that the host still has the game open." : "The connection to the host was lost.");
                return;
            }
            strangers.Remove(peer);
            heard.Remove(peer);
            Player p = Find(peer);
            if (p == null) return;
            players.Remove(p);
            loaded.Remove(peer);
            int spot = SpotOf(peer);
            if (spot >= 0)
            {
                roster[spot] = -1;
                lost[p.name] = spot;
            }
            if (!Playing) SeatWaiting(); // during a match the player may come back
            Announce();
            if (spot >= 0) PlayerLeft?.Invoke(spot);
        }

        void PeerSent(int peer, ArraySegment<byte> data)
        {
            if (Stage == Stage.Closed) return;
            try
            {
                incoming.Load(data);
                var kind = (Kind)incoming.Byte();
                if (IsHost) FromPlayer(peer, kind);
                else FromHost(kind);
            }
            catch (BadPacketException e)
            {
                Debug.LogWarning($"Ignored a packet from {(IsHost ? "player " + peer : "the host")}: {e.Message}");
            }
        }

        void FromPlayer(int peer, Kind kind)
        {
            Player from = Find(peer);
            if (from == null)
            {
                if (kind == Kind.Hello && strangers.Remove(peer)) Greet(peer);
                return;
            }
            heard[peer] = clock();
            switch (kind)
            {
                case Kind.Spot:
                    GiveSpot(from, incoming.Byte());
                    break;
                case Kind.Loaded:
                    if (incoming.Byte() != MatchNumber || !Playing || SpotOf(peer) < 0) break;
                    loaded.Add(peer);
                    PlayerLoaded?.Invoke(peer);
                    break;
                case Kind.Commands:
                    if (incoming.Byte() == MatchNumber && Playing) MatchPacket?.Invoke(peer, incoming);
                    break;
            }
        }

        void Greet(int peer)
        {
            string refusal = null, name = "";
            if (incoming.Int() != Magic) refusal = "That is a different game.";
            else if (incoming.Short() != Protocol || incoming.Text() != version) refusal = $"You and the host have different versions of the game. The host has {version}.";
            else
            {
                name = CleanName(incoming.Text());
                if (players.Count >= Spots) refusal = "That game is full.";
            }
            if (refusal != null)
            {
                outgoing.Start(Kind.Refused).Text(refusal);
                link.Send(peer, outgoing, true);
                strangers[peer] = clock() - PatienceForHello + 1f; // time to read it, then goodbye
                return;
            }

            // Somebody whose game crashed is back before the old connection timed out. Players in a match never stop
            // sending commands, so silence gives the old connection away.
            Player old = players.Find(p => p.id != 0 && p.name == name);
            if (old != null && HasLoaded(old.id) && clock() - heard[old.id] > Gone) link.Drop(old.id);

            int back = -1;
            bool returning = Playing && lost.Remove(name, out back);
            string plain = name;
            for (int i = 2; players.Any(p => string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase)); i++) name = $"{plain} {i}";
            var player = new Player { id = peer, name = name, spot = -1 };
            player.spot = returning && IsFree(back) ? back : FreeSpot();
            players.Add(player);
            if (returning) roster[back] = peer;
            outgoing.Start(Kind.Welcome).Byte(peer);
            link.Send(peer, outgoing, true);
            Announce();
            if (returning) SendStart(peer);
        }

        /// <summary>Tells everyone who is here and what was chosen.</summary>
        void Announce()
        {
            foreach (Player to in players)
            {
                if (to.id == 0) continue;
                outgoing.Start(Kind.Lobby).Byte(players.Count);
                foreach (Player p in players)
                {
                    outgoing.Byte(p.id);
                    outgoing.Byte(p.spot + 1);
                    outgoing.Text(p.name, 60);
                }
                outgoing.Byte((int)setup.game);
                outgoing.Byte(setup.Robots(Alliance.Blue));
                outgoing.Byte(setup.Robots(Alliance.Red));
                outgoing.Byte(setup.blueLevel);
                outgoing.Byte(setup.redLevel);
                outgoing.Bool(setup.blueDefends);
                outgoing.Bool(setup.redDefends);
                outgoing.Bool(Playing);
                foreach (int id in roster) outgoing.Byte(id + 1);
                link.Send(to.id, outgoing, true);
            }
            Changed?.Invoke();
        }

        void FromHost(Kind kind)
        {
            switch (kind)
            {
                case Kind.Welcome:
                    Me = incoming.Byte();
                    Stage = Stage.Lobby;
                    break;
                case Kind.Refused:
                    Close(incoming.Text());
                    break;
                case Kind.Lobby:
                    ReadLobby();
                    Changed?.Invoke();
                    break;
                case Kind.Start:
                    MatchNumber = incoming.Byte();
                    Stage = Stage.Match;
                    Playing = true;
                    MatchStarting?.Invoke();
                    break;
                case Kind.ToLobby:
                    if (Stage != Stage.Match) break;
                    EndMatch();
                    BackToLobby?.Invoke();
                    break;
                case Kind.Closing:
                    Close("The host ended the game.");
                    break;
                default:
                    if (Stage == Stage.Match && incoming.Byte() == MatchNumber) MatchPacket?.Invoke(0, incoming);
                    break;
            }
        }

        void ReadLobby()
        {
            var read = new List<Player>();
            for (int left = incoming.Below(Spots + 1); left > 0; left--)
                read.Add(new Player { id = incoming.Byte(), spot = incoming.Below(Spots + 1) - 1, name = CleanName(incoming.Text()) });
            var chosen = new Setup { game = (Game)incoming.Below(2), blueRobots = incoming.Below(PerSide + 1), redRobots = incoming.Below(PerSide + 1), blueLevel = incoming.Byte(), redLevel = incoming.Byte(), blueDefends = incoming.Bool(), redDefends = incoming.Bool() };
            bool playing = incoming.Bool();
            var drivers = new int[Spots];
            for (int i = 0; i < Spots; i++) drivers[i] = incoming.Byte() - 1;
            players.Clear();
            players.AddRange(read);
            setup = chosen;
            Playing = playing;
            drivers.CopyTo(roster, 0);
        }
    }
}
