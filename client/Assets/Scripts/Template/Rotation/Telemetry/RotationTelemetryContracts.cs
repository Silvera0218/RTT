using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rotation.Telemetry
{
    public readonly struct RotationTelemetryEventDefinition
    {
        public RotationTelemetryEventDefinition(int eventTypeId, string eventTypeName, int eventId, string eventName)
        {
            if (eventTypeId <= 0) throw new ArgumentOutOfRangeException(nameof(eventTypeId));
            if (eventId <= 0) throw new ArgumentOutOfRangeException(nameof(eventId));
            if (string.IsNullOrWhiteSpace(eventTypeName)) throw new ArgumentException("Event type name is required.", nameof(eventTypeName));
            if (string.IsNullOrWhiteSpace(eventName)) throw new ArgumentException("Event name is required.", nameof(eventName));
            EventTypeId = eventTypeId;
            EventTypeName = eventTypeName;
            EventId = eventId;
            EventName = eventName;
        }

        public int EventTypeId { get; }
        public string EventTypeName { get; }
        public int EventId { get; }
        public string EventName { get; }
    }

    public readonly struct RotationTelemetryEventData
    {
        public RotationTelemetryEventData(string eventName, Dictionary<string, object> properties, DateTime eventTimeUtc)
        {
            EventName = eventName ?? throw new ArgumentNullException(nameof(eventName));
            Properties = properties ?? throw new ArgumentNullException(nameof(properties));
            EventTimeUtc = eventTimeUtc;
        }

        public string EventName { get; }
        public Dictionary<string, object> Properties { get; }
        public DateTime EventTimeUtc { get; }
    }

    public readonly struct RotationTelemetryAccountContext
    {
        // Same 48-bit MD5 role identity as beetle's CreateStableRoleId and the server.
        public static RotationTelemetryAccountContext FromGameAccount(
            string accountId, string roleName, string loginMethod, DateTime serverTimeUtc)
        {
            if (string.IsNullOrWhiteSpace(accountId))
                throw new ArgumentException("Account id is required.", nameof(accountId));
            long roleId = 0;
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes("http-json-role|" + accountId));
                for (int i = 0; i < 6; i++) roleId = (roleId << 8) | hash[i];
            }
            return new RotationTelemetryAccountContext(accountId,
                Math.Max(1, roleId).ToString(CultureInfo.InvariantCulture), roleName,
                loginMethod, serverTimeUtc);
        }

        public RotationTelemetryAccountContext(
            string playerId,
            string roleCpId,
            string roleName,
            string loginMethod,
            DateTime serverTimeUtc)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException("Player id is required.", nameof(playerId));
            if (string.IsNullOrWhiteSpace(roleCpId)) throw new ArgumentException("Role id is required.", nameof(roleCpId));
            if (string.IsNullOrWhiteSpace(roleName)) throw new ArgumentException("Role name is required.", nameof(roleName));
            if (string.IsNullOrWhiteSpace(loginMethod)) throw new ArgumentException("Login method is required.", nameof(loginMethod));
            if (serverTimeUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Server time must be UTC.", nameof(serverTimeUtc));
            PlayerId = playerId.Trim();
            RoleCpId = roleCpId.Trim();
            RoleName = roleName.Trim();
            LoginMethod = loginMethod.Trim();
            ServerTimeUtc = serverTimeUtc;
        }

        public string PlayerId { get; }
        public string RoleCpId { get; }
        public string RoleName { get; }
        public string LoginMethod { get; }
        public DateTime ServerTimeUtc { get; }
    }

    public readonly struct RotationTelemetryStaticContext
    {
        public RotationTelemetryStaticContext(string gameVersion, int channelCpId, int clientVersion, int systemClient)
        {
            if (string.IsNullOrWhiteSpace(gameVersion)) throw new ArgumentException("Game version is required.", nameof(gameVersion));
            if (channelCpId <= 0) throw new ArgumentOutOfRangeException(nameof(channelCpId));
            if (clientVersion <= 0) throw new ArgumentOutOfRangeException(nameof(clientVersion));
            if (systemClient <= 0) throw new ArgumentOutOfRangeException(nameof(systemClient));
            GameVersion = gameVersion;
            ChannelCpId = channelCpId;
            ClientVersion = clientVersion;
            SystemClient = systemClient;
        }

        public string GameVersion { get; }
        public int ChannelCpId { get; }
        public int ClientVersion { get; }
        public int SystemClient { get; }
    }

    public interface IRotationTelemetrySink
    {
        void SetAccount(string accountId);
        void ClearAccount();
        void Track(RotationTelemetryEventData telemetryEvent);
        void Flush();
    }

    public interface IRotationTelemetryOnlineTime
    {
        int SessionOnlineSeconds { get; }
        void SetApplicationPaused(bool paused);
        void SaveOnlineTime();
        void EndOnlineSession();
    }

    public interface IRotationTelemetryContextProvider
    {
        bool SetAccount(RotationTelemetryAccountContext context);
        void ClearAccount();
        bool TryCreateProperties(out Dictionary<string, object> properties);
    }

    public interface IRotationTelemetryService : IDisposable
    {
        bool SetAccount(RotationTelemetryAccountContext context);
        void ClearAccount();
        void RecordSignupTransform(RotationRegistrationStep step);
        void RecordRoleCreateSuccess(bool isFirstAccount);
        void RecordRoleLogin(string ipAddress = null);
        void RecordRoleLogout(int onlineDurationSeconds, int bestPoints, int bestLevel);
        void RecordChallengeStart(int totalChallenge, int bestPoints, int bestLevel);
        void RecordChallengeEnd(int matchPoints, int matchLevel, int adCounts, int bestPoints, int bestLevel);
        void RecordPveStart(int levelId);
        void RecordPveEnd(int levelId, int currentPoints, int goalPoints, bool success, int revivesNumber);
        void RecordUseItem(int itemId);
        void RecordAdvertisementPlay(int triggerId, int playResult);
        void RecordNewbieGuideStep(int guideId);
        void Flush();
    }

    public enum RotationRegistrationStep
    {
        GameStarted = 101,
        ResourceLoaded = 102,
        Initialized = 103,
        LoginPageEntered = 104,
        TutorialEntered = 105,
    }

    public static class RotationTelemetryAdTriggerIds
    {
        public const int Revive = 1001;
        public const int SameColorItem = 1002;
        public const int BombItem = 1003;
        public const int RefillItem = 1004;

        // Gameplay item IDs and advertising trigger IDs are separate contracts.
        public static int ForItem(string itemId)
        {
            switch (itemId)
            {
                case "10006": return SameColorItem;
                case "10007": return BombItem;
                case "10008": return RefillItem;
                default: return 0;
            }
        }
    }
}
