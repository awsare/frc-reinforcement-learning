using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Networking.Transport;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// Keeps the session this copy of the game is in, through menus and scene changes, and keeps it running.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class Online : MonoBehaviour
    {
        public const ushort Port = 7722;
        /// <summary>Players besides the host.</summary>
        const int Guests = Session.Spots - 1;

        static Online runner;

        /// <summary>The session, or null when playing alone.</summary>
        public static Session Session { get; private set; }

        /// <summary>Whether this copy of the game can make join codes that work over the internet.</summary>
        public static bool HasInternet => RelayCodes.Available;

        /// <summary>Opens a game for others to join. The code to share is in the session.</summary>
        public static async Task<Session> Host(string name, bool internet)
        {
            Leave();
            ILink link;
            string code;
            if (internet) (link, code) = await RelayCodes.Host(Guests);
            else
            {
                TransportLink direct = null;
                // Another copy of the game on this computer may have the usual port.
                for (ushort port = Port; direct == null; port++)
                {
                    try { direct = TransportLink.Host(port); }
                    catch (OnlineException) when (port < Port + 5) { }
                }
                link = direct;
                code = MyAddress() + (direct.Port == Port ? "" : ":" + direct.Port);
            }
            var session = new Session(link, true, name, Application.version) { Code = code };
            Run(session);
            return session;
        }

        /// <summary>Joins with a code or with an address on the same network. The session is still connecting when this returns.</summary>
        public static async Task<Session> Join(string name, string code)
        {
            Leave();
            code = (code ?? "").Trim();
            if (code.Length == 0) throw new OnlineException("Type the code your friend sees first.");
            ILink link = TryAddress(code, out NetworkEndpoint address) ? TransportLink.Join(address) : await RelayCodes.Join(code);
            var session = new Session(link, false, name, Application.version) { Code = code.ToUpperInvariant() };
            Run(session);
            return session;
        }

        static void Run(Session session)
        {
            Session = session;
            session.Closed += () => { if (Session == session) Session = null; };
            if (runner != null) return;
            var go = new GameObject("Online");
            DontDestroyOnLoad(go);
            runner = go.AddComponent<Online>();
        }

        public static void Leave()
        {
            Session?.Leave();
            Session = null;
        }

        static bool TryAddress(string code, out NetworkEndpoint address)
        {
            address = default;
            string[] parts = code.Split(':');
            ushort port = Port;
            if (!parts[0].Contains('.') || parts.Length > 2 || parts.Length == 2 && !ushort.TryParse(parts[1], out port)) return false;
            return NetworkEndpoint.TryParse(parts[0], port, out address, NetworkFamily.Ipv4);
        }

        /// <summary>This computer's address on the network it reaches the internet through.</summary>
        static string MyAddress()
        {
            foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties about = card.GetIPProperties();
                if (about.GatewayAddresses.Count == 0) continue; // a virtual network
                foreach (UnicastIPAddressInformation a in about.UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address)) return a.Address.ToString();
            }
            return "127.0.0.1";
        }

        void Update() => Session?.Poll();

        void LateUpdate() => Session?.Flush();

        void OnApplicationQuit() => Leave();
    }
}
