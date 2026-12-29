using UnityEngine;

/// Online connection for "Duel a Friend" through Unity Relay (no IP addresses, no router setup).
/// The host creates a Relay allocation and gets a short join code; the friend joins with it.
/// Messages travel over Netcode for GameObjects' named messages (reliable and in order).
///
/// Needs the packages com.unity.netcode.gameobjects, com.unity.services.relay and
/// com.unity.services.authentication (the FM_NET define is set automatically once they're in),
/// and the project linked to Unity Cloud with Relay enabled (see README_FM_RULES.md).
public partial class PvpNet : MonoBehaviour
{
    public static PvpNet Instance;

    static PvpNet Ensure()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("PvpNet");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<PvpNet>();
        return Instance;
    }

    public static void Host() => Ensure().HostImpl();
    public static void Join(string code) => Ensure().JoinImpl(code);
    public static void Leave()
    {
        PvpSession.Shutdown();
    }

#if !FM_NET
    public static bool Available => false;
    void HostImpl() => PvpSession.Status("Online play isn't installed yet: Unity is still adding the networking packages (open the project in Unity once).");
    void JoinImpl(string code) => HostImpl();
#endif
}

#if FM_NET
public partial class PvpNet : PvpSession.ITransport
{
    public static bool Available => true;

    const string Channel = "fmduel";
    Unity.Netcode.NetworkManager nm;
    Unity.Netcode.Transports.UTP.UnityTransport utp;
    bool servicesReady;

    async System.Threading.Tasks.Task<bool> SignIn()
    {
        if (servicesReady) return true;
        try
        {
            PvpSession.Status("Connecting to Unity services...");
            var options = new Unity.Services.Core.InitializationOptions();
            // a separate profile per running game, so two copies on one PC can test together
            Unity.Services.Authentication.AuthenticationExtensions.SetProfile(options, "p" + Random.Range(1000, 999999));
            await Unity.Services.Core.UnityServices.InitializeAsync(options);
            if (!Unity.Services.Authentication.AuthenticationService.Instance.IsSignedIn)
                await Unity.Services.Authentication.AuthenticationService.Instance.SignInAnonymouslyAsync();
            servicesReady = true;
            return true;
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            PvpSession.Status("Could not reach Unity services. Is the project linked to Unity Cloud (Edit > Project Settings > Services)?\n" + ex.Message);
            return false;
        }
    }

    void SetupNetworkManager()
    {
        if (nm != null) return;
        var go = new GameObject("NetworkManager");
        DontDestroyOnLoad(go);
        utp = go.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
        nm = go.AddComponent<Unity.Netcode.NetworkManager>();
        if (nm.NetworkConfig == null) nm.NetworkConfig = new Unity.Netcode.NetworkConfig();
        nm.NetworkConfig.NetworkTransport = utp;
        nm.NetworkConfig.EnableSceneManagement = false;
        nm.NetworkConfig.ConnectionApproval = false;

        nm.OnClientConnectedCallback += id =>
        {
            // host: the friend arrived (id != own); client: we are connected to the host
            if (nm.IsHost && id == nm.LocalClientId) return;
            RegisterHandler();
            PvpSession.NotifyConnected();
        };
        nm.OnClientDisconnectCallback += id =>
        {
            if (nm.IsHost && id == nm.LocalClientId) return;
            PvpSession.Status("Your friend disconnected.");
            PvpSession.NotifyDisconnected();
        };
        nm.OnTransportFailure += () =>
        {
            PvpSession.Status("Connection lost.");
            PvpSession.NotifyDisconnected();
        };
    }

    void RegisterHandler()
    {
        if (nm == null || nm.CustomMessagingManager == null) return;
        nm.CustomMessagingManager.UnregisterNamedMessageHandler(Channel);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(Channel, OnMessage);
    }

    void OnMessage(ulong sender, Unity.Netcode.FastBufferReader reader)
    {
        string json;
        reader.ReadValueSafe(out json);
        PvpSession.Receive(json);
    }

