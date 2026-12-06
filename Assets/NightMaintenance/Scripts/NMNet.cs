using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace NightMaintenance
{
    // Two ways to play online, up to 4 players:
    //  - JOIN CODE: Unity Multiplayer Services makes a session with a Relay server and a short code.
    //    Works across the internet and through home routers. Needs the project linked to Unity Cloud once.
    //  - DIRECT IP: the host listens on a port; the others type the host's IP address.
    // Netcode for GameObjects carries two named messages: the host's world state, and each player's input.
    public partial class NMGame
    {
        const string MSG_STATE = "nm.state", MSG_INPUT = "nm.input";
        [SerializeField] NetworkManager nm;
        [SerializeField] UnityTransport utp;
        ISession session;
        [System.NonSerialized] public string joinCode = "", netMode = "";
        [System.NonSerialized] public bool busy;
        readonly Dictionary<ulong, int> slotOf = new Dictionary<ulong, int>();
        float sendT, lastStateT;
        bool servicesReady;

        void BuildNetworkObject()
        {
            if (nm != null) Kill(nm.gameObject);
            var go = new GameObject("NetworkManager");
            utp = go.AddComponent<UnityTransport>();
            nm = go.AddComponent<NetworkManager>();
            ConfigureNetwork();
        }

        void ConfigureNetwork()
        {
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.EnableSceneManagement = false;   // everyone already has the same scene
            nm.NetworkConfig.ConnectionApproval = false;
        }

        void SetupNetwork()
        {
            if (nm == null || utp == null) BuildNetworkObject();
            else ConfigureNetwork();
            nm.OnServerStarted += RegisterMessages;
            nm.OnClientStarted += RegisterMessages;
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.OnClientDisconnectCallback += OnClientDisconnected;
        }

        // ---- join code (Unity Multiplayer Services) ----
        async Task EnsureServices()
        {
            if (servicesReady && AuthenticationService.Instance.IsSignedIn) return;
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var opts = new InitializationOptions();
                opts.SetProfile("p" + Random.Range(100000, 999999));   // two copies on one PC sign in as different players
                await UnityServices.InitializeAsync(opts);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
            servicesReady = true;
        }

        public async void HostWithCode()
        {
            if (busy) return;
            busy = true; status = "Creating a game...";
            try
            {
                await EnsureServices();
                var options = new SessionOptions { MaxPlayers = MAXP }.WithRelayNetwork();
                var host = await MultiplayerService.Instance.CreateSessionAsync(options);
                session = host;
                joinCode = host.Code;
                BecomeHost("code");
                status = "";
            }
            catch (System.Exception e) { status = "Could not host: " + Short(e); Debug.LogException(e); }
            busy = false;
        }

        public async void JoinWithCode(string code)
        {
            if (busy) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { status = "Type the host's join code first"; return; }
            busy = true; status = "Joining " + code + "...";
            try
            {
                await EnsureServices();
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                joinCode = code;
                BecomeGuest("code");
                status = "";
            }
            catch (System.Exception e) { status = "Could not join: " + Short(e); Debug.LogException(e); }
            busy = false;
        }

        // ---- direct IP ----
        public void HostDirect(ushort port)
        {
            utp.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (nm.StartHost()) { joinCode = LocalIP() + " : " + port; BecomeHost("ip"); status = ""; }
            else status = "Could not host on port " + port + " (is it already in use?)";
        }

        public void JoinDirect(string ip, ushort port)
        {
            ip = (ip ?? "").Trim();
            if (ip.Length == 0) { status = "Type the host's IP address first"; return; }
            utp.SetConnectionData(ip, port);
            if (nm.StartClient()) { joinCode = ip + " : " + port; BecomeGuest("ip"); status = "Connecting to " + ip + "..."; }
            else status = "Could not start connecting to " + ip;
        }

        public void PlaySolo(int n)
        {
            isHost = true; online = false; me = 0;
            ResetPlayers();
            // every week (and every continue) starts with a Day Shift; clocking in at the end of it starts Night n
            // (Night 6 overtime still goes straight to the night)
            if (n >= 6) { HostStartNight(n); return; }
            night = Mathf.Max(0, n - 1);
            HostStartDay();
        }

        void ResetPlayers()
        {
            for (int i = 0; i < MAXP; i++) { players[i].active = false; players[i].ko = 0; }
            var p = players[me]; p.active = true; p.name = myName; p.color = myColor;
            slotOf.Clear();
        }

        void BecomeHost(string mode)
        {
            isHost = true; online = true; me = 0; netMode = mode;
            ResetPlayers();
            phase = Phase.Lobby;
        }

        void BecomeGuest(string mode)
        {
            isHost = false; online = true; me = 1; netMode = mode;   // the host tells us our real slot
            ResetPlayers();
            phase = Phase.Lobby;
            lastStateT = Time.time;
        }

        public async void Leave(string why = "")
        {
            var s = session; session = null;
            online = false; phase = Phase.Menu; paused = false; joinCode = "";
            for (int i = 0; i < MAXP; i++) players[i].active = false;
            slotOf.Clear();
            if (nm != null && nm.IsListening) nm.Shutdown();
            if (s != null) { try { await s.LeaveAsync(); } catch (System.Exception e) { Debug.LogWarning(e.Message); } }
            status = why;
            ShowMenuCamera();
        }

        static string Short(System.Exception e)
        {
            var m = e.Message ?? e.GetType().Name;
            if (m.Contains("project") || m.Contains("Project") || m.Contains("cloud")) m += "  (link the project: Edit > Project Settings > Services)";
            return m.Length > 160 ? m.Substring(0, 160) + "..." : m;
        }

        static string LocalIP()
        {
            try
            {
                foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return a.ToString();
            }
            catch (System.Exception) { }
            return "your IP";
        }

        // ---- messages ----
        void RegisterMessages()
        {
            var cmm = nm.CustomMessagingManager;
            if (cmm == null) return;
            cmm.UnregisterNamedMessageHandler(MSG_STATE);
            cmm.UnregisterNamedMessageHandler(MSG_INPUT);
            cmm.RegisterNamedMessageHandler(MSG_STATE, OnStateMessage);
            cmm.RegisterNamedMessageHandler(MSG_INPUT, OnInputMessage);
        }

        void OnStateMessage(ulong sender, FastBufferReader reader)
        {
            if (isHost) return;
            try { ApplyState(ReadBytes(reader)); lastStateT = Time.time; }
            catch (System.Exception e) { Debug.LogWarning("bad state message: " + e.Message); }
        }

        void OnInputMessage(ulong sender, FastBufferReader reader)
        {
            if (!isHost) return;
            if (!slotOf.TryGetValue(sender, out int slot)) { slot = FreeSlot(); if (slot < 0) return; slotOf[sender] = slot; }
            try
            {
                bool wasActive = players[slot].active;
                ApplyInput(slot, ReadBytes(reader));
                players[slot].clientId = sender;
                if (!wasActive)
                {
                    Announce(players[slot].name + " joined");
                    if (paused && !AnyoneMissing()) { paused = false; status = ""; }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("bad input message: " + e.Message); }
        }

        static byte[] ReadBytes(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int n);
            var b = new byte[n];
            reader.ReadBytesSafe(ref b, n);
            return b;
        }

        void Send(string msg, ulong to, byte[] data)
        {
            using (var w = new FastBufferWriter(data.Length + 16, Allocator.Temp))
            {
                w.WriteValueSafe(data.Length);
                w.WriteBytesSafe(data);
                nm.CustomMessagingManager.SendNamedMessage(msg, to, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        void NetTick(float dt)
        {
            if (!online || nm == null || !nm.IsListening || nm.CustomMessagingManager == null) return;
            sendT -= dt;
            if (isHost)
            {
                for (int i = 1; i < MAXP; i++) if (players[i].active && Time.time - players[i].heard > 5f) PlayerLost(i);
                if (sendT > 0) return;
                sendT = 1f / 15f;
                players[0].name = myName; players[0].color = myColor;
                foreach (var kv in slotOf)
                    if (nm.ConnectedClientsIds.Contains(kv.Key)) Send(MSG_STATE, kv.Key, PackState(kv.Value));
            }
            else
            {
                if (!nm.IsConnectedClient) return;
                if (sendT > 0) return;
                sendT = 1f / 20f;
                Send(MSG_INPUT, NetworkManager.ServerClientId, PackInput());
            }
        }

        void OnClientConnected(ulong id)
        {
            if (!isHost || id == NetworkManager.ServerClientId) return;
            int slot = FreeSlot();
            if (slot < 0) { status = "A fifth player tried to join - the game is full"; nm.DisconnectClient(id); return; }
            slotOf[id] = slot;
        }

        void OnClientDisconnected(ulong id)
        {
            if (isHost)
            {
                if (id != NetworkManager.ServerClientId && slotOf.TryGetValue(id, out int slot)) { slotOf.Remove(id); PlayerLost(slot); }
            }
            else if (online) Leave("Lost the connection to the host");
        }

        void PlayerLost(int slot)
        {
            var p = players[slot];
            if (!p.active) return;
            p.active = false; p.ko = 0;
            if (seatedBy == slot) seatedBy = -1;
            foreach (var j in jobs) if (j.cb == slot) { j.cb = -1; j.si = Mathf.Max(0, j.si - 1); }
            missing.Add(slot);
            if (phase == Phase.Night) { paused = true; status = (p.name.Length > 0 ? p.name : "A player") + " disconnected - the night is paused"; }
            else { Announce((p.name.Length > 0 ? p.name : "A player") + " left"); missing.Clear(); }
        }

        // who dropped out during this night (the night waits for them)
        readonly HashSet<int> missing = new HashSet<int>();
        bool AnyoneMissing() { missing.RemoveWhere(s => players[s].active); return missing.Count > 0; }
        public void CarryOnWithout() { missing.Clear(); paused = false; status = ""; }

        public bool HostSilent => !isHost && online && Time.time - lastStateT > 4f;
    }
}
