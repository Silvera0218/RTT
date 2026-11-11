using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Backend;

namespace Rotation
{
    /// <summary>Foreground account and role sessions. All role operations are ordered across hide/show.</summary>
    public sealed class RotationBackendPresence : IDisposable
    {
        private readonly IBackendClient backend;
        private readonly IBackendPresenceClient presence;
        private readonly Action<string> log;
        private readonly SemaphoreSlim operations = new SemaphoreSlim(1, 1);
        private string account, roleSession;
        private bool running, paused, disposed, ticking;
        private double nextAccount, nextRole;

        public RotationBackendPresence(IBackendClient backend, IBackendPresenceClient presence, Action<string> log)
        { this.backend = backend; this.presence = presence; this.log = log; }

        public void Start()
        {
            if (disposed || running) return;
            if (backend.Session == null || !backend.Session.IsValid) throw new InvalidOperationException("Login required.");
            account = backend.Session.AccountId;
            running = true;
            nextAccount = nextRole = 0;
            log("presence started account=" + account + " role_session_version=" + backend.Session.RoleSessionVersion);
            if (backend.Session.RoleSessionVersion != 1)
                log("role session disabled: server must return role_session_version=1; account heartbeat remains enabled.");
        }

        public async Task TickAsync(double now)
        {
            if (!running || paused || disposed || ticking) return;
            ticking = true;
            await operations.WaitAsync();
            try
            {
                if (!CanSend()) return;
                if (now >= nextAccount)
                {
                    nextAccount = now + 10;
                    try { await presence.HeartbeatAsync(); log("account heartbeat ok account=" + account); }
                    catch (Exception e) { log("account heartbeat failed: " + e.Message); }
                }
                if (!CanSend() || backend.Session.RoleSessionVersion != 1 || now < nextRole) return;
                nextRole = now + 60;
                try
                {
                    if (!string.IsNullOrEmpty(roleSession) && !await presence.HeartbeatRoleAsync(roleSession))
                        roleSession = null;
                    if (string.IsNullOrEmpty(roleSession) && CanSend())
                        roleSession = await presence.EnterRoleAsync();
                    log("role session active account=" + account + " session_id=" + roleSession);
                }
                catch (Exception e) { log("role session failed: " + e.Message); }
            }
            finally { operations.Release(); ticking = false; }
        }

        private bool CanSend() => running && !paused && !disposed && backend.Session?.AccountId == account;

        public Task SetPausedAsync(bool value)
        {
            if (paused == value) return Task.CompletedTask;
            paused = value;
            nextAccount = nextRole = 0;
            // Like beetle, hiding suspends heartbeats without ending the role session.
            // Resume checks the existing session; the server owns timeout expiry.
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            running = false;
            return CloseRoleAsync();
        }

        private async Task CloseRoleAsync()
        {
            await operations.WaitAsync();
            try
            {
                if (string.IsNullOrEmpty(roleSession)) return;
                string id = roleSession;
                roleSession = null;
                if (backend.Session?.AccountId != account) return;
                try { await presence.LogoutRoleAsync(id); log("role logout ok account=" + account + " session_id=" + id); }
                catch (Exception e) { log("role logout failed; server expiry must reclaim the session: " + e.Message); }
            }
            finally { operations.Release(); }
        }

        public void Dispose() { disposed = true; _ = StopAsync(); }
    }
}
