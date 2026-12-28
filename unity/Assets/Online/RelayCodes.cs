using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// Join codes over the internet. Everything goes through Unity's Relay servers, so nobody has to change their router
    /// and players do not see each other's addresses. Players sign in without an account and without giving a name.
    /// </summary>
    static class RelayCodes
    {
        const string Secure = "dtls";

        /// <summary>False when the project is not linked to a Unity cloud project.</summary>
        public static bool Available => !string.IsNullOrEmpty(Application.cloudProjectId);

        static async Task SignIn()
        {
            if (!Available) throw new OnlineException("Internet games are not set up in this copy of the game. Same network still works.");
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                // Two copies on one computer need different profiles to count as two players.
                string[] args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-profile");
                if (i >= 0 && i + 1 < args.Length) options.SetProfile(args[i + 1]);
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        public static async Task<(ILink, string)> Host(int guests)
        {
            try
            {
                await SignIn();
                Allocation room = await RelayService.Instance.CreateAllocationAsync(guests);
                Debug.Log("Relay server in " + room.Region);
                string code = await RelayService.Instance.GetJoinCodeAsync(room.AllocationId);
                RelayServerEndpoint server = room.ServerEndpoints.First(e => e.ConnectionType == Secure);
                return (TransportLink.Host(new RelayServerData(server.Host, (ushort)server.Port, room.AllocationIdBytes, room.ConnectionData, room.ConnectionData, room.Key, server.Secure)), code);
            }
            catch (Exception e) when (!(e is OnlineException)) { throw Explain(e); }
        }

        public static async Task<ILink> Join(string code)
        {
            code = code.ToUpperInvariant();
            if (code.Length < 6 || code.Length > 12 || !code.All(c => c >= '0' && c <= '9' || c >= 'A' && c <= 'Z')) throw new OnlineException("That does not look like a join code. It is 6 letters and numbers.");
            try
            {
                await SignIn();
                JoinAllocation room = await RelayService.Instance.JoinAllocationAsync(code);
                RelayServerEndpoint server = room.ServerEndpoints.First(e => e.ConnectionType == Secure);
                return TransportLink.Join(new RelayServerData(server.Host, (ushort)server.Port, room.AllocationIdBytes, room.ConnectionData, room.HostConnectionData, room.Key, server.Secure));
            }
            catch (Exception e) when (!(e is OnlineException)) { throw Explain(e); }
        }

        static OnlineException Explain(Exception e)
        {
            Debug.LogWarning("Relay: " + e);
            if (e is RelayServiceException r)
                switch (r.Reason)
                {
                    case RelayExceptionReason.JoinCodeNotFound:
                    case RelayExceptionReason.InvalidRequest:
                        return new OnlineException("No game has that code. Codes stop working when the host leaves.");
                    case RelayExceptionReason.RateLimited:
                        return new OnlineException("Too many tries in a short time. Wait a minute and try again.");
                }
            return new OnlineException("Could not reach the online service. Check the internet connection and try again.");
        }
    }
}
