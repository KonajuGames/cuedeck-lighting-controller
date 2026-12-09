using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Cuedeck.Os2l;

/// <summary>
/// The Mac advertiser: Bonjour's DNS-SD API (dns_sd.h, part of the system library), with nothing to install. The
/// registration's answer comes through a socket to the system's responder, which a thread of its own watches; it's
/// withdrawn as the registration's let go. macOS asks, the first time, whether Cuedeck may find devices on the local
/// network, as it does for anything that sends to it.
/// </summary>
[SupportedOSPlatform("macos")]
sealed unsafe partial class MacMdnsAdvertiser : IMdnsAdvertiser
{
    const string SYSTEM = "/usr/lib/libSystem.dylib";

    /// <summary>
    /// kDNSServiceFlagsAdd: the registration's in place (rather than withdrawn).
    /// </summary>
    const uint FLAGS_ADD = 0x2;

    const short POLLIN = 1;

    /// <summary>
    /// How often the watching thread looks up to see whether it's been asked to stop.
    /// </summary>
    const int POLL_MS = 200;

    [StructLayout(LayoutKind.Sequential)]
    struct PollFd
    {
        public int Fd;
        public short Events;
        public short Revents;
    }

    readonly Lock _lock = new();
    nint _service;
    GCHandle _self;
    Thread? _watcher;
    volatile bool _stopping;
    MdnsState _state;
    string _name = "";
    string _error = "";

    public bool Available => true;

    public MdnsState State
    {
        get
        {
            lock (_lock)
                return _state;
        }
    }

    public string RegisteredName
    {
        get
        {
            lock (_lock)
                return _name;
        }
    }

    public string Error
    {
        get
        {
            lock (_lock)
                return _error;
        }
    }

    void SetState(MdnsState state, string name = "", string error = "")
    {
        lock (_lock)
            (_state, _name, _error) = (state, name, error);
    }

    public bool Start(string instance, string type, int port)
    {
        Stop();
        _self = GCHandle.Alloc(this);
        nint service;
        // Every interface, the default domain and this host's own name and addresses; no TXT record.
        var error = DNSServiceRegister(
            &service,
            0,
            0,
            instance,
            type,
            null,
            null,
            (ushort)IPAddress.HostToNetworkOrder((short)port),
            0,
            null,
            &OnRegistered,
            GCHandle.ToIntPtr(_self)
        );
        if (error != 0)
        {
            _self.Free();
            SetState(MdnsState.Failed, error: $"DNSServiceRegister failed (error {error})");
            return false;
        }
        var registered = _service = service;
        SetState(MdnsState.Registering, instance);
        _stopping = false;
        var fd = DNSServiceRefSockFD(registered);
        _watcher = new Thread(() => Watch(registered, fd)) { IsBackground = true, Name = "Bonjour" };
        _watcher.Start();
        return true;
    }

    /// <summary>
    /// Reads the responder's answers as they come, on the watching thread, until asked to stop.
    /// </summary>
    void Watch(nint service, int fd)
    {
        var poll = new PollFd { Fd = fd, Events = POLLIN };
        while (!_stopping)
        {
            poll.Revents = 0;
            var ready = Poll(&poll, 1, POLL_MS);
            if (_stopping)
                break;
            if (ready < 0)
                continue; // interrupted; try again
            if (ready > 0 && DNSServiceProcessResult(service) is var error && error != 0)
            {
                SetState(MdnsState.Failed, error: $"Bonjour stopped answering (error {error})");
                break;
            }
        }
    }

    public void Stop()
    {
        if (_service == 0)
            return;
        _stopping = true;
        _watcher?.Join();
        _watcher = null;
        // Letting the registration go withdraws it from the network.
        DNSServiceRefDeallocate(_service);
        _service = 0;
        _self.Free();
        SetState(MdnsState.Idle);
    }

    // On the watching thread, inside DNSServiceProcessResult.
    [UnmanagedCallersOnly]
    static void OnRegistered(nint service, uint flags, int error, byte* name, byte* type, byte* domain, nint context)
    {
        try
        {
            if (GCHandle.FromIntPtr(context).Target is not MacMdnsAdvertiser self)
                return;
            if (error != 0)
                self.SetState(MdnsState.Failed, error: $"Bonjour couldn't register (error {error})");
            else if ((flags & FLAGS_ADD) != 0)
                self.SetState(MdnsState.Registered, Marshal.PtrToStringUTF8((nint)name) ?? "");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
        }
    }

    [LibraryImport(SYSTEM, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int DNSServiceRegister(
        nint* service,
        uint flags,
        uint interfaceIndex,
        string name,
        string type,
        string? domain,
        string? host,
        ushort port,
        ushort txtLength,
        void* txtRecord,
        delegate* unmanaged<nint, uint, int, byte*, byte*, byte*, nint, void> callback,
        nint context
    );

    [LibraryImport(SYSTEM)]
    private static partial int DNSServiceRefSockFD(nint service);

    [LibraryImport(SYSTEM)]
    private static partial int DNSServiceProcessResult(nint service);

    [LibraryImport(SYSTEM)]
    private static partial void DNSServiceRefDeallocate(nint service);

    [LibraryImport(SYSTEM, EntryPoint = "poll")]
    private static partial int Poll(PollFd* fds, uint count, int timeoutMs);
}