    async void HostImpl()
    {
        if (!await SignIn()) return;
        try
        {
            SetupNetworkManager();
            PvpSession.Status("Creating a room...");
            var alloc = await Unity.Services.Relay.RelayService.Instance.CreateAllocationAsync(1);
            string code = await Unity.Services.Relay.RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
            var ep = PickEndpoint(alloc.ServerEndpoints);
            if (ep != null)
                utp.SetRelayServerData(ep.Host, (ushort)ep.Port, alloc.AllocationIdBytes, alloc.Key, alloc.ConnectionData, alloc.ConnectionData, ep.Secure);
            else
                utp.SetRelayServerData(alloc.RelayServer.IpV4, (ushort)alloc.RelayServer.Port, alloc.AllocationIdBytes, alloc.Key, alloc.ConnectionData);

            PvpSession.Begin(this, true);
            PvpSession.JoinCode = code;
            if (!nm.StartHost()) { PvpSession.Status("Could not start hosting."); PvpSession.Shutdown(); return; }
            RegisterHandler();
            PvpSession.Status("ROOM CODE: " + code + "\nSend this code to your friend. Waiting for them to join...");
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            PvpSession.Status("Could not create a room (is Relay enabled for this project in the Unity Cloud dashboard?)\n" + ex.Message);
        }
    }

    async void JoinImpl(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length < 4) { PvpSession.Status("Type the room code your friend sent you."); return; }
        if (!await SignIn()) return;
        try
        {
            SetupNetworkManager();
            PvpSession.Status("Joining room " + code + "...");
            var join = await Unity.Services.Relay.RelayService.Instance.JoinAllocationAsync(code);
            var ep = PickEndpoint(join.ServerEndpoints);
            if (ep != null)
                utp.SetRelayServerData(ep.Host, (ushort)ep.Port, join.AllocationIdBytes, join.Key, join.ConnectionData, join.HostConnectionData, ep.Secure);
            else
                utp.SetRelayServerData(join.RelayServer.IpV4, (ushort)join.RelayServer.Port, join.AllocationIdBytes, join.Key, join.ConnectionData, join.HostConnectionData);

            PvpSession.Begin(this, false);
            PvpSession.JoinCode = code;
            if (!nm.StartClient()) { PvpSession.Status("Could not connect."); PvpSession.Shutdown(); return; }
            RegisterHandler();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            PvpSession.Status("Could not join - check the code and try again.\n" + ex.Message);
        }
    }

    static Unity.Services.Relay.Models.RelayServerEndpoint PickEndpoint(System.Collections.Generic.List<Unity.Services.Relay.Models.RelayServerEndpoint> eps)
    {
        if (eps == null) return null;
        foreach (var e in eps) if (e.ConnectionType == "dtls") return e;
        foreach (var e in eps) if (e.ConnectionType == "udp") return e;
        return null;
    }

    // ── PvpSession.ITransport ───────────────────────────────────

    public void Send(string json)
    {
        if (nm == null || !nm.IsListening || nm.CustomMessagingManager == null) return;
        ulong target = nm.IsHost ? OtherClient() : Unity.Netcode.NetworkManager.ServerClientId;
        if (nm.IsHost && target == ulong.MaxValue) return;
        int size = System.Text.Encoding.UTF8.GetByteCount(json) * 2 + 64;
        using (var w = new Unity.Netcode.FastBufferWriter(size, Unity.Collections.Allocator.Temp))
        {
            w.WriteValueSafe(json);
            nm.CustomMessagingManager.SendNamedMessage(Channel, target, w, Unity.Netcode.NetworkDelivery.ReliableFragmentedSequenced);
        }
    }

    ulong OtherClient()
    {
        foreach (ulong id in nm.ConnectedClientsIds) if (id != nm.LocalClientId) return id;
        return ulong.MaxValue;
    }

    public void Shutdown()
    {
        try
        {
            if (nm != null && nm.IsListening)
            {
                try { PvpSession.Msg bye = new PvpSession.Msg { t = "bye" }; Send(JsonUtility.ToJson(bye)); } catch { }
                if (nm.CustomMessagingManager != null) nm.CustomMessagingManager.UnregisterNamedMessageHandler(Channel);
                nm.Shutdown();
            }
        }
        catch (System.Exception ex) { Debug.LogWarning(ex); }
    }
}
#endif
